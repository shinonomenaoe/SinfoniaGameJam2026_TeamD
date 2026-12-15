using System;
using System.Collections.Generic;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Gravity;
using GravityGame.Input;
using UnityEngine;

namespace GravityGame.Player
{
    /// <summary>
    /// プレイヤーの操作（移動・ジャンプ・重力反転・射撃）と体力を管理する。
    /// 入力は LocalCoopInputHandler、重力は GravityBody2D から受け取る。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(GravityBody2D), typeof(LocalCoopInputHandler))]
    public class PlayerController : MonoBehaviour, IDamageable
    {
        [Header("プレイヤー")]
        [Tooltip("1P か 2P か。1P は重力を上へ、2P は下へ反転できる。")]
        [SerializeField] private PlayerId playerId = PlayerId.Player1;

        [Tooltip("プレイヤーの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private PlayerConfig config;

        [Header("見た目")]
        [Tooltip("向きや上下反転に合わせて Scale を変える見た目のルート。未設定なら自分自身。")]
        [SerializeField] private Transform visualRoot;

        [Header("射撃")]
        [Tooltip("弾が出る位置。未設定なら自分の位置。")]
        [SerializeField] private Transform firePoint;

        [Tooltip("撃つ弾のプレハブ。")]
        [SerializeField] private PlayerBullet bulletPrefab;

        [Header("接地判定")]
        [Tooltip("地面（床・天井・箱など）として扱うレイヤー。プレイヤー自身のレイヤーは入れない。")]
        [SerializeField] private LayerMask groundLayers;

        [Tooltip("接地判定の位置。未設定ならコライダーの大きさから足元を自動で計算する。")]
        [SerializeField] private Transform groundCheckPoint;

        [Tooltip("接地判定の円の半径。")]
        [SerializeField] private float groundCheckRadius = 0.2f;

        // ---- イベント（UI や演出をつなぐ用） ----

        /// <summary>HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnHpChanged;

        /// <summary>溜めの割合が変わったときに呼ばれる。引数は 0〜1。</summary>
        public event Action<float> OnChargeChanged;

        /// <summary>弾を撃ったときに呼ばれる。引数は溜め弾なら true。</summary>
        public event Action<bool> OnShotFired;

        /// <summary>倒れたときに呼ばれる。</summary>
        public event Action<PlayerId> OnDefeated;

        // ---- 公開プロパティ ----

        /// <summary>1P か 2P か。</summary>
        public PlayerId PlayerId => playerId;

        /// <summary>今の HP。</summary>
        public int CurrentHp { get; private set; }

        /// <summary>最大 HP。</summary>
        public int MaxHp => config.maxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>無敵時間中なら true。</summary>
        public bool IsInvincible => invincibleTimer > 0f;

        /// <summary>地面（床か天井）に立っているなら true。</summary>
        public bool IsGrounded { get; private set; }

        /// <summary>溜めの割合（0〜1）。1 で溜め弾が撃てる。</summary>
        public float ChargeRatio
        {
            get
            {
                if (config.chargeRequiredTime <= 0f)
                {
                    return 1f;
                }
                return Mathf.Clamp01(chargeTimer / config.chargeRequiredTime);
            }
        }

        /// <summary>溜めが完了しているなら true。</summary>
        public bool IsFullyCharged => chargeTimer >= config.chargeRequiredTime;

        // ---- 内部で使う変数 ----
        private Rigidbody2D rb;
        private GravityBody2D gravityBody;
        private LocalCoopInputHandler input;
        private Collider2D bodyCollider;

        private int facing = 1;               // 向き（右 = 1, 左 = -1）
        private bool jumpRequested;           // Update で押されたジャンプを FixedUpdate で実行する
        private float chargeTimer;            // 射撃ボタンを押し続けている時間
        private float normalFireCooldown;     // 通常弾を次に撃てるまでの時間
        private float invincibleTimer;        // 無敵時間の残り
        private bool isRegistered;            // InGameManager に登録済みか
        private bool hasWarnedNoBullet;       // 弾プレハブ未設定の警告を出したか

        private readonly List<Collider2D> groundHits = new List<Collider2D>();

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            gravityBody = GetComponent<GravityBody2D>();
            input = GetComponent<LocalCoopInputHandler>();
            bodyCollider = GetComponent<Collider2D>();

            // Inspector で片方だけ 2P に設定し忘れるミスを防ぐため、入力側の番号を自動で合わせる
            input.SetPlayerId(playerId);

            // 回転して転がらないようにする
            rb.freezeRotation = true;

            if (config == null)
            {
                Debug.LogWarning($"{name}: PlayerConfig が設定されていません。デフォルト値を使います。");
                config = ScriptableObject.CreateInstance<PlayerConfig>();
            }

            if (visualRoot == null)
            {
                visualRoot = transform;
            }
            if (firePoint == null)
            {
                firePoint = transform;
            }

            CurrentHp = config.maxHp;
        }

        private void OnEnable()
        {
            gravityBody.OnGravityFlipped += HandleGravityFlipped;
            TryRegisterToManager();
        }

        private void Start()
        {
            // OnEnable の時点で InGameManager がまだ準備できていなかった場合に備えて、もう一度試す
            TryRegisterToManager();

            UpdateVisualScale();
            OnHpChanged?.Invoke(CurrentHp, MaxHp);
        }

        private void OnDisable()
        {
            gravityBody.OnGravityFlipped -= HandleGravityFlipped;

            if (isRegistered && InGameManager.Instance != null)
            {
                InGameManager.Instance.UnregisterPlayer(playerId);
            }
            isRegistered = false;
        }

        private void Update()
        {
            // 無敵時間を減らす
            if (invincibleTimer > 0f)
            {
                invincibleTimer -= Time.deltaTime;
            }

            // 通常弾のクールタイムを減らす
            if (normalFireCooldown > 0f)
            {
                normalFireCooldown -= Time.deltaTime;
            }

            if (IsControlLocked())
            {
                jumpRequested = false;
                ResetCharge();
                return;
            }

            // 向きの更新
            if (input.MoveX > 0.01f && facing != 1)
            {
                facing = 1;
                UpdateVisualScale();
            }
            else if (input.MoveX < -0.01f && facing != -1)
            {
                facing = -1;
                UpdateVisualScale();
            }

            // ジャンプは FixedUpdate で実行する
            if (input.JumpPressedThisFrame)
            {
                jumpRequested = true;
            }

            // 重力反転（1P は上へ、2P は下へだけ）
            if (input.GravityFlipPressedThisFrame && GravityController.Instance != null)
            {
                GravityController.Instance.TryFlipByPlayer(playerId);
            }

            UpdateShooting();
        }

        private void FixedUpdate()
        {
            IsGrounded = CheckGrounded();

            Vector2 velocity = rb.linearVelocity;

            // ---- 左右移動 ----
            float targetSpeedX = 0f;
            if (!IsControlLocked())
            {
                targetSpeedX = input.MoveX * config.moveSpeed;
            }

            if (IsGrounded)
            {
                // 地上ではすぐに目標スピードにする
                velocity.x = targetSpeedX;
            }
            else
            {
                // 空中では少しだけ滑らかに近づける
                velocity.x = Mathf.Lerp(velocity.x, targetSpeedX, config.airControlRate);
            }

            // ---- ジャンプ（一段だけ） ----
            if (jumpRequested)
            {
                jumpRequested = false;
                if (IsGrounded)
                {
                    // 頭上の方向へ跳ぶ（天井に立っているときは下へ跳ぶ）
                    Vector2 up = gravityBody.GravityUpDirection;
                    velocity.y = up.y * config.jumpForce;
                }
            }

            rb.linearVelocity = velocity;
        }

        // =====================================================================
        // 射撃
        // =====================================================================

        /// <summary>
        /// 射撃の処理。押した瞬間に通常弾、押し続けて離すと溜め弾。
        /// </summary>
        private void UpdateShooting()
        {
            // 押している間は溜める
            if (input.FireHeld)
            {
                float previousRatio = ChargeRatio;
                chargeTimer += Time.deltaTime;
                if (!Mathf.Approximately(previousRatio, ChargeRatio))
                {
                    OnChargeChanged?.Invoke(ChargeRatio);
                }
            }

            // 押した瞬間に通常弾（タップ撃ち）
            if (input.FirePressedThisFrame && normalFireCooldown <= 0f)
            {
                Shoot(false);
                normalFireCooldown = config.normalFireInterval;
            }

            // 離した瞬間、溜めが完了していれば溜め弾
            if (input.FireReleasedThisFrame)
            {
                if (IsFullyCharged)
                {
                    Shoot(true);
                }
                ResetCharge();
            }
        }

        /// <summary>
        /// 弾を1発撃つ。
        /// </summary>
        /// <param name="isCharged">溜め弾なら true。</param>
        private void Shoot(bool isCharged)
        {
            if (bulletPrefab == null)
            {
                // 未設定でも止まらないように、警告を1回だけ出して何もしない
                if (!hasWarnedNoBullet)
                {
                    Debug.LogWarning($"{name}: bulletPrefab が設定されていないため、弾を撃てません。");
                    hasWarnedNoBullet = true;
                }
                return;
            }

            float speed = isCharged ? config.chargeBulletSpeed : config.normalBulletSpeed;
            int damage = isCharged ? config.chargeDamage : config.normalDamage;
            Vector2 direction = new Vector2(facing, 0f);

            PlayerBullet bullet = Instantiate(bulletPrefab, firePoint.position, Quaternion.identity);
            if (isCharged)
            {
                bullet.transform.localScale *= config.chargeBulletScale;
            }
            bullet.Initialize(direction, speed, damage, isCharged, gameObject);

            OnShotFired?.Invoke(isCharged);
        }

        /// <summary>溜めをリセットする。</summary>
        private void ResetCharge()
        {
            if (chargeTimer > 0f)
            {
                chargeTimer = 0f;
                OnChargeChanged?.Invoke(0f);
            }
        }

        // =====================================================================
        // 体力
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。無敵時間中や、もう倒れているときは何もしない。
        /// </summary>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || IsInvincible || amount <= 0)
            {
                return;
            }

            CurrentHp = Mathf.Max(0, CurrentHp - amount);
            invincibleTimer = config.invincibleDuration;
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

            if (knockback != Vector2.zero)
            {
                rb.linearVelocity = knockback;
            }

            if (CurrentHp <= 0)
            {
                Defeat();
            }
        }

        /// <summary>倒れたときの処理。</summary>
        private void Defeat()
        {
            ResetCharge();
            OnDefeated?.Invoke(playerId);

            if (InGameManager.Instance != null)
            {
                InGameManager.Instance.NotifyPlayerDefeated(playerId);
            }
        }

        // =====================================================================
        // その他
        // =====================================================================

        /// <summary>
        /// 操作できない状態なら true。
        /// 倒れているとき、または InGameManager がプレイ中（Chase / Boss）以外のとき。
        /// InGameManager がシーンに無いとき（単体テスト）は操作できる。
        /// </summary>
        private bool IsControlLocked()
        {
            if (!IsAlive)
            {
                return true;
            }
            if (InGameManager.Instance == null)
            {
                return false;
            }
            return !InGameManager.Instance.IsPlaying();
        }

        /// <summary>InGameManager にプレイヤーを登録する（二重登録しないようにフラグで管理）。</summary>
        private void TryRegisterToManager()
        {
            if (isRegistered || InGameManager.Instance == null)
            {
                return;
            }

            InGameManager.Instance.RegisterPlayer(playerId);
            isRegistered = true;
        }

        /// <summary>重力が反転したら、見た目の上下を合わせる。</summary>
        private void HandleGravityFlipped(GravityDirection newDirection)
        {
            UpdateVisualScale();
        }

        /// <summary>
        /// 見た目の Scale を更新する。
        /// X の符号 = 向き（右 +1 / 左 -1）、Y の符号 = 重力（下 +1 / 上 -1 で天井に逆さに立つ）。
        /// </summary>
        private void UpdateVisualScale()
        {
            Vector3 scale = visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * facing;
            scale.y = Mathf.Abs(scale.y) * (gravityBody.CurrentDirection == GravityDirection.Down ? 1f : -1f);
            visualRoot.localScale = scale;
        }

        /// <summary>
        /// 接地判定の円の中心を求める。重力の向きに合わせて、足元側（重力の方向）に置く。
        /// </summary>
        private Vector2 GetGroundCheckPosition()
        {
            Vector2 center = transform.position;
            Vector2 down = -gravityBody.GravityUpDirection;

            if (groundCheckPoint != null)
            {
                // 置かれた位置から「中心からの距離」だけ使い、上下は重力の向きに合わせる
                Vector2 offset = (Vector2)groundCheckPoint.position - center;
                return center + new Vector2(offset.x, 0f) + down * Mathf.Abs(offset.y);
            }

            // 未設定なら、コライダーの下端から groundCheckDistance だけ先まで届く位置に円を置く
            float halfHeight = 0.5f;
            if (bodyCollider != null)
            {
                center = bodyCollider.bounds.center;
                halfHeight = bodyCollider.bounds.extents.y;
            }
            float distance = halfHeight + config.groundCheckDistance - groundCheckRadius;
            return center + down * distance;
        }

        /// <summary>地面（床か天井）に立っているか調べる。</summary>
        private bool CheckGrounded()
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(groundLayers);
            filter.useTriggers = false;

            int count = Physics2D.OverlapCircle(GetGroundCheckPosition(), groundCheckRadius, filter, groundHits);
            for (int i = 0; i < count; i++)
            {
                // 自分自身のコライダーは無視する
                if (groundHits[i].attachedRigidbody != rb)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            // シーンビューで接地判定の位置を確認できるようにする
            if (gravityBody == null)
            {
                gravityBody = GetComponent<GravityBody2D>();
                bodyCollider = GetComponent<Collider2D>();
            }
            if (config == null || gravityBody == null)
            {
                return;
            }

            Gizmos.color = IsGrounded ? Color.green : Color.red;
            Gizmos.DrawWireSphere(GetGroundCheckPosition(), groundCheckRadius);
        }
    }
}
