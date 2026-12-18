using System;
using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Enemies
{
    /// <summary>
    /// 空中に浮かんで弾を撃ってくる敵（STG 用）。
    /// 重力の影響を受けないので、床の箱では潰せない。プレイヤーが射撃で撃ち落とす。
    /// その場で上下にふわふわ動き、近くのプレイヤーへ向けて一定間隔で弾を撃つ。
    /// 撃つ直前には「攻撃予兆」として、撃つ方向に警告ラインを出し、体を点滅させる。
    /// プレイヤーに触れるとダメージを与える。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class FlyingShooterEnemy : MonoBehaviour, IDamageable
    {
        // 撃ち落とせる弾として撃つときの、弾の HP（1 発で撃ち落とせる）
        private const int DestructibleProjectileHp = 1;

        // 被弾したときに白く光る秒数
        private const float HitFlashDuration = 0.08f;

        // 見た目の Scale の X の符号（右向き +1、左向き -1）
        private const float FacingRightScaleSign = 1f;
        private const float FacingLeftScaleSign = -1f;

        // 予兆中の点滅：この秒数ごとに「予兆の色」と「元の色」を切り替える
        private const float TelegraphBlinkInterval = 0.08f;

        // 点滅は「予兆の色」「元の色」の2つを交互に繰り返す
        private const int BlinkPatternCount = 2;

        // 予兆ラインは始点と終点の2点で描く
        private const int TelegraphLinePointCount = 2;

        // 予兆ラインのマテリアルが未設定のときに使うシェーダー
        private const string DefaultLineShaderName = "Sprites/Default";

        [Header("体力")]
        [Tooltip("最大HP。プレイヤーの弾がこの回数（通常弾のダメージ 1 の場合）当たると倒れる。1 ならワンパン。")]
        [SerializeField] private int _maxHp = 1;

        [Header("ふわふわ移動")]
        [Tooltip("上下にふわふわ動く幅（ワールド単位）。")]
        [SerializeField] private float _hoverAmplitude = 0.7f;

        [Tooltip("上下に動く速さ。大きいほど早く上下する。")]
        [SerializeField] private float _hoverSpeed = 2.2f;

        [Header("射撃")]
        [Tooltip("この距離以内にプレイヤーがいると弾を撃つ。")]
        [SerializeField] private float _detectRange = 16.0f;

        [Tooltip("弾を撃つ間隔（秒）。")]
        [SerializeField] private float _fireInterval = 2.0f;

        [Tooltip("撃つ弾のプレハブ。")]
        [SerializeField] private BossProjectile _projectilePrefab;

        [Tooltip("弾が出る位置。未設定なら自分の位置。")]
        [SerializeField] private Transform _firePoint;

        [Tooltip("弾のスピード。")]
        [SerializeField] private float _projectileSpeed = 6.5f;

        [Tooltip("弾がプレイヤーに当たったときのダメージ。")]
        [SerializeField] private int _projectileDamage = 1;

        [Tooltip("ON なら、プレイヤーの弾で撃ち落とせる弾として発射する。")]
        [SerializeField] private bool _shouldShootDestructible = true;

        [Header("攻撃予兆")]
        [Tooltip("ON なら、弾を撃つ直前に警告ラインと点滅で予兆を出す。OFF なら予兆なしで撃つ。")]
        [SerializeField] private bool _isTelegraphEnabled = true;

        [Tooltip("予兆を出してから弾を撃つまでの秒数。")]
        [SerializeField] private float _telegraphDuration = 0.45f;

        [Tooltip("警告ラインの色。")]
        [SerializeField] private Color _telegraphLineColor = new Color(1f, 0.2f, 0.2f, 0.8f);

        [Tooltip("警告ラインの太さ。")]
        [SerializeField] private float _telegraphLineWidth = 0.08f;

        [Tooltip("警告ラインの長さ（弾が出る位置から、撃つ方向へ）。")]
        [SerializeField] private float _telegraphLineLength = 10.0f;

        [Tooltip("予兆中に体を点滅させる色。")]
        [SerializeField] private Color _telegraphFlashColor = new Color(1f, 0.4f, 0.2f, 1f);

        [Tooltip("警告ラインに使う LineRenderer。未設定ならプレイ開始時に子オブジェクトとして自動で作る。")]
        [SerializeField] private LineRenderer _telegraphLine;

        [Tooltip("自動で作る警告ラインのマテリアル。未設定なら Sprites/Default で作る。")]
        [SerializeField] private Material _telegraphLineMaterial;

        [Tooltip("自動で作る警告ラインの描画順（大きいほど手前）。")]
        [SerializeField] private int _telegraphSortingOrder = 6;

        [Header("接触攻撃")]
        [Tooltip("プレイヤーに触れたときに与えるダメージ。")]
        [SerializeField] private int _contactDamage = 1;

        [Tooltip("プレイヤーに触れたときに押し返す速さ。")]
        [SerializeField] private float _contactKnockback = 6.0f;

        [Header("見た目")]
        [Tooltip("プレイヤーの方向に合わせて左右反転し、被弾で白く光る見た目のルート。未設定なら自分自身。")]
        [SerializeField] private Transform _visualRoot;

        // ---- イベント ----

        /// <summary>ダメージを受けたときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnDamaged;

        /// <summary>倒れたときに呼ばれる。引数は倒れた敵。</summary>
        public event Action<FlyingShooterEnemy> OnDefeated;

        public bool WasCrushed { get; private set; }

        /// <summary>どれかの飛行敵が倒れたときに呼ばれる（HUD や演出用）。引数は倒れた敵。</summary>
        public static event Action<FlyingShooterEnemy> OnAnyFlyingEnemyDefeated;

        // ---- 公開プロパティ ----

        /// <summary>今の HP。</summary>
        public int CurrentHp { get; private set; }

        /// <summary>最大 HP。</summary>
        public int MaxHp => _maxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>攻撃予兆を出している途中なら true。</summary>
        public bool IsTelegraphing { get; private set; }

        // ---- 内部で使う変数 ----
        private readonly EnemyVisibilityChecker _visibility = new EnemyVisibilityChecker();
        private Rigidbody2D _rigidbody;
        private PlayerController[] _players;   // 狙う相手

        private Vector2 _anchorPosition;       // ふわふわ動く中心（最初の位置）
        private float _hoverTime;              // ふわふわ動きに使う経過時間
        private float _fireTimer;              // 次に弾を撃つまでの経過時間

        private SpriteRenderer[] _visualRenderers; // 白く光らせる見た目
        private Color[] _originalColors;           // 光らせる前の、それぞれの色
        private float _flashTimer;                 // 白く光っている残り時間

        private bool _hasWarnedNoProjectile;   // 弾プレハブ未設定の警告を出したか

        private Vector2 _telegraphDirection;   // 予兆を出した方向（この方向へ撃つ）
        private float _telegraphTimer;         // 予兆を出してからの経過時間
        private Material _runtimeLineMaterial; // 自分で作った警告ラインのマテリアル（OnDestroy で消す）

        private Vector2 _externalPullVelocity; // 機雷などから渡される引き寄せの速度（FixedUpdate で使ったら 0 に戻す）

        /// <summary>
        /// 「ドメインリロードなしでプレイ開始」の設定でも、前回のプレイの購読が残らないように static イベントを空にする。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticEvents()
        {
            OnAnyFlyingEnemyDefeated = null;
        }

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();

            // 重力の影響を受けず、自分で決めた位置へ動く（押されても流されない）
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.gravityScale = 0f;
            _rigidbody.freezeRotation = true;

            if (_visualRoot == null)
            {
                _visualRoot = transform;
            }
            if (_firePoint == null)
            {
                _firePoint = transform;
            }

            CurrentHp = _maxHp;
            _anchorPosition = transform.position;

            // 白く光らせる用に、見た目の SpriteRenderer と元の色を覚えておく
            _visualRenderers = _visualRoot.GetComponentsInChildren<SpriteRenderer>();
            _originalColors = new Color[_visualRenderers.Length];
            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                _originalColors[i] = _visualRenderers[i].color;
            }

            SetUpTelegraphLine();
        }

        private void Start()
        {
            _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        }

        private void OnDisable()
        {
            _visibility.Resume(_rigidbody);
            // 光っている途中・予兆の途中で無効になっても、元の色に戻して予兆を消しておく
            CancelTelegraph();
            RestoreVisualColor();
        }

        private void OnDestroy()
        {
            if (_runtimeLineMaterial != null)
            {
                Destroy(_runtimeLineMaterial);
            }
        }

        private void Update()
        {
            // 白く光っている時間を減らす（ヒットストップ中も決まった時間で戻るように実時間を使う）
            if (_flashTimer > 0f)
            {
                _flashTimer -= Time.unscaledDeltaTime;
                if (_flashTimer <= 0f)
                {
                    RestoreVisualColor();
                }
            }

            if (!IsAlive || !IsPlaying())
            {
                CancelTelegraph();
                return;
            }

            bool visible = _visibility.CanAct(_rigidbody);
            if (IsTelegraphing && _telegraphLine != null)
                _telegraphLine.enabled = visible;
            if (!visible)
                return;

            PlayerController target = FindNearestAlivePlayer();
            if (target == null)
            {
                CancelTelegraph();
                return;
            }

            UpdateFacing(target.transform.position.x);
            UpdateShooting(target);
        }

        private void FixedUpdate()
        {
            if (IsAlive && !_visibility.CanAct(_rigidbody))
            {
                _externalPullVelocity = Vector2.zero;
                return;
            }

            if (!IsAlive || !IsPlaying())
            {
                return;
            }

            // 最初の位置を中心に、sin で上下にふわふわ動く
            _hoverTime += Time.fixedDeltaTime;

            // 機雷などに引き寄せられたら、ふわふわ動く中心ごと動かす（使ったら 0 に戻す）
            _anchorPosition += _externalPullVelocity * Time.fixedDeltaTime;
            _externalPullVelocity = Vector2.zero;

            float offsetY = Mathf.Sin(_hoverTime * _hoverSpeed) * _hoverAmplitude;
            _rigidbody.MovePosition(_anchorPosition + new Vector2(0f, offsetY));
        }

        // =====================================================================
        // 射撃
        // =====================================================================

        /// <summary>
        /// プレイヤーが近くにいる間だけ時間を数え、間隔ごとに弾を撃つ。
        /// 予兆が ON なら、撃つ前に予兆を出し、予兆の時間が終わったら予兆を出した方向へ撃つ。
        /// </summary>
        private void UpdateShooting(PlayerController target)
        {
            // 予兆を出している途中は、プレイヤーが離れても最後まで撃ち切る
            if (IsTelegraphing)
            {
                UpdateTelegraph();
                return;
            }

            float distance = Vector2.Distance(transform.position, target.transform.position);
            if (distance > _detectRange)
            {
                return;
            }

            _fireTimer += Time.deltaTime;
            if (_fireTimer < _fireInterval)
            {
                return;
            }

            _fireTimer = 0f;
            Vector2 direction = target.transform.position - _firePoint.position;

            if (_isTelegraphEnabled && _telegraphDuration > 0f)
            {
                StartTelegraph(direction);
            }
            else
            {
                Fire(direction);
            }
        }

        /// <summary>
        /// 指定した方向へ弾を1発撃つ。
        /// </summary>
        /// <param name="direction">撃つ方向（長さは何でもよい）。</param>
        private void Fire(Vector2 direction)
        {
            if (_projectilePrefab == null)
            {
                // 未設定でも止まらないように、警告を1回だけ出して何もしない
                if (!_hasWarnedNoProjectile)
                {
                    Debug.LogWarning($"{name}: Projectile Prefab が設定されていないため、弾を撃てません。");
                    _hasWarnedNoProjectile = true;
                }
                return;
            }

            Vector3 origin = _firePoint.position;

            BossProjectile projectile = Instantiate(_projectilePrefab, origin, Quaternion.identity);
            projectile.Initialize(direction, _projectileSpeed, _projectileDamage, gameObject);
            if (_shouldShootDestructible)
            {
                projectile.SetDestructible(true, DestructibleProjectileHp);
            }
        }

        // =====================================================================
        // 攻撃予兆
        // =====================================================================

        /// <summary>予兆を始める。撃つ方向をここで決めて、警告ラインを出す。</summary>
        private void StartTelegraph(Vector2 direction)
        {
            IsTelegraphing = true;
            _telegraphTimer = 0f;
            _telegraphDirection = direction.normalized;

            if (_telegraphLine != null)
            {
                _telegraphLine.enabled = true;
            }
            UpdateTelegraphLine();
        }

        /// <summary>予兆の途中の処理。ラインと点滅を更新し、時間が来たら撃つ。</summary>
        private void UpdateTelegraph()
        {
            _telegraphTimer += Time.deltaTime;
            UpdateTelegraphLine();
            UpdateTelegraphFlash();

            if (_telegraphTimer < _telegraphDuration)
            {
                return;
            }

            Vector2 direction = _telegraphDirection;
            CancelTelegraph();
            Fire(direction);
        }

        /// <summary>予兆をやめる（ラインを消して、体の色を元に戻す）。</summary>
        private void CancelTelegraph()
        {
            if (!IsTelegraphing)
            {
                return;
            }

            IsTelegraphing = false;
            if (_telegraphLine != null)
            {
                _telegraphLine.enabled = false;
            }
            // 被弾の白い光が出ている途中なら、そちらに任せる（時間が来たら元の色に戻る）
            if (_flashTimer <= 0f)
            {
                RestoreVisualColor();
            }
        }

        /// <summary>警告ラインを、弾が出る位置から撃つ方向へ伸ばす（ふわふわ動いても付いてくる）。</summary>
        private void UpdateTelegraphLine()
        {
            if (_telegraphLine == null)
            {
                return;
            }

            Vector3 start = _firePoint.position;
            Vector3 end = start + (Vector3)(_telegraphDirection * _telegraphLineLength);
            float charge = Mathf.Clamp01(_telegraphTimer / Mathf.Max(0.001f, _telegraphDuration));
            Color sight = Color.Lerp(_telegraphLineColor, new Color(1f, 0.45f, 0.32f), charge * charge);
            sight.a *= Mathf.Lerp(0.55f, 1f, charge);
            _telegraphLine.startColor = _telegraphLine.endColor = sight;
            _telegraphLine.startWidth = _telegraphLineWidth * Mathf.Lerp(0.65f, 1f, charge);
            _telegraphLine.endWidth = _telegraphLine.startWidth * 0.75f;
            _telegraphLine.SetPosition(0, start);
            _telegraphLine.SetPosition(1, end);
        }

        /// <summary>予兆中は、体を「予兆の色」と「元の色」で交互に点滅させる。</summary>
        private void UpdateTelegraphFlash()
        {
            // 被弾の白い光が出ている途中は、そちらを優先する
            if (_flashTimer > 0f)
            {
                return;
            }

            int blinkStep = Mathf.FloorToInt(_telegraphTimer / TelegraphBlinkInterval);
            bool isFlashColor = blinkStep % BlinkPatternCount == 0;

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] != null)
                {
                    _visualRenderers[i].color = isFlashColor ? _telegraphFlashColor : _originalColors[i];
                }
            }
        }

        /// <summary>
        /// 警告ラインの準備。未設定なら子オブジェクトに LineRenderer を自動で作る。最初は消しておく。
        /// </summary>
        private void SetUpTelegraphLine()
        {
            if (!_isTelegraphEnabled)
            {
                if (_telegraphLine != null)
                {
                    _telegraphLine.enabled = false;
                }
                return;
            }

            if (_telegraphLine == null)
            {
                GameObject lineObject = new GameObject("TelegraphLine");
                lineObject.transform.SetParent(transform, false);
                _telegraphLine = lineObject.AddComponent<LineRenderer>();
                _telegraphLine.sortingOrder = _telegraphSortingOrder;
                _telegraphLine.sharedMaterial = GetOrCreateLineMaterial();
            }

            _telegraphLine.useWorldSpace = true;
            _telegraphLine.positionCount = TelegraphLinePointCount;
            _telegraphLine.startWidth = _telegraphLineWidth;
            _telegraphLine.endWidth = _telegraphLineWidth;
            _telegraphLine.startColor = _telegraphLineColor;
            _telegraphLine.endColor = _telegraphLineColor;
            _telegraphLine.enabled = false;
        }

        /// <summary>警告ラインのマテリアルを返す。未設定なら Sprites/Default で作る（作れなければ null）。</summary>
        private Material GetOrCreateLineMaterial()
        {
            if (_telegraphLineMaterial != null)
            {
                return _telegraphLineMaterial;
            }

            Shader shader = Shader.Find(DefaultLineShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"{name}: シェーダー {DefaultLineShaderName} が見つからないため、警告ラインのマテリアルを作れません。");
                return null;
            }
            _runtimeLineMaterial = new Material(shader);
            return _runtimeLineMaterial;
        }

        // =====================================================================
        // 引き寄せ（吸引型機雷などから呼ばれる）
        // =====================================================================

        /// <summary>
        /// 外から引き寄せる速度を足す（吸引型機雷など）。
        /// 次の FixedUpdate で、ふわふわ動く中心をこの速度で動かし、使ったら 0 に戻る。毎フレーム呼んで引っ張り続ける。
        /// </summary>
        /// <param name="velocity">引き寄せる速度。</param>
        public void AddExternalPullVelocity(Vector2 velocity)
        {
            _externalPullVelocity += velocity;
        }

        // =====================================================================
        // 体力
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。白く光り、HP が 0 になったら倒れて消える。
        /// </summary>
        /// <param name="amount">ダメージ量。</param>
        /// <param name="knockback">空中に固定されているので使わない。</param>
        /// <param name="isCrush">押し潰し攻撃なら true（ダメージは amount のまま受ける）。</param>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || amount <= 0)
            {
                return;
            }

            CurrentHp = Mathf.Max(0, CurrentHp - amount);
            StartHitFlash();
            OnDamaged?.Invoke(CurrentHp, MaxHp);

            if (CurrentHp <= 0)
            {
                CancelTelegraph();
                WasCrushed = isCrush;
                OnDefeated?.Invoke(this);
                OnAnyFlyingEnemyDefeated?.Invoke(this);
                Destroy(gameObject);
            }
        }

        // =====================================================================
        // 接触攻撃
        // =====================================================================

        private void OnCollisionEnter2D(Collision2D collision)
        {
            HandlePlayerContact(collision.collider);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            // 触れ続けているときも、プレイヤーの無敵時間が切れたらまたダメージを与える
            HandlePlayerContact(collision.collider);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            HandlePlayerContact(other);
        }

        /// <summary>
        /// ぶつかった相手が生きているプレイヤーなら、自分から離れる向きに押し返しながらダメージを与える。
        /// </summary>
        private void HandlePlayerContact(Collider2D other)
        {
            if (!IsAlive || !IsPlaying())
            {
                return;
            }

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive)
            {
                return;
            }

            Vector2 awayDirection = ((Vector2)player.transform.position - (Vector2)transform.position).normalized;
            player.TakeDamage(_contactDamage, awayDirection * _contactKnockback);
        }

        // =====================================================================
        // 見た目
        // =====================================================================

        /// <summary>見た目をプレイヤーのいる方へ向ける（右にいれば +、左なら -）。</summary>
        private void UpdateFacing(float targetX)
        {
            float sign = targetX >= transform.position.x ? FacingRightScaleSign : FacingLeftScaleSign;
            Vector3 scale = _visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * sign;
            _visualRoot.localScale = scale;
        }

        /// <summary>見た目を白く光らせる（Update で時間が来たら元の色に戻す）。</summary>
        private void StartHitFlash()
        {
            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] != null)
                {
                    _visualRenderers[i].color = Color.white;
                }
            }
            _flashTimer = HitFlashDuration;
        }

        /// <summary>白く光らせた色を元に戻す。</summary>
        private void RestoreVisualColor()
        {
            if (_visualRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _visualRenderers.Length; i++)
            {
                if (_visualRenderers[i] != null)
                {
                    _visualRenderers[i].color = _originalColors[i];
                }
            }
            _flashTimer = 0f;
        }

        // =====================================================================
        // その他
        // =====================================================================

        /// <summary>
        /// 今動いてよいなら true。InGameManager がシーンに無いとき（単体テスト）は動く。
        /// </summary>
        private static bool IsPlaying()
        {
            return InGameManager.Instance == null || InGameManager.Instance.IsPlaying();
        }

        /// <summary>一番近い生きているプレイヤーを探す。いなければ null。</summary>
        private PlayerController FindNearestAlivePlayer()
        {
            // まだ見つけていない（後からプレイヤーが出てきた）ときは探し直す
            if (_players == null || _players.Length == 0)
            {
                _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            }

            PlayerController nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (PlayerController player in _players)
            {
                if (player == null || !player.IsAlive)
                {
                    continue;
                }

                float distance = Vector2.Distance(transform.position, player.transform.position);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = player;
                }
            }
            return nearest;
        }
    }
}
