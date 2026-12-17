using System;
using System.Collections.Generic;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Enemies;
using GravityGame.Gimmicks;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// ボスの状態（フェーズ）。
    /// </summary>
    public enum BossPhase
    {
        /// <summary>まだ動いていない。</summary>
        Idle,
        /// <summary>フェーズ2：逃げている（プレイヤーが追いかける）。</summary>
        Chase,
        /// <summary>フェーズ3：ボス部屋で戦っている。</summary>
        Battle,
        /// <summary>倒された。</summary>
        Defeated,
    }

    /// <summary>
    /// ボス戦（BossPhase.Battle）の中の、細かい状態。
    /// 「攻撃」→「移動」→「攻撃」…と繰り返し、移動中に押し潰すと「ダウン」する。
    /// </summary>
    public enum BossBattleSubPhase
    {
        /// <summary>その場で弾やレーザーを撃つ。体当たりダメージなし。</summary>
        Attack,
        /// <summary>次の地点へ移動する。体当たりダメージあり。押し潰されるとダウンする。</summary>
        Move,
        /// <summary>ダウン中。止まっていて、受けるダメージが増える。</summary>
        Down,
    }

    /// <summary>
    /// ボス。InGameManager のステートに合わせて「逃走（Chase）」→「ボス戦（Battle）」と動きを変える。
    /// ボス戦では「攻撃（Attack）」「移動（Move）」「ダウン（Down）」の3つの状態を切り替えて戦う。
    /// </summary>
    public class BossController : MonoBehaviour, IDamageable
    {
        // ビューポート座標で画面の右端・上端を表す値（左端・下端は 0、右端・上端は 1）
        private const float ViewportMax = 1f;

        // ランダムに選ぶとき、敵を選ぶ確率（0.5 で敵と瓦礫が半々）
        private const float EnemySpawnChance = 0.5f;

        // 横の移動量がこれより小さいときは、見た目の向きを変えない
        private const float FacingMoveThreshold = 0.0001f;

        // 見た目の Scale の X の符号（右向き +1、左向き -1）
        private const float FacingRightScaleSign = 1f;
        private const float FacingLeftScaleSign = -1f;

        // 逃走中の反撃：一番近いプレイヤーがこの距離以内にいるときだけ撃つ
        private const float ChaseAttackRange = 14f;

        // 撃ち落とせる弾として撃つときの、弾の HP（1 発で撃ち落とせる）
        private const int DestructibleProjectileHp = 1;

        // 被弾したときに白く光る秒数
        private const float HitFlashDuration = 0.08f;

        [Header("設定")]
        [Tooltip("ボスの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private BossConfig _config;

        [Header("見た目")]
        [Tooltip("進む向きに合わせて左右反転する見た目のルート。未設定なら反転しない。")]
        [SerializeField] private Transform _visualRoot;

        [Header("ダメージ")]
        [Tooltip("押し潰されたときに受けるダメージ。0 以下なら渡された値（GimmickConfig の CrushDamage）をそのまま受ける。" +
                 "GimmickConfig の値は一撃必殺の大きさなので、ボスはこの値で受けるようにしている。")]
        [SerializeField] private int _crushDamage = 6;

        [Header("フェーズ2：逃走")]
        [Tooltip("逃げるときに順番に通る地点。空なら右へまっすぐ逃げる。")]
        [SerializeField] private Transform[] _chaseWaypoints;

        [Tooltip("地点に「着いた」とみなす距離。")]
        [SerializeField] private float _waypointReachDistance = 0.3f;

        [Header("?????")]
        [Tooltip("画面に映っているかを調べるカメラ。未設定なら Camera.main を使う。")]
        [SerializeField] private Camera _targetCamera;
        [Header("フェーズ2：逃走中の反撃")]
        [Tooltip("ON なら、逃走中もプレイヤーを狙って反撃の弾を撃つ。")]
        [SerializeField] private bool _canShootInChase = false;

        [Tooltip("逃走中に反撃の弾を撃つ間隔（秒）。")]
        [SerializeField] private float _chaseAttackInterval = 2.2f;

        [SerializeField, Range(0.25f, 1f)] private float _finalChaseIntervalScale = 0.65f;

        [Tooltip("ON なら、逃走中の反撃は撃ち落とせる弾で撃つ。")]
        [SerializeField] private bool _shouldShootDestructibleInChase = true;

        [Header("生成（敵・瓦礫）")]
        [Tooltip("生み出す雑魚敵のプレハブ（無くてもよい）。")]
        [SerializeField] private EnemyController _enemyPrefab;

        [Tooltip("生み出す瓦礫のプレハブ（無くてもよい）。")]
        [SerializeField] private GravityDebris _debrisPrefab;

        [Tooltip("敵や瓦礫を出す位置。未設定ならボスの位置。ボスの体と重ならない位置にすると良い。")]
        [SerializeField] private Transform _spawnPoint;

        [Tooltip("ボスが出した敵・瓦礫が同時にいられる最大数。")]
        [SerializeField] private int _maxSpawnedEnemies = 4;

        [Tooltip("ON なら、敵と瓦礫の両方があるときランダムに選ぶ。OFF なら交互に出す。")]
        [SerializeField] private bool _shouldChooseSpawnRandomly = false;

        [Tooltip("ON なら、ボス戦でも雑魚敵・瓦礫を生み出す。")]
        [SerializeField] private bool _isBattleSpawningEnabled = false;

        [Header("フェーズ3：ボス戦の流れ")]
        [Tooltip("ON なら、ボス戦が始まったときに HP を満タンに戻す（逃走中のダメージを持ち越さない）。")]
        [SerializeField] private bool _shouldResetHpOnBattleStart = true;

        [Tooltip("攻撃（Attack）状態の秒数。")]
        [SerializeField] private float _attackPhaseDuration = 6.0f;

        [Tooltip("移動（Move）状態の秒数。")]
        [SerializeField] private float _movePhaseDuration = 3.5f;

        [Tooltip("ダウン（Down）状態の秒数。")]
        [SerializeField] private float _downDuration = 3.5f;

        [Tooltip("ダウン中に受けるダメージの倍率。")]
        [SerializeField] private int _downDamageMultiplier = 2;

        [Header("フェーズ3：体当たり（移動中だけ）")]
        [Tooltip("移動中にプレイヤーが触れたときのダメージ。")]
        [SerializeField] private int _contactDamage = 1;

        [Tooltip("移動中にプレイヤーが触れたときに押し返す速さ。")]
        [SerializeField] private float _contactKnockback = 7f;

        [Header("フェーズ3：ボス戦の移動")]
        [Tooltip("ボス戦で巡回する地点。空ならその場で上下にふわふわ浮かぶ。")]
        [SerializeField] private Transform[] _battleWaypoints;

        [Tooltip("ボス戦で巡回するスピード。")]
        [SerializeField] private float _battleMoveSpeed = 3.0f;

        [Tooltip("ふわふわ浮かぶ上下の幅。")]
        [SerializeField] private float _hoverAmplitude = 0.5f;

        [Tooltip("ふわふわ浮かぶ速さ。")]
        [SerializeField] private float _hoverSpeed = 2.0f;

        [Header("フェーズ3：攻撃")]
        [Tooltip("撃つ弾のプレハブ。")]
        [SerializeField] private BossProjectile _projectilePrefab;

        [Tooltip("弾が出る位置。未設定ならボスの位置。")]
        [SerializeField] private Transform _firePoint;

        [Tooltip("弾のスピード。")]
        [SerializeField] private float _projectileSpeed = 8.0f;

        [Tooltip("弾のダメージ。")]
        [SerializeField] private int _projectileDamage = 1;

        [Tooltip("撃ち落とせるミサイル弾のプレハブ（未設定なら通常弾を破壊可能にして代用）。")]
        [SerializeField] private BossProjectile _destructibleProjectilePrefab;

        [Tooltip("ON なら、ボス戦では通常弾と撃ち落とせる弾を交互に撃つ（Bullet Prefabs が空のときだけ使う）。")]
        [SerializeField] private bool _shouldMixDestructibleInBattle = false;

        [Tooltip("ボス戦の攻撃で順番に撃つ弾のプレハブ（BossBulletBase を継承した弾）。空なら Projectile Prefab を撃つ。")]
        [SerializeField] private List<BossBulletBase> _bulletPrefabs = new List<BossBulletBase>();

        [Tooltip("レーザーのプレハブ（無くてもよい）。")]
        [SerializeField] private BossLaserBeam _laserPrefab;

        [Tooltip("弾をこの回数撃つごとに、レーザーを1回撃つ。")]
        [SerializeField] private int _shotsBeforeLaser = 2;

        // ---- イベント ----

        /// <summary>フェーズが変わったときに呼ばれる。引数は（前のフェーズ, 新しいフェーズ）。</summary>
        public event Action<BossPhase, BossPhase> OnPhaseChanged;

        /// <summary>HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnHpChanged;

        /// <summary>ダメージを受けたときに呼ばれる。引数は押し潰されたなら true。</summary>
        public event Action<bool> OnDamaged;

        /// <summary>倒されたときに呼ばれる。</summary>
        public event Action OnDefeated;

        /// <summary>敵や瓦礫を生み出したときに呼ばれる（演出の購読用）。引数は生み出したオブジェクト。</summary>
        public event Action<GameObject> OnObjectSpawned;

        /// <summary>ボス戦の中の状態（攻撃・移動・ダウン）が変わったときに呼ばれる。引数は新しい状態。</summary>
        public event Action<BossBattleSubPhase> OnBattleSubPhaseChanged;

        // ---- 公開プロパティ ----

        /// <summary>今のフェーズ。</summary>
        public BossPhase CurrentPhase { get; private set; } = BossPhase.Idle;

        /// <summary>ボス戦の中の今の状態（ボス戦のときだけ意味がある）。</summary>
        public BossBattleSubPhase BattleSubPhase { get; private set; } = BossBattleSubPhase.Attack;

        /// <summary>今ダウンしているなら true。</summary>
        public bool IsDown => CurrentPhase == BossPhase.Battle && BattleSubPhase == BossBattleSubPhase.Down;

        /// <summary>今、体当たりでプレイヤーにダメージを与えるなら true（ボス戦の移動中だけ）。</summary>
        public bool IsContactDamageActive => CurrentPhase == BossPhase.Battle && BattleSubPhase == BossBattleSubPhase.Move;

        /// <summary>今の HP。</summary>
        public int CurrentHp { get; private set; }

        /// <summary>最大 HP。</summary>
        public int MaxHp => _config.MaxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        // ---- 内部で使う変数 ----
        private Rigidbody2D _rigidbody;      // 付いていれば MovePosition で動かす（無くてもよい）
        private PlayerController[] _players; // 弾を撃つ相手
        private readonly List<GameObject> _spawnedObjects = new List<GameObject>(); // ボスが出した敵・瓦礫

        private int _waypointIndex;                // 次に向かう地点の番号
        private bool _isWaitingAtEdge;
        private bool _hasReachedLastWaypoint;      // 逃走の最後の地点に着いたか
        private float _spawnTimer;
        private float _attackTimer;
        private float _chaseAttackTimer;           // 逃走中の反撃の間隔を数える
        private bool _shouldFireDestructibleNext;  // ボス戦で交互に撃つとき、次は撃ち落とせる弾か
        private bool _shouldSpawnEnemyNext = true; // 交互に出すとき、次は敵か
        private Vector2 _hoverCenter;              // ふわふわ浮かぶ中心
        private float _hoverTime;
        private bool _isSubscribed;

        // ボス戦の状態（攻撃・移動・ダウン）で使う変数
        private float _battleSubPhaseTimer;        // 今の状態になってからの秒数
        private int _bulletIndex;                  // 次に撃つ弾（_bulletPrefabs の番号）
        private int _shotsSinceLaser;              // 前のレーザーから撃った弾の数
        private bool _hasBattleMoveTarget;         // 移動中に向かう地点があるか
        private Vector2 _battleMoveTarget;         // 移動中に向かう地点

        // 警告を何度も出さないためのフラグ
        private bool _hasWarnedNoSpawnPrefab;
        private bool _hasWarnedNoProjectile;

        // 被弾したときに白く光らせる見た目
        private SpriteRenderer[] _flashRenderers;  // 光らせる SpriteRenderer
        private Color[] _originalColors;           // 光らせる前の、それぞれの色
        private float _flashTimer;                 // 白く光っている残り時間
        private bool _isFlashing;                  // 今白く光っているか（光っていないときに色を上書きしないため）

        [SerializeField] private BossShield _shieldPrefab;
        [SerializeField, Min(0f)] private float _repelSpeed = 17f;
        [SerializeField, Min(0f)] private float _repelRadius = 3.5f;
        private BossShield _shield;
        public bool IsShieldBroken => _shield == null || _shield.IsShieldBroken;

        private void RepelPlayers()
        {
            float radius = IsShieldBroken ? _repelRadius : Mathf.Max(_repelRadius, _shield.Radius);
            foreach (PlayerController player in _players)
            {
                if (player == null || !player.isActiveAndEnabled || !player.IsAlive ||
                    player.gameObject.scene != gameObject.scene) continue;
                Vector2 delta = player.transform.position - transform.position;
                if (delta.sqrMagnitude <= radius * radius)
                    player.RepelFromBoss((delta.sqrMagnitude < 0.0001f ? Vector2.left : delta.normalized) * _repelSpeed);
            }
        }

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();

            if (_config == null)
            {
                Debug.LogWarning($"{name}: BossConfig が設定されていません。デフォルト値を使います。");
                _config = ScriptableObject.CreateInstance<BossConfig>();
            }

            CurrentHp = _config.MaxHp;

            // 白く光らせる用に、見た目の SpriteRenderer と元の色を覚えておく（見た目のルートが無ければ自分の下から探す）
            Transform flashRoot = _visualRoot != null ? _visualRoot : transform;
            _flashRenderers = flashRoot.GetComponentsInChildren<SpriteRenderer>();
            _originalColors = new Color[_flashRenderers.Length];
            for (int i = 0; i < _flashRenderers.Length; i++)
            {
                _originalColors[i] = _flashRenderers[i].color;
            }
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // OnEnable の時点で InGameManager がまだ準備できていなかった場合に備えて、もう一度試す
            TrySubscribe();

            _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

            // 今のステートに合わせてフェーズを始める
            if (InGameManager.Instance != null)
            {
                ApplyGameState(InGameManager.Instance.CurrentState);
            }
            else
            {
                Debug.LogWarning($"{name}: InGameManager が見つかりません。StartChasePhase / EnterBattlePhase を呼ぶまで動きません。");
            }
        }

        private void OnDisable()
        {
            ClearSpecial();
            if (_isSubscribed && InGameManager.Instance != null)
            {
                InGameManager.Instance.OnStateChanged -= HandleStateChanged;
            }
            _isSubscribed = false;

            // 光っている途中で無効になっても、元の色に戻しておく
            RestoreFlashColor();
        }

        private void Update()
        {
            UpdateHitFlash();

            if (!CanAct())
            {
                return;
            }

            if (_shield != null && _shield.IsBreaking) return;
            float sumX = 0f;
            int count = 0;
            foreach (PlayerController player in _players)
            {
                if (player != null && player.IsAlive)
                {
                    sumX += player.transform.position.x;
                    count++;
                }
            }
            if (count > 0)
            {
                UpdateFacing(sumX / count - transform.position.x);
            }

            if (CurrentPhase == BossPhase.Chase)
            {
                UpdateSpawning(false);
                UpdateChaseAttack();
            }
            else if (CurrentPhase == BossPhase.Battle)
            {
                if (_isBattleSpawningEnabled)
                {
                    UpdateSpawning(true);
                }
                UpdateBattleSubPhase();
            }
        }

        private void FixedUpdate()
        {
            if (!CanAct())
            {
                return;
            }
            if (_shieldPrefab != null && (CurrentPhase == BossPhase.Chase || CurrentPhase == BossPhase.Battle))
                RepelPlayers();
            if (_shield != null && _shield.IsBreaking) return;
            _special?.Pull();

            if (CurrentPhase == BossPhase.Chase)
            {
                MoveChase();
            }
            else if (CurrentPhase == BossPhase.Battle && BattleSubPhase == BossBattleSubPhase.Move)
            {
                // 攻撃中・ダウン中はその場で止まっている
                MoveBattle();
            }
        }

        // =====================================================================
        // フェーズの切り替え
        // =====================================================================

        /// <summary>
        /// フェーズ2（逃走）を始める。ボス戦中や倒された後は何もしない。
        /// </summary>
        public void StartChasePhase()
        {
            if (!IsAlive || CurrentPhase == BossPhase.Chase || CurrentPhase == BossPhase.Battle)
            {
                return;
            }

            _waypointIndex = 0;
            _isWaitingAtEdge = false;
            _hasReachedLastWaypoint = false;
            _spawnTimer = 0f;
            _chaseAttackTimer = 0f;
            if (_shieldPrefab != null && _shield == null)
                _shield = Instantiate(_shieldPrefab, transform);
            SetPhase(BossPhase.Chase);
        }


        private void ClearChaseThreats()
        {
            foreach (EnemySpawner spawner in FindObjectsByType<EnemySpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (spawner.gameObject.scene == gameObject.scene)
                {
                    spawner.StopSpawning();
                    spawner.enabled = false;
                }
            }

            RemoveThreats<EnemyController>();
            RemoveThreats<FlyingShooterEnemy>();
            RemoveThreats<BossProjectile>();
            RemoveThreats<BossBulletBase>();
            RemoveThreats<BossLaserBeam>();
        }

        private void RemoveThreats<T>() where T : Component
        {
            foreach (T threat in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (threat.gameObject.scene == gameObject.scene)
                {
                    // Destroy is deferred until the end of the frame.
                    threat.gameObject.SetActive(false);
                    Destroy(threat.gameObject);
                }
            }
        }
        /// <summary>
        /// フェーズ3（ボス戦）を始める。InGameManager もボス戦ステートにする。
        /// </summary>
        public void EnterBattlePhase()
        {
            if (!IsAlive || CurrentPhase == BossPhase.Battle)
            {
                return;
            }

            if (_shield != null && _shield.IsBreaking) return;
            if (!IsShieldBroken)
            {
                StartCoroutine(_shield.BreakByRock(EnterBattlePhase));
                return;
            }

            ClearChaseThreats();
            _waypointIndex = 0;
            _spawnTimer = 0f;
            _attackTimer = 0f;
            _shouldFireDestructibleNext = false;
            _bulletIndex = 0;
            _shotsSinceLaser = 0;
            _hoverCenter = transform.position;
            _hoverTime = 0f;

            // 逃走中に受けたダメージは持ち越さない
            if (_shouldResetHpOnBattleStart)
            {
                CurrentHp = MaxHp;
                OnHpChanged?.Invoke(CurrentHp, MaxHp);
            }

            // ボス戦は「攻撃」から始める
            StartBattleSubPhase(BossBattleSubPhase.Attack);

            // 先にフェーズを変えておく（StartBossBattle から HandleStateChanged が呼ばれても二重に始まらない）
            SetPhase(BossPhase.Battle);

            if (InGameManager.Instance != null && InGameManager.Instance.IsPlaying())
            {
                InGameManager.Instance.StartBossBattle();
            }
        }

        /// <summary>フェーズを変えて OnPhaseChanged を発火する。</summary>
        private void SetPhase(BossPhase nextPhase)
        {
            if (CurrentPhase == nextPhase)
            {
                return;
            }

            BossPhase previousPhase = CurrentPhase;
            CurrentPhase = nextPhase;
            OnPhaseChanged?.Invoke(previousPhase, nextPhase);
        }

        /// <summary>ゲームのステートに合わせてフェーズを始める。</summary>
        private void ApplyGameState(GameState state)
        {
            if (state == GameState.Chase)
            {
                StartChasePhase();
            }
            else if (state == GameState.Boss)
            {
                EnterBattlePhase();
            }
        }

        private void HandleStateChanged(GameState previousState, GameState nextState)
        {
            ApplyGameState(nextState);
        }

        /// <summary>今動いてよいなら true（生きていて、プレイ中）。</summary>
        private bool CanAct()
        {
            if (!IsAlive)
            {
                return false;
            }
            if (InGameManager.Instance == null)
            {
                return true;
            }
            return InGameManager.Instance.IsPlaying();
        }

        // =====================================================================
        // フェーズ2：逃走
        // =====================================================================

        /// <summary>逃走の移動。地点を順番に通る。地点が無ければ右へ進む。</summary>
        private void MoveChase()
        {
            float lead = float.PositiveInfinity;
            foreach (PlayerController player in _players)
            {
                if (player != null && player.IsAlive)
                    lead = Mathf.Min(lead, GetPosition().x - player.transform.position.x);
            }
            Camera camera = _targetCamera != null ? _targetCamera : Camera.main;
            if (camera == null || float.IsInfinity(lead))
            {
                return;
            }

            float depth = camera.WorldToViewportPoint(transform.position).z;
            float edge = camera.ViewportToWorldPoint(new Vector3(1f, 0.5f, depth)).x - _config.EdgeInset;
            Vector2 current = GetPosition();
            if (current.x >= edge)
            {
                _isWaitingAtEdge = lead > _config.EscapeDistance;
                MoveTo(new Vector2(edge, current.y));
                return;
            }
            if (_isWaitingAtEdge && lead > _config.EscapeDistance)
            {
                return;
            }

            _isWaitingAtEdge = false;
            float speed = _config.GetChaseSpeed(lead);
            float step = speed * Time.fixedDeltaTime;

            if (_chaseWaypoints == null || _chaseWaypoints.Length == 0)
            {
                MoveTo(new Vector2(Mathf.Min(current.x + step, edge), current.y));
                return;
            }

            if (_hasReachedLastWaypoint)
            {
                return; // 最後の地点で待つ
            }

            Transform waypoint = _chaseWaypoints[_waypointIndex];
            if (waypoint != null)
            {
                Vector2 target = waypoint.position;
                Vector2 next = Vector2.MoveTowards(current, target, step);
                next.x = Mathf.Min(next.x, edge);
                MoveTo(next);

                if (Vector2.Distance(GetPosition(), target) > _waypointReachDistance)
                {
                    return; // まだ着いていない
                }
            }

            // 着いた（または地点が未設定だった）ので次の地点へ
            _waypointIndex++;
            if (_waypointIndex >= _chaseWaypoints.Length)
            {
                _waypointIndex = _chaseWaypoints.Length - 1;
                _hasReachedLastWaypoint = true;
            }
        }

        /// <summary>
        /// 逃走中の反撃。ON のときだけ、間隔を数えて一番近いプレイヤーへ弾を撃つ。
        /// 画面の外にいるときや、プレイヤーが遠いときは撃たない（見えない所から撃たれないようにする）。
        /// </summary>
        private void UpdateChaseAttack()
        {
            if (!_canShootInChase)
            {
                return;
            }

            _chaseAttackTimer += Time.deltaTime;
            float interval = _chaseAttackInterval;
            if (_chaseWaypoints != null && _chaseWaypoints.Length >= 3 &&
                _waypointIndex >= _chaseWaypoints.Length - 2)
                interval *= _finalChaseIntervalScale;

            if (_chaseAttackTimer < interval)
            {
                return;
            }

            PlayerController target = FindNearestAlivePlayer();
            if (target == null || Vector2.Distance(transform.position, target.transform.position) > ChaseAttackRange)
            {
                return;
            }

            _chaseAttackTimer = 0f;
            FireAtNearestPlayer(_shouldShootDestructibleInChase);
        }

        // =====================================================================
        // フェーズ3：ボス戦
        // =====================================================================

        /// <summary>
        /// ボス戦の状態（攻撃・移動・ダウン）の時間を数えて、次の状態へ切り替える。
        /// 攻撃 → 移動 → 攻撃 … と繰り返す。ダウンが終わったら攻撃に戻る。
        /// </summary>
        private void UpdateBattleSubPhase()
        {
            if (_special == null) _battleSubPhaseTimer += Time.deltaTime;
            _specialCooldown = Mathf.Max(0f, _specialCooldown - Time.deltaTime);

            if (BattleSubPhase == BossBattleSubPhase.Attack)
            {
                UpdateAttack();
                if (_battleSubPhaseTimer >= _attackPhaseDuration)
                {
                    StartBattleSubPhase(BossBattleSubPhase.Move);
                }
            }
            else if (BattleSubPhase == BossBattleSubPhase.Move)
            {
                if (_battleSubPhaseTimer >= _movePhaseDuration)
                {
                    StartBattleSubPhase(BossBattleSubPhase.Attack);
                }
            }
            else if (BattleSubPhase == BossBattleSubPhase.Down)
            {
                if (_battleSubPhaseTimer >= _downDuration)
                {
                    StartBattleSubPhase(BossBattleSubPhase.Attack);
                }
            }
        }

        /// <summary>
        /// ボス戦の状態を切り替えて、OnBattleSubPhaseChanged を発火する。
        /// </summary>
        /// <param name="nextSubPhase">新しい状態。</param>
        private void StartBattleSubPhase(BossBattleSubPhase nextSubPhase)
        {
            ClearSpecial();
            BattleSubPhase = nextSubPhase;
            if (_enableSpecialPatterns && nextSubPhase == BossBattleSubPhase.Attack)
            {
                Camera view = _targetCamera != null ? _targetCamera : Camera.main;
                if (view && _specialArt && _specialArt.Ready && _specialCooldown <= 0 && FindNearestAlivePlayer() != null)
                {
                    for (int i = 0; i < PatternCount; i++)
                    {
                        int index = _nextPattern;
                        _nextPattern = (_nextPattern + 1) % PatternCount;
                        bool enabledPattern = index switch
                        {
                            0 => _gravityWell,
                            1 => _airStrike,
                            2 => _shutter,
                            3 => _mines,
                            _ => _replay
                        };
                        if (!enabledPattern) continue;
                        _special = new BossPatterns(_specialArt, view, _players, GetFireOrigin(), index);
                        _specialCooldown = _specialInterval;
                        break;
                    }
                }
            }
            _battleSubPhaseTimer = 0f;

            if (nextSubPhase == BossBattleSubPhase.Attack)
            {
                _attackTimer = 0f;
            }
            else if (nextSubPhase == BossBattleSubPhase.Move)
            {
                ChooseNextBattleMoveTarget();
            }

            OnBattleSubPhaseChanged?.Invoke(nextSubPhase);
        }

        /// <summary>
        /// 移動を始めるときに、次に向かう地点を決める。地点が無ければ、その場でふわふわ浮かぶ準備をする。
        /// </summary>
        private void ChooseNextBattleMoveTarget()
        {
            _hasBattleMoveTarget = false;
            _hoverCenter = GetPosition();
            _hoverTime = 0f;

            if (_battleWaypoints == null || _battleWaypoints.Length == 0)
            {
                return;
            }

            Transform waypoint = _battleWaypoints[_waypointIndex % _battleWaypoints.Length];
            _waypointIndex = (_waypointIndex + 1) % _battleWaypoints.Length;
            if (waypoint == null)
            {
                return; // 未設定の地点なら、今回はその場で浮かぶ
            }

            _battleMoveTarget = waypoint.position;
            _hasBattleMoveTarget = true;
        }

        /// <summary>ボス戦の移動（移動中だけ呼ぶ）。地点があればそこへ向かい、無ければその場で上下にふわふわ浮かぶ。</summary>
        private void MoveBattle()
        {
            if (_hasBattleMoveTarget)
            {
                float step = _battleMoveSpeed * Time.fixedDeltaTime;
                MoveTo(Vector2.MoveTowards(GetPosition(), _battleMoveTarget, step));
                return;
            }

            // ふわふわ浮かぶ（sin で上下させる）
            _hoverTime += Time.fixedDeltaTime;
            float offsetY = Mathf.Sin(_hoverTime * _hoverSpeed) * _hoverAmplitude;
            MoveTo(_hoverCenter + new Vector2(0f, offsetY));
        }

        /// <summary>
        /// ボスをダウンさせる（ボス戦の移動中だけ成功する）。ギミックなど外から呼んでもよい。
        /// </summary>
        /// <returns>ダウンさせられたら true。</returns>
        public bool TryTriggerDown()
        {
            if (!IsAlive || CurrentPhase != BossPhase.Battle || BattleSubPhase != BossBattleSubPhase.Move)
            {
                return false;
            }

            StartBattleSubPhase(BossBattleSubPhase.Down);
            return true;
        }

        [SerializeField] private bool _enableSpecialPatterns = true;
        [SerializeField] private BossPatternArt _specialArt;
        [SerializeField, Min(0f)] private float _specialInterval;
        [SerializeField] private bool _gravityWell = true;
        [SerializeField] private bool _airStrike = true;
        [SerializeField] private bool _shutter = true;
        [SerializeField] private bool _mines = true;
        [SerializeField] private bool _replay = true;
        private const int PatternCount = 5;
        private float _specialCooldown;
        private int _nextPattern;
        private BossPatterns _special;

        private void ClearSpecial()
        {
            _special?.Clear();
            _special = null;
        }

        /// <summary>
        /// 攻撃の間隔を数えて、時間になったら1回攻撃する。
        /// 弾を決まった回数撃つごとに、レーザーを1回撃つ。
        /// </summary>
        private void UpdateAttack()
        {
            if (_special != null)
            {
                if (_special.Tick(Time.deltaTime)) return;
                ClearSpecial();
            }
            _attackTimer += Time.deltaTime;
            if (_attackTimer < _config.AttackInterval)
            {
                return;
            }

            _attackTimer = 0f;

            bool shouldFireLaser = _laserPrefab != null && _shotsSinceLaser >= _shotsBeforeLaser;
            if (shouldFireLaser)
            {
                _shotsSinceLaser = 0;
                FireLaserAtNearestPlayer();
                return;
            }

            _shotsSinceLaser++;
            FireNextBullet();
        }

        /// <summary>
        /// Bullet Prefabs に登録された弾を順番に撃つ。
        /// 1つも登録されていなければ、今までの Projectile Prefab を撃つ。
        /// </summary>
        private void FireNextBullet()
        {
            BossBulletBase prefab = ChooseNextBulletPrefab();
            if (prefab == null)
            {
                // 登録されていないときは今までの弾（混ぜる設定が ON なら撃ち落とせる弾と交互）
                bool isDestructible = false;
                if (_shouldMixDestructibleInBattle)
                {
                    isDestructible = _shouldFireDestructibleNext;
                    _shouldFireDestructibleNext = !_shouldFireDestructibleNext;
                }
                FireAtNearestPlayer(isDestructible);
                return;
            }

            PlayerController target = FindNearestAlivePlayer();
            if (target == null)
            {
                return;
            }

            Vector3 origin = GetFireOrigin();
            Vector2 direction = target.transform.position - origin;

            BossBulletBase bullet = Instantiate(prefab, origin, Quaternion.identity);
            bullet.Initialize(direction, gameObject, target.transform);
        }

        /// <summary>
        /// 次に撃つ弾のプレハブを選ぶ（リストの順番に回す。未設定の枠は飛ばす）。
        /// 1つも無ければ null。
        /// </summary>
        private BossBulletBase ChooseNextBulletPrefab()
        {
            if (_bulletPrefabs == null || _bulletPrefabs.Count == 0)
            {
                return null;
            }

            // 未設定（null）の枠があっても、リスト1周ぶんまでは探す
            for (int i = 0; i < _bulletPrefabs.Count; i++)
            {
                BossBulletBase prefab = _bulletPrefabs[_bulletIndex % _bulletPrefabs.Count];
                _bulletIndex = (_bulletIndex + 1) % _bulletPrefabs.Count;
                if (prefab != null)
                {
                    return prefab;
                }
            }
            return null;
        }

        /// <summary>一番近い生きているプレイヤーへレーザーを撃つ。</summary>
        private void FireLaserAtNearestPlayer()
        {
            PlayerController target = FindNearestAlivePlayer();
            if (target == null)
            {
                return;
            }

            Vector3 origin = GetFireOrigin();
            Vector2 direction = target.transform.position - origin;

            BossLaserBeam laser = Instantiate(_laserPrefab, origin, Quaternion.identity);
            laser.Initialize(origin, direction, gameObject);
        }

        /// <summary>弾が出る位置（未設定ならボスの位置）。</summary>
        private Vector3 GetFireOrigin()
        {
            return _firePoint != null ? _firePoint.position : transform.position;
        }

        /// <summary>
        /// 一番近い生きているプレイヤーへ弾を撃つ。
        /// </summary>
        /// <param name="isDestructible">
        /// 撃ち落とせる弾にするなら true。撃ち落とせる弾のプレハブがあればそれを使い、
        /// 無ければ通常弾を撃ち落とせる設定にして代用する。
        /// </param>
        private void FireAtNearestPlayer(bool isDestructible)
        {
            BossProjectile prefab = _projectilePrefab;
            bool shouldMakeDestructible = false;
            if (isDestructible)
            {
                if (_destructibleProjectilePrefab != null)
                {
                    prefab = _destructibleProjectilePrefab;
                }
                else
                {
                    shouldMakeDestructible = true;
                }
            }

            if (prefab == null)
            {
                if (!_hasWarnedNoProjectile)
                {
                    Debug.LogWarning($"{name}: Projectile Prefab が設定されていないため、弾を撃てません。");
                    _hasWarnedNoProjectile = true;
                }
                return;
            }

            PlayerController target = FindNearestAlivePlayer();
            if (target == null)
            {
                return;
            }

            Vector3 origin = _firePoint != null ? _firePoint.position : transform.position;
            Vector2 direction = target.transform.position - origin;

            BossProjectile projectile = Instantiate(prefab, origin, Quaternion.identity);
            projectile.Initialize(direction, _projectileSpeed, _projectileDamage, gameObject);
            if (shouldMakeDestructible)
            {
                projectile.SetDestructible(true, DestructibleProjectileHp);
            }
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

        // =====================================================================
        // 敵・瓦礫の生成
        // =====================================================================

        /// <summary>
        /// 生成の間隔を数えて、時間になったら敵か瓦礫を1つ出す。
        /// </summary>
        /// <param name="shouldPreferDebris">true なら瓦礫を優先する（ボス戦用）。</param>
        private void UpdateSpawning(bool shouldPreferDebris)
        {
            _spawnTimer += Time.deltaTime;
            if (_spawnTimer < _config.SpawnInterval)
            {
                return;
            }

            _spawnTimer = 0f;
            SpawnMinion(shouldPreferDebris);
        }

        /// <summary>敵か瓦礫を1つ出す。出しすぎていたら何もしない。</summary>
        private void SpawnMinion(bool shouldPreferDebris)
        {
            // 消えたものをリストから取り除いてから数える
            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (_spawnedObjects[i] == null)
                {
                    _spawnedObjects.RemoveAt(i);
                }
            }
            if (_spawnedObjects.Count >= _maxSpawnedEnemies)
            {
                return;
            }

            GameObject prefab = ChoosePrefab(shouldPreferDebris);
            if (prefab == null)
            {
                if (!_hasWarnedNoSpawnPrefab)
                {
                    Debug.LogWarning($"{name}: Enemy Prefab も Debris Prefab も設定されていないため、何も生み出せません。");
                    _hasWarnedNoSpawnPrefab = true;
                }
                return;
            }

            Vector3 position = _spawnPoint != null ? _spawnPoint.position : transform.position;
            GameObject spawned = Instantiate(prefab, position, Quaternion.identity);
            _spawnedObjects.Add(spawned);
            OnObjectSpawned?.Invoke(spawned);
        }

        /// <summary>
        /// 出すプレハブを選ぶ。
        /// ボス戦（shouldPreferDebris）なら瓦礫を優先。逃走中は両方あれば交互（またはランダム）。
        /// </summary>
        private GameObject ChoosePrefab(bool shouldPreferDebris)
        {
            GameObject enemyObject = _enemyPrefab != null ? _enemyPrefab.gameObject : null;
            GameObject debrisObject = _debrisPrefab != null ? _debrisPrefab.gameObject : null;

            // 片方しか無ければそれを使う
            if (enemyObject == null)
            {
                return debrisObject;
            }
            if (debrisObject == null)
            {
                return enemyObject;
            }

            if (shouldPreferDebris)
            {
                return debrisObject;
            }

            bool shouldUseEnemy;
            if (_shouldChooseSpawnRandomly)
            {
                shouldUseEnemy = UnityEngine.Random.value < EnemySpawnChance;
            }
            else
            {
                shouldUseEnemy = _shouldSpawnEnemyNext;
                _shouldSpawnEnemyNext = !_shouldSpawnEnemyNext;
            }
            return shouldUseEnemy ? enemyObject : debrisObject;
        }

        // =====================================================================
        // 体力
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。射撃でも押し潰しでも受ける。HP が 0 になったら倒れる。
        /// </summary>
        /// <param name="amount">ダメージ量。</param>
        /// <param name="knockback">ボスは吹き飛ばないので使わない。</param>
        /// <param name="isCrush">押し潰し攻撃なら true。</param>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || CurrentPhase != BossPhase.Battle)
            {
                return;
            }

            if (isCrush && _crushDamage > 0)
            {
                amount = _crushDamage;
            }
            if (amount <= 0)
            {
                return;
            }

            // ダウン中はボーナスダメージ
            if (IsDown)
            {
                amount *= _downDamageMultiplier;
            }

            // 移動中に押し潰されたらダウンする（HP を減らした後に切り替える）
            bool shouldTriggerDown = isCrush && CurrentPhase == BossPhase.Battle
                                     && BattleSubPhase == BossBattleSubPhase.Move;

            CurrentHp = Mathf.Max(0, CurrentHp - amount);

            // まだ倒れていなければ白く光らせる（倒れたときの色は Defeat 側に任せる）
            if (CurrentHp > 0)
            {
                StartHitFlash();
            }

            OnDamaged?.Invoke(isCrush);
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

            if (CurrentHp <= 0)
            {
                Defeat();
                return;
            }

            if (shouldTriggerDown)
            {
                TryTriggerDown();
            }
        }

        // =====================================================================
        // 体当たり（ボス戦の移動中だけ）
        // =====================================================================

        private void OnCollisionStay2D(Collision2D collision)
        {
            TryContactDamage(collision.collider);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryContactDamage(other);
        }

        /// <summary>
        /// 移動中にプレイヤーが触れていたら、体当たりダメージを与える。
        /// 何度も当たらないように、プレイヤーの無敵時間に任せる。
        /// </summary>
        private void TryContactDamage(Collider2D other)
        {
            if (!IsContactDamageActive || !CanAct() || _contactDamage <= 0)
            {
                return;
            }

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive)
            {
                return;
            }

            // ボスからプレイヤーへの向きに押し返す
            Vector2 pushDirection = ((Vector2)player.transform.position - GetPosition()).normalized;
            IDamageable target = player;
            target.TakeDamage(_contactDamage, pushDirection * _contactKnockback);
        }

        /// <summary>倒されたときの処理。</summary>
        private void Defeat()
        {
            ClearSpecial();
            // 光っている途中なら元の色に戻してから倒れる（倒れたときの色を後から上書きしないため）
            RestoreFlashColor();
            SetPhase(BossPhase.Defeated);
            OnDefeated?.Invoke();

            if (InGameManager.Instance != null)
            {
                InGameManager.Instance.NotifyBossDefeated();
            }
        }

        // =====================================================================
        // その他
        // =====================================================================

        /// <summary>今の位置（2D）。</summary>
        private Vector2 GetPosition()
        {
            if (_rigidbody != null)
            {
                return _rigidbody.position;
            }
            return transform.position;
        }

        /// <summary>
        /// 指定した位置へ動かす。Rigidbody2D があれば MovePosition、無ければ transform を直接動かす。
        /// 進む向きに合わせて見た目を左右反転する。
        /// </summary>
        private void MoveTo(Vector2 nextPosition)
        {
            if (_rigidbody != null)
            {
                _rigidbody.MovePosition(nextPosition);
            }
            else
            {
                transform.position = new Vector3(nextPosition.x, nextPosition.y, transform.position.z);
            }
        }

        // ???????????????????
        private void UpdateFacing(float moveX)
        {
            if (_visualRoot == null || Mathf.Abs(moveX) < FacingMoveThreshold)
            {
                return;
            }

            Vector3 scale = _visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * (moveX > 0f ? FacingRightScaleSign : FacingLeftScaleSign);
            _visualRoot.localScale = scale;
        }

        // =====================================================================
        // 被弾の白いフラッシュ
        // =====================================================================

        /// <summary>見た目を白く光らせる（UpdateHitFlash で時間が来たら元の色に戻す）。</summary>
        private void StartHitFlash()
        {
            for (int i = 0; i < _flashRenderers.Length; i++)
            {
                if (_flashRenderers[i] != null)
                {
                    _flashRenderers[i].color = Color.white;
                }
            }
            _flashTimer = HitFlashDuration;
            _isFlashing = true;
        }

        /// <summary>白く光っている時間を減らし、0 になったら元の色に戻す。</summary>
        private void UpdateHitFlash()
        {
            if (_flashTimer <= 0f)
            {
                return;
            }

            // ヒットストップ中も決まった時間で戻るように実時間を使う
            _flashTimer -= Time.unscaledDeltaTime;
            if (_flashTimer <= 0f)
            {
                RestoreFlashColor();
            }
        }

        /// <summary>白く光らせた色を元に戻す（光っていないときは何もしない）。</summary>
        private void RestoreFlashColor()
        {
            if (!_isFlashing)
            {
                return;
            }

            for (int i = 0; i < _flashRenderers.Length; i++)
            {
                if (_flashRenderers[i] != null)
                {
                    _flashRenderers[i].color = _originalColors[i];
                }
            }
            _flashTimer = 0f;
            _isFlashing = false;
        }

        /// <summary>InGameManager のイベントを購読する（二重に購読しないようにフラグで管理）。</summary>
        private void TrySubscribe()
        {
            if (_isSubscribed || InGameManager.Instance == null)
            {
                return;
            }

            InGameManager.Instance.OnStateChanged += HandleStateChanged;
            _isSubscribed = true;
        }
    }
}
