using System;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Gravity;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Enemies
{
    /// <summary>
    /// 雑魚敵。左右に歩いて、壁や巡回範囲の端で向きを変える。
    /// プレイヤーに触れるとダメージを与える。弾や箱でダメージを受け、
    /// 押し潰される（圧殺）とコミカルに吹き飛んで消える。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(GravityBody2D), typeof(Collider2D))]
    public class EnemyController : MonoBehaviour, IDamageable
    {
        // 向きを変えた直後、すぐにまた向きを変えてガタガタしないための待ち時間
        private const float TurnCooldown = 0.2f;

        [Header("設定")]
        [Tooltip("敵の調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private EnemyConfig config;

        [Header("見た目")]
        [Tooltip("向きや上下反転に合わせて Scale を変える見た目のルート。未設定なら自分自身。")]
        [SerializeField] private Transform visualRoot;

        [Header("移動")]
        [Tooltip("壁として扱うレイヤー（ぶつかったら向きを変える）。")]
        [SerializeField] private LayerMask groundLayers;

        [Tooltip("最初に歩く向き。ON なら右、OFF なら左。")]
        [SerializeField] private bool startMovingRight = false;

        [Header("撃破")]
        [Tooltip("弾で倒されたとき、消えるまでの秒数。0 ならすぐ消える。")]
        [SerializeField] private float normalDestroyDelay = 0f;

        // ---- イベント ----

        /// <summary>ダメージを受けたときに呼ばれる。引数は（今の HP, 最大 HP, 押し潰されたなら true）。</summary>
        public event Action<int, int, bool> OnDamaged;

        /// <summary>倒れたときに呼ばれる。引数は（倒れた敵, 押し潰されたなら true）。</summary>
        public event Action<EnemyController, bool> OnDefeated;

        /// <summary>どれかの敵が倒れたときに呼ばれる（演出用）。引数は（倒れた敵, 押し潰されたなら true）。</summary>
        public static event Action<EnemyController, bool> OnAnyEnemyDefeated;

        // ---- 公開プロパティ ----

        /// <summary>今の HP。</summary>
        public int CurrentHp { get; private set; }

        /// <summary>最大 HP。</summary>
        public int MaxHp => config.maxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>押し潰されて倒れたなら true。</summary>
        public bool WasCrushed { get; private set; }

        // ---- 内部で使う変数 ----
        private Rigidbody2D rb;
        private GravityBody2D gravityBody;
        private Collider2D bodyCollider;

        private int facing = -1;          // 向き（右 = 1, 左 = -1）
        private float startX;             // 巡回の中心になる X 座標
        private float turnCooldownTimer;  // 向きを変えた後の待ち時間

        /// <summary>
        /// 「ドメインリロードなしでプレイ開始」の設定でも、前回のプレイの購読が残らないように static イベントを空にする。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            OnAnyEnemyDefeated = null;
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            gravityBody = GetComponent<GravityBody2D>();
            bodyCollider = GetComponent<Collider2D>();

            // 回転して転がらないようにする
            rb.freezeRotation = true;

            if (config == null)
            {
                Debug.LogWarning($"{name}: EnemyConfig が設定されていません。デフォルト値を使います。");
                config = ScriptableObject.CreateInstance<EnemyConfig>();
            }

            if (visualRoot == null)
            {
                visualRoot = transform;
            }

            gravityBody.GravityMultiplier = config.gravityMultiplier;
            CurrentHp = config.maxHp;
            facing = startMovingRight ? 1 : -1;
            startX = transform.position.x;
        }

        private void OnEnable()
        {
            gravityBody.OnGravityFlipped += HandleGravityFlipped;
        }

        private void OnDisable()
        {
            gravityBody.OnGravityFlipped -= HandleGravityFlipped;
        }

        private void Start()
        {
            UpdateVisualScale();
        }

        private void FixedUpdate()
        {
            // 倒れた後は物理（吹き飛び）に任せる
            if (!IsAlive)
            {
                return;
            }

            if (turnCooldownTimer > 0f)
            {
                turnCooldownTimer -= Time.fixedDeltaTime;
            }

            Vector2 velocity = rb.linearVelocity;

            if (IsPlaying())
            {
                // 巡回範囲の端か、前に壁があれば向きを変える
                if (turnCooldownTimer <= 0f && (IsOutOfPatrolRange() || IsWallAhead()))
                {
                    Turn();
                }
                velocity.x = facing * config.moveSpeed;
            }
            else
            {
                // プレイ中でなければ止まる
                velocity.x = 0f;
            }

            rb.linearVelocity = velocity;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            HandlePlayerContact(collision);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            // 触れ続けているときも、プレイヤーの無敵時間が切れたらまたダメージを与える
            HandlePlayerContact(collision);
        }

        // =====================================================================
        // 体力
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。HP が 0 になったら倒れる。
        /// </summary>
        /// <param name="amount">ダメージ量。</param>
        /// <param name="knockback">吹き飛ばす速度（不要なら省略）。</param>
        /// <param name="isCrush">押し潰し攻撃なら true。</param>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || amount <= 0)
            {
                return;
            }

            CurrentHp = Mathf.Max(0, CurrentHp - amount);
            OnDamaged?.Invoke(CurrentHp, MaxHp, isCrush);

            if (CurrentHp <= 0)
            {
                Defeat(knockback, isCrush);
                return;
            }

            if (knockback != Vector2.zero)
            {
                rb.linearVelocity = knockback;
            }
        }

        /// <summary>
        /// 倒れたときの処理。押し潰されたなら吹き飛び演出、弾なら消える。
        /// </summary>
        private void Defeat(Vector2 knockback, bool isCrush)
        {
            WasCrushed = isCrush;

            OnDefeated?.Invoke(this, isCrush);
            OnAnyEnemyDefeated?.Invoke(this, isCrush);

            if (isCrush)
            {
                StartCrushFly(knockback);
            }
            else
            {
                Destroy(gameObject, normalDestroyDelay);
            }
        }

        /// <summary>
        /// 押し潰されたときの演出：当たり判定を消して、くるくる回りながら斜め上へ吹き飛ぶ。
        /// </summary>
        private void StartCrushFly(Vector2 knockback)
        {
            // もう何にも当たらないようにする
            Collider2D[] colliders = GetComponentsInChildren<Collider2D>();
            foreach (Collider2D col in colliders)
            {
                col.enabled = false;
            }

            // 重力を切って、自由に飛ぶようにする
            gravityBody.SetGravityEnabled(false);
            rb.gravityScale = 0f;
            rb.freezeRotation = false;

            // 横の向き：押された向き（分からなければ今の向きの逆）
            float sideDirection = -facing;
            if (knockback.x > 0.01f)
            {
                sideDirection = 1f;
            }
            else if (knockback.x < -0.01f)
            {
                sideDirection = -1f;
            }

            // 斜め「頭上」方向へ飛ばす（天井に立っているときは下が頭上）
            Vector2 up = gravityBody.GravityUpDirection;
            Vector2 flyDirection = new Vector2(sideDirection * 0.6f, up.y).normalized;
            rb.linearVelocity = flyDirection * config.crushFlySpeed;
            rb.angularVelocity = -sideDirection * config.crushSpinSpeed;

            Destroy(gameObject, config.crushDestroyDelay);
        }

        // =====================================================================
        // 移動
        // =====================================================================

        /// <summary>今動いてよい（プレイ中）なら true。InGameManager が無いとき（単体テスト）も動く。</summary>
        private bool IsPlaying()
        {
            if (InGameManager.Instance == null)
            {
                return true;
            }
            return InGameManager.Instance.IsPlaying();
        }

        /// <summary>巡回範囲の端を越えて、さらに外へ進もうとしているなら true。</summary>
        private bool IsOutOfPatrolRange()
        {
            if (config.patrolDistance <= 0f)
            {
                return false; // 距離の制限なし
            }

            float offset = transform.position.x - startX;
            if (facing > 0 && offset >= config.patrolDistance)
            {
                return true;
            }
            if (facing < 0 && offset <= -config.patrolDistance)
            {
                return true;
            }
            return false;
        }

        /// <summary>進む方向のすぐ前に壁があるなら true。</summary>
        private bool IsWallAhead()
        {
            Vector2 origin = bodyCollider.bounds.center;
            Vector2 direction = new Vector2(facing, 0f);
            float distance = bodyCollider.bounds.extents.x + config.wallCheckDistance;

            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, direction, distance, groundLayers);
            foreach (RaycastHit2D hit in hits)
            {
                // 自分自身のコライダーと、すり抜けるトリガーは無視する
                if (hit.rigidbody == rb || hit.collider.isTrigger)
                {
                    continue;
                }
                return true;
            }
            return false;
        }

        /// <summary>向きを反対にする。</summary>
        private void Turn()
        {
            facing = -facing;
            turnCooldownTimer = TurnCooldown;
            UpdateVisualScale();
        }

        // =====================================================================
        // 接触攻撃
        // =====================================================================

        /// <summary>
        /// ぶつかった相手が生きているプレイヤーなら、押し返しながらダメージを与える。
        /// </summary>
        private void HandlePlayerContact(Collision2D collision)
        {
            if (!IsAlive || !IsPlaying())
            {
                return;
            }

            PlayerController player = collision.collider.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive)
            {
                return;
            }

            // プレイヤーを自分から離れる方向へ押し返す（少しだけ頭上方向にも浮かせる）
            float side = Mathf.Sign(player.transform.position.x - transform.position.x);
            Vector2 up = gravityBody.GravityUpDirection;
            Vector2 knockback = new Vector2(side * config.contactKnockback, up.y * config.contactKnockback * 0.5f);

            player.TakeDamage(config.contactDamage, knockback);
        }

        // =====================================================================
        // 見た目
        // =====================================================================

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
            if (!IsAlive)
            {
                return;
            }

            Vector3 scale = visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * facing;
            scale.y = Mathf.Abs(scale.y) * (gravityBody.CurrentDirection == GravityDirection.Down ? 1f : -1f);
            visualRoot.localScale = scale;
        }
    }
}
