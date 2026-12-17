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

        // 向きを表す値（右 = 1, 左 = -1）。Scale の X の符号にもそのまま使う
        private const int FacingRight = 1;
        private const int FacingLeft = -1;

        // 押された向きがこれより小さいときは「横向きの力が無い」とみなす
        private const float KnockbackSideThreshold = 0.01f;

        // 圧殺で吹き飛ぶときの、横方向の強さ（頭上方向を 1 としたときの割合。斜め上に飛ばす）
        private const float CrushFlySideRate = 0.6f;

        // 接触でプレイヤーを押し返すとき、頭上方向に浮かせる強さ（横に押す強さに対する割合）
        private const float ContactKnockbackUpRate = 0.5f;

        // 見た目の Scale の Y の符号（重力が下なら正立 +1、上なら逆さま -1）
        private const float UprightScaleSign = 1f;
        private const float UpsideDownScaleSign = -1f;

        [Header("設定")]
        [Tooltip("敵の調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private EnemyConfig _config;

        [Header("見た目")]
        [Tooltip("向きや上下反転に合わせて Scale を変える見た目のルート。未設定なら自分自身。")]
        [SerializeField] private Transform _visualRoot;

        [Header("移動")]
        [Tooltip("壁として扱うレイヤー（ぶつかったら向きを変える）。")]
        [SerializeField] private LayerMask _groundLayers;

        [Tooltip("最初に歩く向き。ON なら右、OFF なら左。")]
        [SerializeField] private bool _shouldStartMovingRight = false;

        [Header("撃破")]
        [Tooltip("弾で倒されたとき、消えるまでの秒数。0 ならすぐ消える。")]
        [SerializeField] private float _normalDestroyDelay = 0f;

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
        public int MaxHp => _config.MaxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>押し潰されて倒れたなら true。</summary>
        public bool WasCrushed { get; private set; }

        // ---- 内部で使う変数 ----
        private readonly EnemyVisibilityChecker _visibility = new EnemyVisibilityChecker();
        private Rigidbody2D _rigidbody;
        private GravityBody2D _gravityBody;
        private Collider2D _bodyCollider;

        private int _facing = FacingLeft; // 向き（FacingRight か FacingLeft）
        private float _startX;            // 巡回の中心になる X 座標
        private float _turnCooldownTimer; // 向きを変えた後の待ち時間
        private Vector2 _externalPullVelocity; // 機雷などから渡される引き寄せの速度（FixedUpdate で使ったら 0 に戻す）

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
            _rigidbody = GetComponent<Rigidbody2D>();
            _gravityBody = GetComponent<GravityBody2D>();
            _bodyCollider = GetComponent<Collider2D>();

            // 回転して転がらないようにする
            _rigidbody.freezeRotation = true;

            if (_config == null)
            {
                Debug.LogWarning($"{name}: EnemyConfig が設定されていません。デフォルト値を使います。");
                _config = ScriptableObject.CreateInstance<EnemyConfig>();
            }

            if (_visualRoot == null)
            {
                _visualRoot = transform;
            }

            _gravityBody.GravityMultiplier = _config.GravityMultiplier;
            CurrentHp = _config.MaxHp;
            _facing = _shouldStartMovingRight ? FacingRight : FacingLeft;
            _startX = transform.position.x;
        }

        private void OnEnable()
        {
            _gravityBody.OnGravityFlipped += HandleGravityFlipped;
        }

        private void OnDisable()
        {
            _visibility.Resume(_rigidbody);
            _gravityBody.OnGravityFlipped -= HandleGravityFlipped;
        }

        private void Start()
        {
            UpdateVisualScale();
        }

        private void FixedUpdate()
        {
            if (IsAlive && !_visibility.CanAct(_rigidbody))
            {
                _externalPullVelocity = Vector2.zero;
                return;
            }

            // 倒れた後は物理（吹き飛び）に任せる
            if (!IsAlive)
            {
                return;
            }

            if (_turnCooldownTimer > 0f)
            {
                _turnCooldownTimer -= Time.fixedDeltaTime;
            }

            Vector2 velocity = _rigidbody.linearVelocity;

            if (IsPlaying())
            {
                // 巡回範囲の端か、前に壁があれば向きを変える
                if (_turnCooldownTimer <= 0f && (IsOutOfPatrolRange() || IsWallAhead()))
                {
                    Turn();
                }
                velocity.x = _facing * _config.MoveSpeed;
            }
            else
            {
                // プレイ中でなければ止まる
                velocity.x = 0f;
            }

            // 機雷などによる引き寄せ。左右はそのまま足し、上下は「引っ張る向きに最低でもその速度」にする（足し続けて加速しないように）
            velocity.x += _externalPullVelocity.x;
            if (_externalPullVelocity.y > 0f)
            {
                velocity.y = Mathf.Max(velocity.y, _externalPullVelocity.y);
            }
            else if (_externalPullVelocity.y < 0f)
            {
                velocity.y = Mathf.Min(velocity.y, _externalPullVelocity.y);
            }
            _externalPullVelocity = Vector2.zero;

            _rigidbody.linearVelocity = velocity;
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
                _rigidbody.linearVelocity = knockback;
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
                Destroy(gameObject, _normalDestroyDelay);
            }
        }

        /// <summary>
        /// 押し潰されたときの演出：当たり判定を消して、くるくる回りながら斜め上へ吹き飛ぶ。
        /// </summary>
        private void StartCrushFly(Vector2 knockback)
        {
            // もう何にも当たらないようにする
            Collider2D[] colliders = GetComponentsInChildren<Collider2D>();
            foreach (Collider2D childCollider in colliders)
            {
                childCollider.enabled = false;
            }

            // 重力を切って、自由に飛ぶようにする
            _gravityBody.SetGravityEnabled(false);
            _rigidbody.gravityScale = 0f;
            _rigidbody.freezeRotation = false;

            // 横の向き：押された向き（分からなければ今の向きの逆）
            float sideDirection = -_facing;
            if (knockback.x > KnockbackSideThreshold)
            {
                sideDirection = FacingRight;
            }
            else if (knockback.x < -KnockbackSideThreshold)
            {
                sideDirection = FacingLeft;
            }

            // 斜め「頭上」方向へ飛ばす（天井に立っているときは下が頭上）
            Vector2 up = _gravityBody.GravityUpDirection;
            Vector2 flyDirection = new Vector2(sideDirection * CrushFlySideRate, up.y).normalized;
            _rigidbody.linearVelocity = flyDirection * _config.CrushFlySpeed;
            _rigidbody.angularVelocity = -sideDirection * _config.CrushSpinSpeed;

            Destroy(gameObject, _config.CrushDestroyDelay);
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
            if (_config.PatrolDistance <= 0f)
            {
                return false; // 距離の制限なし
            }

            float offset = transform.position.x - _startX;
            if (_facing > 0 && offset >= _config.PatrolDistance)
            {
                return true;
            }
            if (_facing < 0 && offset <= -_config.PatrolDistance)
            {
                return true;
            }
            return false;
        }

        /// <summary>進む方向のすぐ前に壁があるなら true。</summary>
        private bool IsWallAhead()
        {
            Vector2 origin = _bodyCollider.bounds.center;
            Vector2 direction = new Vector2(_facing, 0f);
            float distance = _bodyCollider.bounds.extents.x + _config.WallCheckDistance;

            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, direction, distance, _groundLayers);
            foreach (RaycastHit2D hit in hits)
            {
                // 自分自身のコライダーと、すり抜けるトリガーは無視する
                if (hit.rigidbody == _rigidbody || hit.collider.isTrigger)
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
            _facing = -_facing;
            _turnCooldownTimer = TurnCooldown;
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
            Vector2 up = _gravityBody.GravityUpDirection;
            Vector2 knockback = new Vector2(side * _config.ContactKnockback, up.y * _config.ContactKnockback * ContactKnockbackUpRate);

            player.TakeDamage(_config.ContactDamage, knockback);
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

            Vector3 scale = _visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * _facing;
            scale.y = Mathf.Abs(scale.y) * (_gravityBody.CurrentDirection == GravityDirection.Down ? UprightScaleSign : UpsideDownScaleSign);
            _visualRoot.localScale = scale;
        }
    }
}
