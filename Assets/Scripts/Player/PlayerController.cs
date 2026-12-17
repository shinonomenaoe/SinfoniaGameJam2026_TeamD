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
    /// プレイヤーの操作（移動・重力反転・射撃）と被弾を管理する。
    /// ジャンプは無く、上下の移動・回避は空中でも使える「重力反転」で行う。
    /// 射撃は、攻撃ボタンを押している間ずっと通常弾を一定間隔で連射する（溜め撃ちは無し）。
    /// 入力は LocalCoopInputHandler、重力は GravityBody2D から受け取る。
    /// HP は InGameManager のチーム共有HPを使い、無敵時間だけはプレイヤーごとに持つ。
    /// 吸引型機雷などから、短時間の拘束（ApplyStun）と外からの引き寄せ（AddExternalPullVelocity）を受ける。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(GravityBody2D), typeof(LocalCoopInputHandler))]
    public class PlayerController : MonoBehaviour, IDamageable
    {
        // 向きを表す値（右 = 1, 左 = -1）。Scale の X の符号にもそのまま使う
        private const int FacingRight = 1;
        private const int FacingLeft = -1;

        // 左右入力がこれより小さいときは、向きを変えない（スティックのわずかなブレを無視する）
        private const float FacingInputThreshold = 0.01f;

        // コライダーが無いときに使う、体の高さの半分（ワールド単位）
        private const float DefaultHalfHeight = 0.5f;

        // 見た目の Scale の Y の符号（重力が下なら正立 +1、上なら逆さま -1）
        private const float UprightScaleSign = 1f;
        private const float UpsideDownScaleSign = -1f;

        // 無敵中の点滅：この秒数ごとに「普通の見た目」と「薄い見た目」を切り替える
        private const float InvincibleBlinkInterval = 0.08f;

        // 無敵中の点滅で薄くなったときのアルファ（不透明度）
        private const float InvincibleBlinkAlpha = 0.35f;

        // 点滅は「普通」「薄い」の2つの見た目を交互に繰り返す
        private const int BlinkPatternCount = 2;

        [Header("プレイヤー")]
        [Tooltip("1P か 2P か。1P は重力を上へ、2P は下へ反転できる。")]
        [SerializeField] private PlayerId _playerId = PlayerId.Player1;

        [Tooltip("プレイヤーの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private PlayerConfig _config;

        [Header("見た目")]
        [Tooltip("向きや上下反転に合わせて Scale を変える見た目のルート。未設定なら自分自身。")]
        [SerializeField] private Transform _visualRoot;

        [Header("拘束（吸引型機雷などで動けなくなる）")]
        [Tooltip("拘束中の見た目の色（RGB だけ使い、アルファは元のまま）。")]
        [SerializeField] private Color _stunColor = new Color(0.55f, 0.35f, 1f, 1f);

        [Tooltip("拘束中、毎フレーム速度を 0 に近づける割合（0〜1）。1 でピタッと止まる。")]
        [Range(0f, 1f)]
        [SerializeField] private float _stunBrakeRate = 0.3f;

        [Header("射撃")]
        [Tooltip("弾が出る位置。未設定なら自分の位置。")]
        [SerializeField] private Transform _firePoint;

        [Tooltip("撃つ弾のプレハブ。")]
        [SerializeField] private PlayerBullet _bulletPrefab;

        [Header("接地判定")]
        [Tooltip("地面（床・天井・箱など）として扱うレイヤー。プレイヤー自身のレイヤーは入れない。")]
        [SerializeField] private LayerMask _groundLayers;

        [Tooltip("接地判定の位置。未設定ならコライダーの大きさから足元を自動で計算する。")]
        [SerializeField] private Transform _groundCheckPoint;

        [Tooltip("接地判定の円の半径。")]
        [SerializeField] private float _groundCheckRadius = 0.2f;

        // ---- イベント（UI や演出をつなぐ用） ----

        /// <summary>HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnHpChanged;

        /// <summary>
        /// 溜めの割合が変わったときに呼ばれる。引数は 0〜1。
        /// 溜め撃ちは廃止したので、開始時に 0 を1回流すだけ（古い UI がつないでいても壊れないように残している）。
        /// </summary>
        public event Action<float> OnChargeChanged;

        /// <summary>弾を撃ったときに呼ばれる。引数は溜め弾なら true（溜め撃ちは廃止したので、いつも false）。</summary>
        public event Action<bool> OnShotFired;

        /// <summary>倒れたときに呼ばれる。</summary>
        public event Action<PlayerId> OnDefeated;

        /// <summary>拘束が始まったとき（true）と終わったとき（false）に呼ばれる。</summary>
        public event Action<bool> OnStunStateChanged;

        // ---- 公開プロパティ ----

        /// <summary>1P か 2P か。</summary>
        public PlayerId PlayerId => _playerId;

        /// <summary>今の HP（チーム共有）。InGameManager が無いとき（単体テスト）は自分だけの HP。</summary>
        public int CurrentHp => InGameManager.Instance != null ? InGameManager.Instance.TeamCurrentHp : _fallbackHp;

        /// <summary>最大 HP（チーム共有）。InGameManager が無いとき（単体テスト）は PlayerConfig の値。</summary>
        public int MaxHp => InGameManager.Instance != null ? InGameManager.Instance.TeamMaxHp : _config.MaxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>無敵時間中なら true。</summary>
        public bool IsInvincible => _invincibleTimer > 0f;

        /// <summary>地面（床か天井）に立っているなら true。</summary>
        public bool IsGrounded { get; private set; }

        /// <summary>溜めの割合（0〜1）。溜め撃ちは廃止したので、いつも 0。</summary>
        public float ChargeRatio => 0f;

        /// <summary>溜めが完了しているなら true。溜め撃ちは廃止したので、いつも false。</summary>
        public bool IsFullyCharged => false;

        /// <summary>拘束中（左右に動けない）なら true。</summary>
        public bool IsStunned => _stunTimer > 0f;

        // ---- 内部で使う変数 ----
        private Rigidbody2D _rigidbody;
        private GravityBody2D _gravityBody;
        private LocalCoopInputHandler _input;
        private Collider2D _bodyCollider;

        private int _facing = FacingRight; // 向き（FacingRight か FacingLeft）
        private float _normalFireCooldown; // 通常弾を次に撃てるまでの時間
        private float _invincibleTimer;    // 無敵時間の残り（プレイヤーごと）
        private float _stunTimer;          // 拘束の残り時間
        private bool _hasWarnedNoBullet;   // 弾プレハブ未設定の警告を出したか

        private int _fallbackHp;                    // InGameManager が無いとき（単体テスト）だけ使う HP
        private InGameManager _subscribedManager;   // HP の変化を購読している InGameManager
        private bool _isDefeated;                   // もう倒れた処理をしたか（二重に倒れないため）

        private Vector2 _tetherPullVelocity;        // 紐（PlayerTether）から渡される引き戻しの速度
        private Vector2 _externalPullVelocity;      // 機雷などから渡される引き寄せの速度（FixedUpdate で使ったら 0 に戻す）

        private SpriteRenderer[] _visualRenderers;  // 無敵中に点滅させる・拘束中に色を変える見た目
        private Color[] _originalColors;            // 色を変える前の、それぞれの色
        private bool _hasChangedVisualColor;        // 今、見た目の色を変えているか（終わったら元に戻すため）

        private readonly List<Collider2D> _groundHits = new List<Collider2D>();

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();
            _gravityBody = GetComponent<GravityBody2D>();
            _input = GetComponent<LocalCoopInputHandler>();
            _bodyCollider = GetComponent<Collider2D>();

            // Inspector で片方だけ 2P に設定し忘れるミスを防ぐため、入力側の番号を自動で合わせる
            _input.SetPlayerId(_playerId);

            // 回転して転がらないようにする
            _rigidbody.freezeRotation = true;

            if (_config == null)
            {
                Debug.LogWarning($"{name}: PlayerConfig が設定されていません。デフォルト値を使います。");
                _config = ScriptableObject.CreateInstance<PlayerConfig>();
            }

            if (_visualRoot == null)
            {
                _visualRoot = transform;
            }
            if (_firePoint == null)
            {
                _firePoint = transform;
            }

            _fallbackHp = _config.MaxHp;

            // 点滅・拘束の色変え用に、見た目の SpriteRenderer と元の色を覚えておく
            _visualRenderers = _visualRoot.GetComponentsInChildren<SpriteRenderer>();
            _originalColors = new Color[_visualRenderers.Length];
            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                _originalColors[i] = _visualRenderers[i].color;
            }
        }

        private void OnEnable()
        {
            _gravityBody.OnGravityFlipped += HandleGravityFlipped;
            TrySubscribeToManager();
        }

        private void Start()
        {
            // OnEnable の時点で InGameManager がまだ準備できていなかった場合に備えて、もう一度試す
            TrySubscribeToManager();

            UpdateVisualScale();
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

            // 溜め撃ちは廃止したので、溜めゲージをつないでいる UI には 0 を伝えておく
            OnChargeChanged?.Invoke(ChargeRatio);
        }

        private void OnDisable()
        {
            _gravityBody.OnGravityFlipped -= HandleGravityFlipped;

            if (_subscribedManager != null)
            {
                _subscribedManager.OnTeamHpChanged -= HandleTeamHpChanged;
            }
            _subscribedManager = null;

            // 無効になったら、紐・機雷の引き寄せと、点滅・拘束の色を止める
            _tetherPullVelocity = Vector2.zero;
            _externalPullVelocity = Vector2.zero;
            RestoreVisualColor();
        }

        public void GrantInvincibility(float seconds)
        {
            if (IsAlive)
                _invincibleTimer = Mathf.Max(_invincibleTimer, seconds);
        }

        private void Update()
        {
            // 無敵時間を減らす
            if (_invincibleTimer > 0f)
            {
                _invincibleTimer -= Time.deltaTime;
            }

            // 拘束時間を減らす（0 になったら拘束が終わったことを知らせる）
            UpdateStunTimer();

            // 無敵中は点滅、拘束中は色を変える（本人の見た目だけ）
            UpdateVisualColor();

            // 通常弾のクールタイムを減らす
            if (_normalFireCooldown > 0f)
            {
                _normalFireCooldown -= Time.deltaTime;
            }

            if (IsControlLocked())
            {
                return;
            }

            // 向きの更新（移動した方向へ弾を撃つ）。拘束中は動けないので向きも変えない
            if (!IsStunned)
            {
                UpdateFacing();
            }

            // 重力反転（1P は上へ、2P は下へだけ）
            if (_input.WasGravityFlipPressedThisFrame && GravityController.Instance != null)
            {
                GravityController.Instance.TryFlipByPlayer(_playerId);
            }

            UpdateShooting();
        }

        private Vector2 _repelVelocity;
        private float _repelUntil;
        private float _nextRepelTime;

        public void RepelFromBoss(Vector2 velocity)
        {
            // Avoid continuous propulsion while the boss follows the camera edge.
            if (Time.fixedTime < _nextRepelTime || velocity.sqrMagnitude == 0f) return;
            _nextRepelTime = Time.fixedTime + 0.55f;
            _repelVelocity = velocity;
            _repelUntil = Time.fixedTime + 0.12f;
        }

        private void FixedUpdate()
        {
            IsGrounded = CheckGrounded();

            Vector2 velocity = _rigidbody.linearVelocity;

            // ---- 左右移動 ----
            if (IsStunned)
            {
                // 拘束中は左右の入力を無視し、上下左右の速度をだんだん 0 に近づける
                velocity = Vector2.Lerp(velocity, Vector2.zero, _stunBrakeRate);
            }
            else
            {
                float targetSpeedX = 0f;
                if (!IsControlLocked())
                {
                    targetSpeedX = _input.MoveX * _config.MoveSpeed;
                }

                if (IsGrounded)
                {
                    // 地上ではすぐに目標スピードにする
                    velocity.x = targetSpeedX;
                }
                else
                {
                    // 空中では少しだけ滑らかに近づける
                    velocity.x = Mathf.Lerp(velocity.x, targetSpeedX, _config.AirControlRate);
                }
            }

            // ---- 機雷などによる引き寄せ（紐と同じ足し方。使ったら次のフレームのために 0 に戻す） ----
            velocity = AddPullVelocity(velocity, _externalPullVelocity);
            _externalPullVelocity = Vector2.zero;

            // ---- 紐（PlayerTether）による引き戻し ----
            if (!IsControlLocked())
            {
                velocity = AddPullVelocity(velocity, _tetherPullVelocity);
            }

            _rigidbody.linearVelocity = Time.fixedTime < _repelUntil ? _repelVelocity : velocity;
        }

        /// <summary>
        /// 引っ張られる速度（紐・機雷）を今の速度に足して返す。
        /// 左右は毎フレーム目標スピードで上書きされるので、そのまま足す。
        /// 上下は毎フレーム足すと加速し続けるため、引っ張る向きに対して最低でもその速度になるようにする。
        /// </summary>
        /// <param name="velocity">今の速度。</param>
        /// <param name="pullVelocity">引っ張られる速度。</param>
        /// <returns>引っ張りを足した後の速度。</returns>
        private static Vector2 AddPullVelocity(Vector2 velocity, Vector2 pullVelocity)
        {
            velocity.x += pullVelocity.x;

            if (pullVelocity.y > 0f)
            {
                velocity.y = Mathf.Max(velocity.y, pullVelocity.y);
            }
            else if (pullVelocity.y < 0f)
            {
                velocity.y = Mathf.Min(velocity.y, pullVelocity.y);
            }
            return velocity;
        }

        // =====================================================================
        // 移動の向き
        // =====================================================================

        /// <summary>左右の入力に合わせて向き（弾を撃つ方向）を変える。</summary>
        private void UpdateFacing()
        {
            if (_input.MoveX > FacingInputThreshold && _facing != FacingRight)
            {
                _facing = FacingRight;
                UpdateVisualScale();
            }
            else if (_input.MoveX < -FacingInputThreshold && _facing != FacingLeft)
            {
                _facing = FacingLeft;
                UpdateVisualScale();
            }
        }

        // =====================================================================
        // 射撃
        // =====================================================================

        /// <summary>
        /// 射撃の処理。攻撃ボタンを押している間、通常弾を NormalFireInterval ごとに撃ち続ける。
        /// 地上でも空中でも、重力反転の途中でも撃てる。向いている方向（_facing）へ撃つ。
        /// </summary>
        private void UpdateShooting()
        {
            // 押した瞬間も、押し続けている間も、クールタイムが明けるたびに通常弾を撃つ
            if (_input.IsFireHeld && _normalFireCooldown <= 0f)
            {
                Shoot();
                _normalFireCooldown = _config.NormalFireInterval;
            }
        }

        /// <summary>
        /// 通常弾を1発撃つ。
        /// </summary>
        private void Shoot()
        {
            if (_bulletPrefab == null)
            {
                // 未設定でも止まらないように、警告を1回だけ出して何もしない
                if (!_hasWarnedNoBullet)
                {
                    Debug.LogWarning($"{name}: Bullet Prefab が設定されていないため、弾を撃てません。");
                    _hasWarnedNoBullet = true;
                }
                return;
            }

            // 溜め弾は廃止したので、いつも通常弾として撃つ（溜め弾かどうかの引数は false）
            Vector2 direction = new Vector2(_facing, 0f);

            PlayerBullet bullet = Instantiate(_bulletPrefab, _firePoint.position, Quaternion.identity);
            bullet.Initialize(direction, _config.NormalBulletSpeed, _config.NormalDamage, false, gameObject);

            OnShotFired?.Invoke(false);
        }

        // =====================================================================
        // 拘束・引き寄せ（吸引型機雷などから呼ばれる）
        // =====================================================================

        /// <summary>
        /// 短い時間、拘束する（左右に動けなくなり、速度もだんだん止まる）。
        /// すでに拘束中なら、残り時間が長いほうを使う。
        /// </summary>
        /// <param name="duration">拘束する秒数。</param>
        public void ApplyStun(float duration)
        {
            if (!IsAlive || duration <= 0f)
            {
                return;
            }

            bool wasStunned = IsStunned;
            _stunTimer = Mathf.Max(_stunTimer, duration);

            if (!wasStunned)
            {
                OnStunStateChanged?.Invoke(true);
            }
        }

        /// <summary>
        /// 外から引き寄せる速度を足す（吸引型機雷など）。
        /// 次の FixedUpdate で移動の速度に足し、使ったら 0 に戻る。毎フレーム呼んで引っ張り続ける。
        /// </summary>
        /// <param name="velocity">引き寄せる速度。</param>
        public void AddExternalPullVelocity(Vector2 velocity)
        {
            _externalPullVelocity += velocity;
        }

        /// <summary>拘束の残り時間を減らし、0 になったら拘束が終わったことを知らせる。</summary>
        private void UpdateStunTimer()
        {
            if (!IsStunned)
            {
                return;
            }

            _stunTimer -= Time.deltaTime;
            if (!IsStunned)
            {
                EndStun();
            }
        }

        /// <summary>拘束を終わらせる。</summary>
        private void EndStun()
        {
            _stunTimer = 0f;
            OnStunStateChanged?.Invoke(false);
        }

        // =====================================================================
        // 体力
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。無敵時間中や、もう倒れているときは何もしない。
        /// HP はチーム共有なので InGameManager に減らしてもらう。無敵時間とノックバックは自分だけ。
        /// </summary>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || IsInvincible || amount <= 0)
            {
                return;
            }

            // 無敵時間はプレイヤーごと（もう1人は無敵にならない）
            _invincibleTimer = _config.InvincibleDuration;

            // ノックバックは被弾した本人だけ
            if (knockback != Vector2.zero)
            {
                _rigidbody.linearVelocity = knockback;
            }

            if (InGameManager.Instance != null)
            {
                // HP が変わると OnTeamHpChanged → HandleTeamHpChanged が呼ばれる
                InGameManager.Instance.DamageTeam(amount, _playerId);
                return;
            }

            // InGameManager が無いとき（単体テスト）は自分の HP を減らす
            _fallbackHp = Mathf.Max(0, _fallbackHp - amount);
            OnHpChanged?.Invoke(_fallbackHp, _config.MaxHp);
            if (_fallbackHp <= 0 && !_isDefeated)
            {
                Defeat();
            }
        }

        /// <summary>
        /// 紐（PlayerTether）から引き戻しの速度を受け取る。FixedUpdate で移動の速度に足す。
        /// </summary>
        /// <param name="pullVelocity">引き戻しの速度。引っ張らないときは Vector2.zero。</param>
        public void SetTetherPullVelocity(Vector2 pullVelocity)
        {
            _tetherPullVelocity = pullVelocity;
        }

        /// <summary>チーム共有HPが変わったとき。UI 用のイベントを流し、0 になったら倒れる。</summary>
        private void HandleTeamHpChanged(int hp, int maxHp)
        {
            OnHpChanged?.Invoke(hp, maxHp);

            if (hp <= 0 && !_isDefeated)
            {
                Defeat();
            }
        }

        /// <summary>倒れたときの処理。</summary>
        private void Defeat()
        {
            _isDefeated = true;
            if (IsStunned)
            {
                EndStun();
            }
            OnDefeated?.Invoke(_playerId);
        }

        /// <summary>
        /// 見た目の色を更新する。
        /// 無敵中は点滅（アルファを薄くする）、拘束中は拘束色にする。どちらでもなくなったら元の色に戻す。
        /// </summary>
        private void UpdateVisualColor()
        {
            if (_visualRenderers.Length == 0)
            {
                return;
            }

            if (!IsInvincible && !IsStunned)
            {
                if (_hasChangedVisualColor)
                {
                    RestoreVisualColor();
                }
                return;
            }

            // 残り時間を InvincibleBlinkInterval で区切り、偶数番目は普通・奇数番目は薄くする
            bool isFaded = false;
            if (IsInvincible)
            {
                int blinkStep = Mathf.FloorToInt(_invincibleTimer / InvincibleBlinkInterval);
                isFaded = blinkStep % BlinkPatternCount != 0;
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] == null)
                {
                    continue;
                }
                // 色（RGB）は拘束中なら拘束色、アルファは点滅中なら薄く
                Color color = IsStunned ? _stunColor : _originalColors[i];
                color.a = isFaded ? InvincibleBlinkAlpha : _originalColors[i].a;
                _visualRenderers[i].color = color;
            }
            _hasChangedVisualColor = true;
        }

        /// <summary>点滅・拘束で変えた色を元に戻す。</summary>
        private void RestoreVisualColor()
        {
            if (_visualRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] == null)
                {
                    continue;
                }
                _visualRenderers[i].color = _originalColors[i];
            }
            _hasChangedVisualColor = false;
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

        /// <summary>InGameManager のチーム共有HPの変化を購読する（二重に購読しないように相手を覚えておく）。</summary>
        private void TrySubscribeToManager()
        {
            if (_subscribedManager != null || InGameManager.Instance == null)
            {
                return;
            }

            _subscribedManager = InGameManager.Instance;
            _subscribedManager.OnTeamHpChanged += HandleTeamHpChanged;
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
            Vector3 scale = _visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * _facing;
            scale.y = Mathf.Abs(scale.y) * (_gravityBody.CurrentDirection == GravityDirection.Down ? UprightScaleSign : UpsideDownScaleSign);
            _visualRoot.localScale = scale;
        }

        /// <summary>
        /// 接地判定の円の中心を求める。重力の向きに合わせて、足元側（重力の方向）に置く。
        /// </summary>
        private Vector2 GetGroundCheckPosition()
        {
            Vector2 center = transform.position;
            Vector2 down = -_gravityBody.GravityUpDirection;

            if (_groundCheckPoint != null)
            {
                // 置かれた位置から「中心からの距離」だけ使い、上下は重力の向きに合わせる
                Vector2 offset = (Vector2)_groundCheckPoint.position - center;
                return center + new Vector2(offset.x, 0f) + down * Mathf.Abs(offset.y);
            }

            // 未設定なら、コライダーの下端から PlayerConfig の GroundCheckDistance だけ先まで届く位置に円を置く
            float halfHeight = DefaultHalfHeight;
            if (_bodyCollider != null)
            {
                center = _bodyCollider.bounds.center;
                halfHeight = _bodyCollider.bounds.extents.y;
            }
            float distance = halfHeight + _config.GroundCheckDistance - _groundCheckRadius;
            return center + down * distance;
        }

        /// <summary>地面（床か天井）に立っているか調べる。</summary>
        private bool CheckGrounded()
        {
            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(_groundLayers);
            filter.useTriggers = false;

            int count = Physics2D.OverlapCircle(GetGroundCheckPosition(), _groundCheckRadius, filter, _groundHits);
            for (int i = 0; i < count; i++)
            {
                // 自分自身のコライダーは無視する
                if (_groundHits[i].attachedRigidbody != _rigidbody)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            // シーンビューで接地判定の位置を確認できるようにする
            if (_gravityBody == null)
            {
                _gravityBody = GetComponent<GravityBody2D>();
                _bodyCollider = GetComponent<Collider2D>();
            }
            if (_config == null || _gravityBody == null)
            {
                return;
            }

            Gizmos.color = IsGrounded ? Color.green : Color.red;
            Gizmos.DrawWireSphere(GetGroundCheckPosition(), _groundCheckRadius);
        }
    }
}
