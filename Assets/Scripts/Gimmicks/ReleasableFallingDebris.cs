using System;
using System.Collections.Generic;
using GravityGame.Core;
using GravityGame.Enemies;
using GravityGame.Gravity;
using UnityEngine;

namespace GravityGame.Gimmicks
{
    /// <summary>
    /// 固定解除・使い切りの落下瓦礫。
    /// 最初は空中に固定されている（Kinematic）。プレイヤーの弾などでダメージを受けると固定が外れる。
    /// 固定が外れた後、重力反転を合図に（設定によってはすぐに）重力の方向へ落ちる。
    /// 敵や地形への着弾時に消え、復活用コンポーネントがあれば再装填する。
    /// 落ちる先は、落下軌道のラインと着弾地点の円（LineRenderer）で予告する。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class ReleasableFallingDebris : MonoBehaviour, IDamageable
    {
        /// <summary>瓦礫の状態。</summary>
        public enum DebrisState
        {
            /// <summary>空中に固定されている。</summary>
            Locked,
            /// <summary>固定は外れたが、落ちる合図（重力反転）を待っている。</summary>
            Released,
            /// <summary>落ちている。</summary>
            Falling,
            Waiting,
        }

        // 自動で作るラインのマテリアルに使うシェーダー
        private const string DefaultLineShaderName = "Sprites/Default";

        // 1周の角度（ラジアン）
        private const float FullCircleRadians = Mathf.PI * 2f;

        // 落下軌道のラインは始点と終点の2点で描く
        private const int TrajectoryPointCount = 2;

        // 着弾地点の円を何本の線で描くか
        private const int MarkerSegmentCount = 32;

        // GravityController がシーンに無いとき（単体テスト）に使う、落ちる向き（下）
        private const GravityDirection FallbackGravityDirection = GravityDirection.Down;

        [Header("固定解除")]
        [Tooltip("固定が外れるまでに必要なダメージの合計。1 なら弾1発で外れる。")]
        [SerializeField] private int _unlockHp = 1;

        [Tooltip("ON なら、固定が外れたらすぐに落ちる。OFF なら、次の重力反転を合図に落ちる。")]
        [SerializeField] private bool _shouldDropImmediatelyOnRelease = false;

        [Tooltip("????????????????????")]
        [SerializeField] private bool _dropTowardFloor = true;

        [Header("落下")]
        [Tooltip("落ちるときの加速度（大きいほど速く加速する）。")]
        [SerializeField] private float _fallAcceleration = 30.0f;

        [Tooltip("落ちるスピードの上限。")]
        [SerializeField] private float _maxFallSpeed = 20.0f;

        [Tooltip("地形として扱うレイヤー。落下中にぶつかったら着弾して消える。落下軌道の予告にも使う。")]
        [SerializeField] private LayerMask _groundLayers;

        [Header("圧殺")]
        [Tooltip("押し潰したときに与えるダメージ。雑魚敵を一撃で倒せる大きさにする。")]
        [SerializeField] private int _crushDamage = 99;

        [Tooltip("着弾したとき、この半径の中にいる雑魚敵も押し潰す。")]
        [SerializeField] private float _impactSplashRadius = 1.5f;

        [Tooltip("着弾したときの巻き込みで、敵を探すレイヤー（敵のレイヤーを入れる）。")]
        [SerializeField] private LayerMask _enemyLayers = ~0;

        [Header("予告（落下軌道と着弾地点）")]
        [Tooltip("ON なら、落下軌道のラインと着弾地点の円を表示する。")]
        [SerializeField] private bool _isPreviewEnabled = true;

        [Tooltip("落下軌道を探す最大の距離。この先に地形が無ければ、この長さまでラインを伸ばす。")]
        [SerializeField] private float _previewMaxDistance = 30.0f;

        [Tooltip("落下軌道のラインに使う LineRenderer。未設定ならプレイ開始時に子オブジェクトとして自動で作る。")]
        [SerializeField] private LineRenderer _trajectoryLine;

        [Tooltip("着弾地点の円に使う LineRenderer。未設定ならプレイ開始時に子オブジェクトとして自動で作る。")]
        [SerializeField] private LineRenderer _impactMarker;

        [Tooltip("自動で作るラインのマテリアル。未設定なら Sprites/Default で作る。")]
        [SerializeField] private Material _lineMaterial;

        [Tooltip("自動で作るラインの描画順（大きいほど手前）。")]
        [SerializeField] private int _lineSortingOrder = 4;

        [Tooltip("ラインの太さ。")]
        [SerializeField] private float _lineWidth = 0.06f;

        [Tooltip("固定中のラインの色。")]
        [SerializeField] private Color _lockedColor = new Color(1f, 1f, 1f, 0.25f);

        [Tooltip("固定が外れて、落ちる合図を待っているときのラインの色。")]
        [SerializeField] private Color _releasedColor = new Color(1f, 0.8f, 0.2f, 0.7f);

        [Tooltip("落ちているときのラインの色。")]
        [SerializeField] private Color _fallingColor = new Color(1f, 0.25f, 0.2f, 0.9f);

        // ---- イベント ----

        /// <summary>固定が外れたときに呼ばれる。引数はこの瓦礫。</summary>
        public event Action<ReleasableFallingDebris> OnReleased;

        /// <summary>着弾して消える直前に呼ばれる。引数はこの瓦礫。</summary>
        public event Action<ReleasableFallingDebris> OnDestroyed;

        // ---- 公開プロパティ ----

        /// <summary>今の状態。</summary>
        public DebrisState State { get; private set; } = DebrisState.Locked;

        /// <summary>まだ使われていない（着弾していない）なら true。弾はこの瓦礫に当たって止まる。</summary>
        public bool IsAlive => !_hasLanded;

        // ---- 内部で使う変数 ----
        [SerializeField, Min(0)] private int _playerDamage;
        private bool _scheduled;
        private Rigidbody2D _rigidbody;

        internal void ScheduleDrop(GravityDirection direction, float warning)
        {
            _scheduled = true;
            _fallDirection = ToVector(direction);
            _rigidbody.simulated = false;
            StartCoroutine(DropAfterWarning(direction, warning));
        }

        private System.Collections.IEnumerator DropAfterWarning(GravityDirection direction, float warning)
        {
            if (warning > 0f) yield return new WaitForSeconds(warning);
            _rigidbody.simulated = true;
            StartFalling(direction);
            Destroy(gameObject, 20f);
        }
        private int _currentUnlockHp;           // 固定が外れるまでの残りダメージ
        private LineRenderer _band;
        private LineRenderer _innerRing;
        private float _arrowPhase;
        private readonly LineRenderer[] _arrows = new LineRenderer[3];
        private Texture2D _dashTexture;
        private Vector2 _fallDirection;         // 落ちる向き（落ち始めたときに決める）
        private float _lastFallSpeed;           // 1つ前の FixedUpdate の落下スピード
        private bool _hasLanded;                // もう着弾したか（二重に着弾しないため）
        private bool _isSubscribed;             // GravityController のイベントを購読しているか
        private Material _runtimeLineMaterial;  // 自分で作ったラインのマテリアル（OnDestroy で消す）

        // 巻き込みで見つかったコライダー（毎回 new しないように使い回す）
        private readonly List<Collider2D> _splashHits = new List<Collider2D>();

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();

            // 最初は空中に固定する（重力でも押されても動かない）
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.gravityScale = 0f; // Unity 標準の重力は使わず、自分で落とす
            _rigidbody.linearVelocity = Vector2.zero;
            _rigidbody.freezeRotation = true;

            _currentUnlockHp = _unlockHp;

            SetUpPreviewLines();
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // OnEnable の時点で GravityController がまだ準備できていなかった場合に備えて、もう一度試す
            TrySubscribe();
        }

        private void OnDisable()
        {
            if (_isSubscribed && GravityController.Instance != null)
            {
                GravityController.Instance.OnGravityChanged -= HandleGravityChanged;
            }
            _isSubscribed = false;
        }

        private void OnDestroy()
        {
            if (_dashTexture != null) Destroy(_dashTexture);
            if (_runtimeLineMaterial != null)
            {
                Destroy(_runtimeLineMaterial);
            }
        }

        private void Update()
        {
            UpdatePreview();
        }

        private void FixedUpdate()
        {
            if (State != DebrisState.Falling)
            {
                return;
            }

            // 落ちる向きへ加速する（スピードの上限あり）
            float speed = Vector2.Dot(_rigidbody.linearVelocity, _fallDirection);
            speed = Mathf.Min(speed + _fallAcceleration * Time.fixedDeltaTime, _maxFallSpeed);
            _rigidbody.linearVelocity = _fallDirection * speed;
            _lastFallSpeed = speed;
        }

        // =====================================================================
        // 固定解除・落下
        // =====================================================================

        /// <summary>
        /// ダメージを受ける。固定中なら、必要なダメージがたまったところで固定が外れる。
        /// 固定が外れた後は、弾を受け止めるだけで何も起きない。
        /// </summary>
        /// <param name="amount">ダメージ量。</param>
        /// <param name="knockback">使わない。</param>
        /// <param name="isCrush">使わない。</param>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (State != DebrisState.Locked || amount <= 0)
            {
                return;
            }

            _currentUnlockHp -= amount;
            if (_currentUnlockHp <= 0)
            {
                Release();
            }
        }

        /// <summary>固定を外す。設定によっては、すぐに落ち始める。</summary>
        private void Release()
        {
            State = DebrisState.Released;
            OnReleased?.Invoke(this);

            // すぐ落ちる設定か、合図を出す GravityController が無いときは、今の重力の向きにすぐ落ちる
            if (_shouldDropImmediatelyOnRelease || GravityController.Instance == null)
            {
                StartFalling(GetCurrentGravityDirection());
            }
        }

        /// <summary>重力が反転したとき。合図を待っていたら、新しい重力の向きへ落ち始める。</summary>
        private void HandleGravityChanged(GravityDirection newDirection)
        {
            if (State == DebrisState.Released)
            {
                StartFalling(newDirection);
            }
        }

        /// <summary>落ち始める。物理で動くようにして、横にずれないよう X を固定する。</summary>
        private void StartFalling(GravityDirection direction)
        {
            State = DebrisState.Falling;
            _fallDirection = ToVector(direction);

            _rigidbody.bodyType = RigidbodyType2D.Dynamic;
            _rigidbody.gravityScale = 0f;
            _rigidbody.constraints = RigidbodyConstraints2D.FreezePositionX | RigidbodyConstraints2D.FreezeRotation;
            _rigidbody.linearVelocity = Vector2.zero;
        }

        // =====================================================================
        // 圧殺・着弾
        // =====================================================================

        private void OnCollisionEnter2D(Collision2D collision)
        {
            HandleHit(collision.collider, GravityObjectBase.IsLanding(collision, -_fallDirection));
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            HandleHit(other, false);
        }

        /// <summary>
        /// 敵への直撃または落下方向の地形との衝突で着弾する。
        /// </summary>
        private void HandleHit(Collider2D other, bool landed)
        {
            if (State != DebrisState.Falling || _hasLanded)
            {
                return;
            }

            IDamageable target = other.GetComponentInParent<IDamageable>();
            if (_scheduled && target is GravityGame.Player.PlayerController player)
            {
                _hasLanded = true;
                if (_playerDamage > 0) player.TakeDamage(_playerDamage);
                Land(target);
            }
            else if (GravityObjectBase.IsEnemy(target))
            {
                _hasLanded = true;
                target.TakeDamage(_crushDamage, _fallDirection * _lastFallSpeed, true);
                Land(target);
            }
            else if (landed && IsInLayerMask(other.gameObject.layer, _groundLayers))
            {
                Land();
            }
        }

        private bool TryCrushEnemy(Collider2D other)
        {
            Vector2 knockback = _fallDirection * _lastFallSpeed;

            EnemyController enemy = other.GetComponentInParent<EnemyController>();
            if (enemy != null)
            {
                if (enemy.IsAlive)
                {
                    enemy.TakeDamage(_crushDamage, knockback, true);
                }
                return true;
            }

            FlyingShooterEnemy flyingEnemy = other.GetComponentInParent<FlyingShooterEnemy>();
            if (flyingEnemy != null)
            {
                if (flyingEnemy.IsAlive)
                {
                    flyingEnemy.TakeDamage(_crushDamage, knockback, true);
                }
                return true;
            }

            return false;
        }

        /// <summary>着弾。周りの雑魚敵も押し潰して、消える。</summary>
        private void Land(IDamageable directHit = null)
        {
            _hasLanded = true;

            ContactFilter2D filter = new ContactFilter2D();
            filter.SetLayerMask(_enemyLayers);
            filter.useTriggers = true;

            int count = Physics2D.OverlapCircle(transform.position, _impactSplashRadius, filter, _splashHits);
            for (int i = 0; i < count; i++)
            {
                // 同じ敵に何度当たっても、倒れた後は TakeDamage が何もしないので大丈夫
                if (directHit == null || _splashHits[i].GetComponentInParent<IDamageable>() != directHit)
                {
                    TryCrushEnemy(_splashHits[i]);
                }
            }

            OnDestroyed?.Invoke(this);
            if (!TryGetComponent(out RespawningFallingWall wall))
            {
                Destroy(gameObject);
                return;
            }

            State = DebrisState.Waiting;
            _rigidbody.linearVelocity = Vector2.zero;
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.simulated = false;
            SetPreviewVisible(false);
            wall.BeginCooldown();
        }

        internal void Rearm(Vector2 position)
        {
            _rigidbody.position = position;
            _currentUnlockHp = _unlockHp;
            _hasLanded = false;
            State = DebrisState.Locked;
            _rigidbody.simulated = true;
            UpdatePreview();
            SetPreviewVisible(_isPreviewEnabled);
        }

        // =====================================================================
        // 予告（落下軌道と着弾地点）
        // =====================================================================

        /// <summary>
        /// 予告のラインの準備。未設定なら子オブジェクトに LineRenderer を自動で作る。
        /// </summary>
        private void SetUpPreviewLines()
        {
            if (!_isPreviewEnabled)
            {
                SetPreviewVisible(false);
                return;
            }

            if (_trajectoryLine == null)
            {
                _trajectoryLine = CreateLine("FallTrajectoryLine");
            }
            if (_impactMarker == null)
            {
                _impactMarker = CreateLine("ImpactMarker");
            }

            _trajectoryLine.useWorldSpace = true;
            _trajectoryLine.positionCount = TrajectoryPointCount;
            _trajectoryLine.startWidth = _lineWidth;
            _trajectoryLine.endWidth = _lineWidth;

            _impactMarker.useWorldSpace = true;
            _impactMarker.loop = true;
            _impactMarker.positionCount = MarkerSegmentCount;
            _impactMarker.startWidth = _lineWidth;
            _impactMarker.endWidth = _lineWidth;

            _band = CreateLine("FallZone");
            _band.positionCount = 2;
            _band.startWidth = _band.endWidth = GetComponent<Collider2D>().bounds.size.x;
            _innerRing = CreateLine("ImpactPulse");
            _innerRing.loop = true;
            _innerRing.positionCount = MarkerSegmentCount;
            _innerRing.startWidth = _innerRing.endWidth = _lineWidth * 0.65f;
            for (int i = 0; i < _arrows.Length; i++)
            {
                LineRenderer arrow = CreateLine("FallArrow");
                arrow.positionCount = 3;
                arrow.numCornerVertices = 3;
                arrow.startWidth = arrow.endWidth = _lineWidth * 1.5f;
                _arrows[i] = arrow;
            }

            // Keep the repeating mask local to the trajectory, even with a shared material.
            _dashTexture = new Texture2D(8, 1, TextureFormat.RGBA32, false);
            _dashTexture.wrapMode = TextureWrapMode.Repeat;
            for (int x = 0; x < 8; x++)
                _dashTexture.SetPixel(x, 0, new Color(1f, 1f, 1f, x < 5 ? 1f : 0f));
            _dashTexture.Apply(false, true);
            var properties = new MaterialPropertyBlock();
            _trajectoryLine.GetPropertyBlock(properties);
            properties.SetTexture("_MainTex", _dashTexture);
            _trajectoryLine.SetPropertyBlock(properties);
            _trajectoryLine.textureMode = LineTextureMode.Tile;
        }

        /// <summary>子オブジェクトを作り、LineRenderer を付けて返す。</summary>
        private LineRenderer CreateLine(string objectName)
        {
            GameObject lineObject = new GameObject(objectName);
            lineObject.transform.SetParent(transform, false);
            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.sortingOrder = _lineSortingOrder;
            line.sharedMaterial = GetOrCreateLineMaterial();
            return line;
        }

        /// <summary>
        /// 落ちる予定の方向へ地形を探し、落下軌道のラインと着弾地点の円を描く。状態で色を変える。
        /// </summary>
        private void UpdatePreview()
        {
            if (!_isPreviewEnabled || _trajectoryLine == null || _impactMarker == null)
            {
                return;
            }

            Vector2 start = transform.position;
            Vector2 direction = GetPlannedFallDirection();
            Vector2 end = FindLandingPoint(start, direction);

            _trajectoryLine.SetPosition(0, start);
            _trajectoryLine.SetPosition(1, end);
            _band.SetPosition(0, start);
            _band.SetPosition(1, end);
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);

            for (int i = 0; i < MarkerSegmentCount; i++)
            {
                float angle = FullCircleRadians * i / MarkerSegmentCount;
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * _impactSplashRadius;
                _impactMarker.SetPosition(i, end + offset);
                _innerRing.SetPosition(i, end + offset * Mathf.Lerp(0.72f, 0.9f, pulse));
            }

            Color color = GetStateColor();
            if (_scheduled || State == DebrisState.Falling)
                color = Color.Lerp(_fallingColor, new Color(1f, 0.55f, 0.05f, 0.95f), 0.65f);
            _trajectoryLine.startColor = _trajectoryLine.endColor = color * new Color(1f, 1f, 1f, 0.55f);
            _band.startColor = _band.endColor = color * new Color(1f, 1f, 1f, 0.09f);
            _innerRing.startColor = _innerRing.endColor = color * new Color(1f, 1f, 1f, 0.35f + pulse * 0.5f);

            float distance = Vector2.Distance(start, end);
            _arrowPhase = Mathf.Repeat(_arrowPhase + Time.deltaTime * 2.5f / Mathf.Max(distance, 1f), 1f);
            for (int i = 0; i < _arrows.Length; i++)
            {
                LineRenderer arrow = _arrows[i];
                float t = Mathf.Repeat(_arrowPhase
                    + (float)i / _arrows.Length, 1f);
                Vector2 tip = Vector2.Lerp(start, end, t);
                Vector2 tail = tip - direction * 0.19f;
                Vector2 wing = Vector2.right * 0.24f;
                arrow.SetPosition(0, tail - wing);
                arrow.SetPosition(1, tip);
                arrow.SetPosition(2, tail + wing);
                Color tint = color;
                tint.a *= Mathf.Clamp01((distance - 1f) * 0.5f) * Mathf.Sin(t * Mathf.PI);
                arrow.startColor = arrow.endColor = tint;
            }
            _impactMarker.startColor = color;
            _impactMarker.endColor = color;
        }

        /// <summary>
        /// 落ちる予定の向きを返す。
        /// 落下中はその向き。重力反転を合図に落ちる設定なら、今の重力の「反対」へ落ちる予定。
        /// </summary>
        private Vector2 GetPlannedFallDirection()
        {
            if (_scheduled || State == DebrisState.Falling)
            {
                return _fallDirection;
            }

            Vector2 currentDirection = ToVector(GetCurrentGravityDirection());
            bool isWaitingForFlip = !_shouldDropImmediatelyOnRelease && GravityController.Instance != null;
            return isWaitingForFlip ? -currentDirection : currentDirection;
        }

        /// <summary>
        /// start から direction へ地形を探し、当たった位置を返す。自分自身のコライダーとトリガーは無視する。
        /// 何も無ければ、最大の距離の位置を返す。
        /// </summary>
        private Vector2 FindLandingPoint(Vector2 start, Vector2 direction)
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(start, direction, _previewMaxDistance, _groundLayers);
            foreach (RaycastHit2D hit in hits)
            {
                if (hit.rigidbody == _rigidbody || hit.collider.isTrigger)
                {
                    continue;
                }
                return hit.point;
            }
            return start + direction * _previewMaxDistance;
        }

        /// <summary>今の状態に合わせた予告の色を返す。</summary>
        private Color GetStateColor()
        {
            switch (State)
            {
                case DebrisState.Released:
                    return _releasedColor;
                case DebrisState.Falling:
                    return _fallingColor;
                default:
                    return _lockedColor;
            }
        }

        /// <summary>予告のラインの表示・非表示を切り替える。</summary>
        private void SetPreviewVisible(bool isVisible)
        {
            if (_trajectoryLine != null)
            {
                _trajectoryLine.enabled = isVisible;
            }
            if (_impactMarker != null)
            {
                _impactMarker.enabled = isVisible;
            }
            if (_band != null)
            {
                _band.enabled = _innerRing.enabled = isVisible;
                foreach (LineRenderer arrow in _arrows) arrow.enabled = isVisible;
            }
        }

        /// <summary>ラインのマテリアルを返す。未設定なら Sprites/Default で作る（作れなければ null）。</summary>
        private Material GetOrCreateLineMaterial()
        {
            if (_lineMaterial != null)
            {
                return _lineMaterial;
            }
            if (_runtimeLineMaterial != null)
            {
                return _runtimeLineMaterial;
            }

            Shader shader = Shader.Find(DefaultLineShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"{name}: シェーダー {DefaultLineShaderName} が見つからないため、ラインのマテリアルを作れません。");
                return null;
            }
            _runtimeLineMaterial = new Material(shader);
            return _runtimeLineMaterial;
        }

        // =====================================================================
        // その他
        // =====================================================================

        /// <summary>GravityController のイベントを購読する（二重に購読しないようにフラグで管理）。</summary>
        private void TrySubscribe()
        {
            if (_isSubscribed || GravityController.Instance == null)
            {
                return;
            }

            GravityController.Instance.OnGravityChanged += HandleGravityChanged;
            _isSubscribed = true;
        }

        /// <summary>今の重力の向きを返す。GravityController が無いとき（単体テスト）は下向き。</summary>
        private GravityDirection GetCurrentGravityDirection()
        {
            if (_shouldDropImmediatelyOnRelease && _dropTowardFloor)
                return GravityDirection.Down;

            if (GravityController.Instance == null)
            {
                return FallbackGravityDirection;
            }
            return GravityController.Instance.CurrentDirection;
        }

        /// <summary>重力の向きを、落ちる向きのベクトルに直す（Down なら (0, -1)、Up なら (0, 1)）。</summary>
        private static Vector2 ToVector(GravityDirection direction)
        {
            return new Vector2(0f, (int)direction);
        }

        /// <summary>レイヤーがレイヤーマスクに含まれているなら true。</summary>
        private static bool IsInLayerMask(int layer, LayerMask mask)
        {
            return (mask.value & (1 << layer)) != 0;
        }

        private void OnDrawGizmosSelected()
        {
            // シーンビューで着弾したときの巻き込み範囲を確認できるようにする
            Gizmos.color = _fallingColor;
            Gizmos.DrawWireSphere(transform.position, _impactSplashRadius);
        }
    }
}
