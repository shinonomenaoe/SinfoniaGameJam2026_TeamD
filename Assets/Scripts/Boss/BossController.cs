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
    /// ボス。InGameManager のステートに合わせて「逃走（Chase）」→「ボス戦（Battle）」と動きを変える。
    /// 逃走中は画面から消えている時間を数え、長すぎるとゲームオーバー（見失い）にする。
    /// ボス戦では弾を撃ち、重力ギミックの材料（瓦礫）を降らせる。
    /// </summary>
    public class BossController : MonoBehaviour, IDamageable
    {
        [Header("設定")]
        [Tooltip("ボスの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private BossConfig config;

        [Header("見た目")]
        [Tooltip("進む向きに合わせて左右反転する見た目のルート。未設定なら反転しない。")]
        [SerializeField] private Transform visualRoot;

        [Header("ダメージ")]
        [Tooltip("ON なら、逃走中（Chase）でもダメージを受ける。")]
        [SerializeField] private bool chaseDamageAllowed = true;

        [Tooltip("押し潰されたときに受けるダメージ。0 以下なら渡された値（GimmickConfig の crushDamage）をそのまま受ける。" +
                 "GimmickConfig の値は一撃必殺の大きさなので、ボスはこの値で受けるようにしている。")]
        [SerializeField] private int crushDamage = 6;

        [Header("フェーズ2：逃走")]
        [Tooltip("逃げるときに順番に通る地点。空なら右へまっすぐ逃げる。")]
        [SerializeField] private Transform[] chaseWaypoints;

        [Tooltip("地点に「着いた」とみなす距離。")]
        [SerializeField] private float waypointReachDistance = 0.3f;

        [Tooltip("ON なら、最後の地点に着いたら自動でボス戦（Battle）に入る。")]
        [SerializeField] private bool autoEnterBattleAtLastWaypoint = true;

        [Header("フェーズ2：見失い判定")]
        [Tooltip("画面に映っているかを調べるカメラ。未設定なら Camera.main を使う。")]
        [SerializeField] private Camera targetCamera;

        [Tooltip("画面の外にどれだけはみ出しても「映っている」とみなすか（ビューポート比率。0 で画面ぴったり）。")]
        [SerializeField] private float viewportMargin = 0.05f;

        [Tooltip("画面に戻ったとき、見失いタイマーが減るスピードの倍率（大きいほどすぐ 0 に戻る）。")]
        [SerializeField] private float lostRecoverSpeed = 2.0f;

        [Header("生成（敵・瓦礫）")]
        [Tooltip("生み出す雑魚敵のプレハブ（無くてもよい）。")]
        [SerializeField] private EnemyController enemyPrefab;

        [Tooltip("生み出す瓦礫のプレハブ（無くてもよい）。")]
        [SerializeField] private GravityDebris debrisPrefab;

        [Tooltip("敵や瓦礫を出す位置。未設定ならボスの位置。ボスの体と重ならない位置にすると良い。")]
        [SerializeField] private Transform spawnPoint;

        [Tooltip("ボスが出した敵・瓦礫が同時にいられる最大数。")]
        [SerializeField] private int maxSpawnedEnemies = 4;

        [Tooltip("ON なら、敵と瓦礫の両方があるときランダムに選ぶ。OFF なら交互に出す。")]
        [SerializeField] private bool randomSpawnChoice = false;

        [Header("フェーズ3：ボス戦の移動")]
        [Tooltip("ボス戦で巡回する地点。空ならその場で上下にふわふわ浮かぶ。")]
        [SerializeField] private Transform[] battleWaypoints;

        [Tooltip("ボス戦で巡回するスピード。")]
        [SerializeField] private float battleMoveSpeed = 3.0f;

        [Tooltip("ふわふわ浮かぶ上下の幅。")]
        [SerializeField] private float hoverAmplitude = 0.5f;

        [Tooltip("ふわふわ浮かぶ速さ。")]
        [SerializeField] private float hoverSpeed = 2.0f;

        [Header("フェーズ3：攻撃")]
        [Tooltip("撃つ弾のプレハブ。")]
        [SerializeField] private BossProjectile projectilePrefab;

        [Tooltip("弾が出る位置。未設定ならボスの位置。")]
        [SerializeField] private Transform firePoint;

        [Tooltip("弾のスピード。")]
        [SerializeField] private float projectileSpeed = 8.0f;

        [Tooltip("弾のダメージ。")]
        [SerializeField] private int projectileDamage = 1;

        // ---- イベント ----

        /// <summary>フェーズが変わったときに呼ばれる。引数は（前のフェーズ, 新しいフェーズ）。</summary>
        public event Action<BossPhase, BossPhase> OnPhaseChanged;

        /// <summary>HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnHpChanged;

        /// <summary>ダメージを受けたときに呼ばれる。引数は押し潰されたなら true。</summary>
        public event Action<bool> OnDamaged;

        /// <summary>見失いゲージが変わったときに呼ばれる。引数は 0〜1（1 で見失い）。</summary>
        public event Action<float> OnLostProgressChanged;

        /// <summary>見失い警告が切り替わったときに呼ばれる。引数は画面外で警告中なら true。</summary>
        public event Action<bool> OnLostWarningChanged;

        /// <summary>倒されたときに呼ばれる。</summary>
        public event Action OnDefeated;

        /// <summary>敵や瓦礫を生み出したときに呼ばれる（演出の購読用）。引数は生み出したオブジェクト。</summary>
        public event Action<GameObject> OnObjectSpawned;

        // ---- 公開プロパティ ----

        /// <summary>今のフェーズ。</summary>
        public BossPhase CurrentPhase { get; private set; } = BossPhase.Idle;

        /// <summary>今の HP。</summary>
        public int CurrentHp { get; private set; }

        /// <summary>最大 HP。</summary>
        public int MaxHp => config.maxHp;

        /// <summary>生きているなら true。</summary>
        public bool IsAlive => CurrentHp > 0;

        /// <summary>画面の外にいる時間（見失いタイマー、秒）。</summary>
        public float LostTimer { get; private set; }

        /// <summary>見失いゲージの進み具合（0〜1）。1 になるとゲームオーバー。</summary>
        public float LostProgressNormalized
        {
            get
            {
                if (config.bossLostTimeout <= 0f)
                {
                    return IsLostWarningActive ? 1f : 0f;
                }
                return Mathf.Clamp01(LostTimer / config.bossLostTimeout);
            }
        }

        /// <summary>画面外にいて見失い警告が出ているなら true。</summary>
        public bool IsLostWarningActive { get; private set; }

        // ---- 内部で使う変数 ----
        private Rigidbody2D rb;                // 付いていれば MovePosition で動かす（無くてもよい）
        private PlayerController[] players;    // 弾を撃つ相手
        private readonly List<GameObject> spawnedObjects = new List<GameObject>(); // ボスが出した敵・瓦礫

        private int waypointIndex;          // 次に向かう地点の番号
        private bool reachedLastWaypoint;   // 逃走の最後の地点に着いたか
        private float spawnTimer;
        private float attackTimer;
        private bool spawnEnemyNext = true; // 交互に出すとき、次は敵か
        private Vector2 hoverCenter;        // ふわふわ浮かぶ中心
        private float hoverTime;
        private float lastSentLostProgress = -1f;
        private bool lostNotified;          // 見失いを InGameManager に伝えたか
        private bool isSubscribed;

        // 警告を何度も出さないためのフラグ
        private bool hasWarnedNoCamera;
        private bool hasWarnedNoSpawnPrefab;
        private bool hasWarnedNoProjectile;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();

            if (config == null)
            {
                Debug.LogWarning($"{name}: BossConfig が設定されていません。デフォルト値を使います。");
                config = ScriptableObject.CreateInstance<BossConfig>();
            }

            CurrentHp = config.maxHp;
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // OnEnable の時点で InGameManager がまだ準備できていなかった場合に備えて、もう一度試す
            TrySubscribe();

            players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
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
            if (isSubscribed && InGameManager.Instance != null)
            {
                InGameManager.Instance.OnStateChanged -= HandleStateChanged;
            }
            isSubscribed = false;
        }

        private void Update()
        {
            if (!CanAct())
            {
                return;
            }

            if (CurrentPhase == BossPhase.Chase)
            {
                UpdateSpawning(false);
                UpdateLostCheck();
            }
            else if (CurrentPhase == BossPhase.Battle)
            {
                UpdateSpawning(true);
                UpdateAttack();
            }
        }

        private void FixedUpdate()
        {
            if (!CanAct())
            {
                return;
            }

            if (CurrentPhase == BossPhase.Chase)
            {
                MoveChase();
            }
            else if (CurrentPhase == BossPhase.Battle)
            {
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

            waypointIndex = 0;
            reachedLastWaypoint = false;
            spawnTimer = 0f;
            ResetLostState();
            SetPhase(BossPhase.Chase);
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

            waypointIndex = 0;
            spawnTimer = 0f;
            attackTimer = 0f;
            hoverCenter = transform.position;
            hoverTime = 0f;
            ResetLostState();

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
            float step = config.chaseMoveSpeed * Time.fixedDeltaTime;

            if (chaseWaypoints == null || chaseWaypoints.Length == 0)
            {
                MoveTo(GetPosition() + Vector2.right * step);
                return;
            }

            if (reachedLastWaypoint)
            {
                return; // 最後の地点で待つ
            }

            Transform waypoint = chaseWaypoints[waypointIndex];
            if (waypoint != null)
            {
                Vector2 target = waypoint.position;
                MoveTo(Vector2.MoveTowards(GetPosition(), target, step));

                if (Vector2.Distance(GetPosition(), target) > waypointReachDistance)
                {
                    return; // まだ着いていない
                }
            }

            // 着いた（または地点が未設定だった）ので次の地点へ
            waypointIndex++;
            if (waypointIndex >= chaseWaypoints.Length)
            {
                waypointIndex = chaseWaypoints.Length - 1;
                reachedLastWaypoint = true;

                if (autoEnterBattleAtLastWaypoint)
                {
                    EnterBattlePhase();
                }
            }
        }

        /// <summary>
        /// 見失い判定。画面外にいる間はタイマーを増やし、画面に戻ったら減らす。
        /// タイマーが bossLostTimeout を超えたら InGameManager に見失いを伝える。
        /// </summary>
        private void UpdateLostCheck()
        {
            Camera cam = targetCamera;
            if (cam == null)
            {
                cam = Camera.main;
            }
            if (cam == null)
            {
                if (!hasWarnedNoCamera)
                {
                    Debug.LogWarning($"{name}: カメラが見つからないため、見失い判定をしません。");
                    hasWarnedNoCamera = true;
                }
                return;
            }

            bool isVisible = IsVisibleFrom(cam);

            if (isVisible)
            {
                LostTimer = Mathf.Max(0f, LostTimer - Time.deltaTime * lostRecoverSpeed);
            }
            else
            {
                LostTimer += Time.deltaTime;
            }

            SetLostWarning(!isVisible);
            SendLostProgressIfChanged();

            if (!lostNotified && !isVisible && LostTimer >= config.bossLostTimeout)
            {
                lostNotified = true;
                if (InGameManager.Instance != null)
                {
                    InGameManager.Instance.NotifyBossLost();
                }
            }
        }

        /// <summary>ボスがカメラに映っているか調べる。</summary>
        private bool IsVisibleFrom(Camera cam)
        {
            Vector3 viewport = cam.WorldToViewportPoint(transform.position);
            if (viewport.z < 0f)
            {
                return false;
            }

            bool insideX = viewport.x >= -viewportMargin && viewport.x <= 1f + viewportMargin;
            bool insideY = viewport.y >= -viewportMargin && viewport.y <= 1f + viewportMargin;
            return insideX && insideY;
        }

        /// <summary>見失い警告のオン・オフを切り替える（変わったときだけイベントを発火）。</summary>
        private void SetLostWarning(bool active)
        {
            if (IsLostWarningActive == active)
            {
                return;
            }

            IsLostWarningActive = active;
            OnLostWarningChanged?.Invoke(active);
        }

        /// <summary>見失いゲージが変わっていたらイベントを発火する。</summary>
        private void SendLostProgressIfChanged()
        {
            float progress = LostProgressNormalized;
            if (Mathf.Abs(progress - lastSentLostProgress) < 0.001f)
            {
                return;
            }

            lastSentLostProgress = progress;
            OnLostProgressChanged?.Invoke(progress);
        }

        /// <summary>見失いタイマーと警告をリセットする。</summary>
        private void ResetLostState()
        {
            LostTimer = 0f;
            lostNotified = false;
            SetLostWarning(false);
            SendLostProgressIfChanged();
        }

        // =====================================================================
        // フェーズ3：ボス戦
        // =====================================================================

        /// <summary>ボス戦の移動。地点があれば巡回、無ければその場でふわふわ浮かぶ。</summary>
        private void MoveBattle()
        {
            if (battleWaypoints != null && battleWaypoints.Length > 0)
            {
                Transform waypoint = battleWaypoints[waypointIndex % battleWaypoints.Length];
                if (waypoint == null)
                {
                    waypointIndex = (waypointIndex + 1) % battleWaypoints.Length;
                    return;
                }

                Vector2 target = waypoint.position;
                float step = battleMoveSpeed * Time.fixedDeltaTime;
                MoveTo(Vector2.MoveTowards(GetPosition(), target, step));

                if (Vector2.Distance(GetPosition(), target) <= waypointReachDistance)
                {
                    waypointIndex = (waypointIndex + 1) % battleWaypoints.Length;
                }
                return;
            }

            // ふわふわ浮かぶ（sin で上下させる）
            hoverTime += Time.fixedDeltaTime;
            float offsetY = Mathf.Sin(hoverTime * hoverSpeed) * hoverAmplitude;
            MoveTo(hoverCenter + new Vector2(0f, offsetY));
        }

        /// <summary>攻撃の間隔を数えて、時間になったら一番近いプレイヤーへ弾を撃つ。</summary>
        private void UpdateAttack()
        {
            attackTimer += Time.deltaTime;
            if (attackTimer < config.attackInterval)
            {
                return;
            }

            attackTimer = 0f;
            FireAtNearestPlayer();
        }

        /// <summary>一番近い生きているプレイヤーへ弾を撃つ。</summary>
        private void FireAtNearestPlayer()
        {
            if (projectilePrefab == null)
            {
                if (!hasWarnedNoProjectile)
                {
                    Debug.LogWarning($"{name}: projectilePrefab が設定されていないため、弾を撃てません。");
                    hasWarnedNoProjectile = true;
                }
                return;
            }

            PlayerController target = FindNearestAlivePlayer();
            if (target == null)
            {
                return;
            }

            Vector3 origin = firePoint != null ? firePoint.position : transform.position;
            Vector2 direction = target.transform.position - origin;

            BossProjectile projectile = Instantiate(projectilePrefab, origin, Quaternion.identity);
            projectile.Initialize(direction, projectileSpeed, projectileDamage, gameObject);
        }

        /// <summary>一番近い生きているプレイヤーを探す。いなければ null。</summary>
        private PlayerController FindNearestAlivePlayer()
        {
            // まだ見つけていない（後からプレイヤーが出てきた）ときは探し直す
            if (players == null || players.Length == 0)
            {
                players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            }

            PlayerController nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (PlayerController player in players)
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
        /// <param name="preferDebris">true なら瓦礫を優先する（ボス戦用）。</param>
        private void UpdateSpawning(bool preferDebris)
        {
            spawnTimer += Time.deltaTime;
            if (spawnTimer < config.spawnInterval)
            {
                return;
            }

            spawnTimer = 0f;
            SpawnMinion(preferDebris);
        }

        /// <summary>敵か瓦礫を1つ出す。出しすぎていたら何もしない。</summary>
        private void SpawnMinion(bool preferDebris)
        {
            // 消えたものをリストから取り除いてから数える
            for (int i = spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (spawnedObjects[i] == null)
                {
                    spawnedObjects.RemoveAt(i);
                }
            }
            if (spawnedObjects.Count >= maxSpawnedEnemies)
            {
                return;
            }

            GameObject prefab = ChoosePrefab(preferDebris);
            if (prefab == null)
            {
                if (!hasWarnedNoSpawnPrefab)
                {
                    Debug.LogWarning($"{name}: enemyPrefab も debrisPrefab も設定されていないため、何も生み出せません。");
                    hasWarnedNoSpawnPrefab = true;
                }
                return;
            }

            Vector3 position = spawnPoint != null ? spawnPoint.position : transform.position;
            GameObject spawned = Instantiate(prefab, position, Quaternion.identity);
            spawnedObjects.Add(spawned);
            OnObjectSpawned?.Invoke(spawned);
        }

        /// <summary>
        /// 出すプレハブを選ぶ。
        /// ボス戦（preferDebris）なら瓦礫を優先。逃走中は両方あれば交互（またはランダム）。
        /// </summary>
        private GameObject ChoosePrefab(bool preferDebris)
        {
            GameObject enemyObject = enemyPrefab != null ? enemyPrefab.gameObject : null;
            GameObject debrisObject = debrisPrefab != null ? debrisPrefab.gameObject : null;

            // 片方しか無ければそれを使う
            if (enemyObject == null)
            {
                return debrisObject;
            }
            if (debrisObject == null)
            {
                return enemyObject;
            }

            if (preferDebris)
            {
                return debrisObject;
            }

            bool useEnemy;
            if (randomSpawnChoice)
            {
                useEnemy = UnityEngine.Random.value < 0.5f;
            }
            else
            {
                useEnemy = spawnEnemyNext;
                spawnEnemyNext = !spawnEnemyNext;
            }
            return useEnemy ? enemyObject : debrisObject;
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
            if (!IsAlive)
            {
                return;
            }

            // 動き出す前と、ダメージ無効の逃走中は受けない
            if (CurrentPhase == BossPhase.Idle)
            {
                return;
            }
            if (CurrentPhase == BossPhase.Chase && !chaseDamageAllowed)
            {
                return;
            }

            if (isCrush && crushDamage > 0)
            {
                amount = crushDamage;
            }
            if (amount <= 0)
            {
                return;
            }

            CurrentHp = Mathf.Max(0, CurrentHp - amount);
            OnDamaged?.Invoke(isCrush);
            OnHpChanged?.Invoke(CurrentHp, MaxHp);

            if (CurrentHp <= 0)
            {
                Defeat();
            }
        }

        /// <summary>倒されたときの処理。</summary>
        private void Defeat()
        {
            ResetLostState();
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
            if (rb != null)
            {
                return rb.position;
            }
            return transform.position;
        }

        /// <summary>
        /// 指定した位置へ動かす。Rigidbody2D があれば MovePosition、無ければ transform を直接動かす。
        /// 進む向きに合わせて見た目を左右反転する。
        /// </summary>
        private void MoveTo(Vector2 nextPosition)
        {
            float moveX = nextPosition.x - GetPosition().x;
            UpdateFacing(moveX);

            if (rb != null)
            {
                rb.MovePosition(nextPosition);
            }
            else
            {
                transform.position = new Vector3(nextPosition.x, nextPosition.y, transform.position.z);
            }
        }

        /// <summary>見た目を進む向きに合わせる（右へ進むなら +、左なら -）。</summary>
        private void UpdateFacing(float moveX)
        {
            if (visualRoot == null || Mathf.Abs(moveX) < 0.0001f)
            {
                return;
            }

            Vector3 scale = visualRoot.localScale;
            scale.x = Mathf.Abs(scale.x) * (moveX > 0f ? 1f : -1f);
            visualRoot.localScale = scale;
        }

        /// <summary>InGameManager のイベントを購読する（二重に購読しないようにフラグで管理）。</summary>
        private void TrySubscribe()
        {
            if (isSubscribed || InGameManager.Instance == null)
            {
                return;
            }

            InGameManager.Instance.OnStateChanged += HandleStateChanged;
            isSubscribed = true;
        }
    }
}
