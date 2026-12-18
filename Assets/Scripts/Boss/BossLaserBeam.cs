using System;
using System.Collections.Generic;
using GravityGame.Core;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// ボスのレーザーの段階。
    /// </summary>
    public enum BossLaserPhase
    {
        /// <summary>予兆：細い線が点滅する（まだ当たらない）。</summary>
        Warning,
        /// <summary>照射：太いビームが出て、当たるとダメージ。</summary>
        Firing,
    }

    /// <summary>
    /// 予兆つきのレーザービーム。プレハブにして BossController の「Laser Prefab」に登録する。
    /// 「予兆（細い線が点滅）」→「照射（太いビーム）」→ 自動で消える、の順に進む。
    /// ビームは遮蔽物（地形など）に当たった所で止まり、その後ろにいるプレイヤーには当たらない。
    /// LineRenderer が未設定なら、子オブジェクトに自動で作る。
    /// </summary>
    public class BossLaserBeam : MonoBehaviour
    {
        // 飛ぶ向きの長さ（の2乗）がこれより小さいときは、向きが無いとみなす
        private const float MinDirectionSqrMagnitude = 0.0001f;

        // 線の端（開始点と終点）の2点
        private const int LinePointCount = 2;
        private const int LineStartIndex = 0;
        private const int LineEndIndex = 1;

        // 点滅の計算：sin の値（-1〜1）を 0〜1 に直すための値
        private const float BlinkHalf = 0.5f;

        // ビームの真ん中を求めるための割合（長さの半分）
        private const float HalfRatio = 0.5f;

        // 遮蔽物チェックの線を、プレイヤーの少し手前で止める距離（プレイヤー自身の当たり判定に当たらないようにする）
        private const float CoverCheckPadding = 0.05f;

        // LineRenderer を自動で作るときのマテリアル用シェーダー名
        private const string FallbackShaderName = "Sprites/Default";

        [Header("時間")]
        [Tooltip("予兆（細い線の点滅）の秒数。")]
        [SerializeField] private float _warningDuration = 0.9f;

        [Tooltip("照射（太いビーム）の秒数。")]
        [SerializeField] private float _fireDuration = 0.8f;

        [Header("ビーム")]
        [Tooltip("ビームの最大の長さ。遮蔽物が無ければここまで伸びる。")]
        [SerializeField] private float _maxLength = 30f;

        [Tooltip("ビームを止める遮蔽物・地形のレイヤー。")]
        [SerializeField] private LayerMask _coverLayers;

        [Tooltip("照射中にプレイヤーへ与えるダメージ。")]
        [SerializeField] private int _damage = 1;

        [Tooltip("プレイヤーに当たったときに押し返す速さ。")]
        [SerializeField] private float _knockbackForce = 6f;

        [Header("見た目")]
        [Tooltip("ビームを描く LineRenderer。未設定なら子オブジェクトに自動で作る。")]
        [SerializeField] private LineRenderer _lineRenderer;

        [Tooltip("LineRenderer を自動で作るときのマテリアル。未設定なら Sprites/Default で作る。")]
        [SerializeField] private Material _lineMaterial;

        [Tooltip("予兆の線の太さ。")]
        [SerializeField] private float _warningWidth = 0.08f;

        [Tooltip("照射中のビームの太さ（当たり判定の太さも同じ）。")]
        [SerializeField] private float _fireWidth = 0.6f;

        [Tooltip("予兆の線の色。")]
        [SerializeField] private Color _warningColor = new Color(1f, 0.3f, 0.3f, 0.8f);

        [Tooltip("照射中のビームの色。")]
        [SerializeField] private Color _fireColor = new Color(1f, 0.9f, 0.4f, 1f);

        [Tooltip("予兆の線が 1 秒間に点滅する速さ。")]
        [SerializeField] private float _blinkSpeed = 20f;

        [Tooltip("自動で作る LineRenderer の描画順（大きいほど手前）。")]
        [SerializeField] private int _sortingOrder = 50;

        // ---- イベント ----

        /// <summary>レーザーが終わって消える直前に呼ばれる。</summary>
        public event Action OnFinished;

        // ---- 公開プロパティ ----

        /// <summary>今の段階（予兆 / 照射）。</summary>
        public BossLaserPhase CurrentPhase { get; private set; } = BossLaserPhase.Warning;

        /// <summary>今のビームの長さ（遮蔽物で止まった所まで）。</summary>
        public float CurrentLength { get; private set; }

        // ---- 内部で使う変数 ----
        private Vector2 _origin;
        private Vector2 _direction = Vector2.right;
        private GameObject _owner;
        private float _phaseTimer;
        private bool _isInitialized;
        private Material _createdMaterial; // 自動で作ったマテリアル（消えるときに一緒に破棄する）
        private readonly HashSet<PlayerController> _hitPlayers = new HashSet<PlayerController>(); // 1 回のビームで同じプレイヤーに何度も当てない

        private void Awake()
        {
            if (_lineRenderer == null)
            {
                CreateLineRenderer();
            }

            _lineRenderer.positionCount = LinePointCount;
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.enabled = false; // Initialize されるまで見せない
        }

        private void OnDestroy()
        {
            if (_createdMaterial != null)
            {
                Destroy(_createdMaterial);
            }
        }

        /// <summary>
        /// レーザーを撃つ。生成した直後に、撃った側から呼ぶ。
        /// </summary>
        /// <param name="origin">ビームの出る位置。</param>
        /// <param name="direction">ビームの向き。</param>
        /// <param name="owner">撃ったボス（自分には当たらない）。</param>
        public void Initialize(Vector2 origin, Vector2 direction, GameObject owner)
        {
            _origin = origin;
            _owner = owner;
            if (direction.sqrMagnitude > MinDirectionSqrMagnitude)
            {
                _direction = direction.normalized;
            }

            _phaseTimer = 0f;
            _hitPlayers.Clear();
            CurrentPhase = BossLaserPhase.Warning;
            _isInitialized = true;
            _lineRenderer.enabled = true;

            UpdateBeamLength();
            DrawBeam();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            UpdateBeamLength();
            DrawBeam();

            if (CurrentPhase == BossLaserPhase.Firing)
            {
                DamagePlayersInBeam();
            }

            UpdatePhaseTimer();
        }

        /// <summary>時間を数えて、予兆 → 照射 → 終了 と進める。</summary>
        private void UpdatePhaseTimer()
        {
            _phaseTimer += Time.deltaTime;

            if (CurrentPhase == BossLaserPhase.Warning && _phaseTimer >= _warningDuration)
            {
                CurrentPhase = BossLaserPhase.Firing;
                _phaseTimer = 0f;
                return;
            }

            if (CurrentPhase == BossLaserPhase.Firing && _phaseTimer >= _fireDuration)
            {
                Finish();
            }
        }

        /// <summary>終わりの処理。イベントを発火して消える。</summary>
        private void Finish()
        {
            _isInitialized = false;
            OnFinished?.Invoke();
            Destroy(gameObject);
        }

        /// <summary>遮蔽物までの距離を測って、ビームの長さを決める（撃ったボス自身とトリガーは無視する）。</summary>
        private void UpdateBeamLength()
        {
            RaycastHit2D[] hits = Physics2D.RaycastAll(_origin, _direction, _maxLength, _coverLayers);
            foreach (RaycastHit2D hit in hits)
            {
                if (ShouldIgnoreCoverHit(hit.collider))
                {
                    continue;
                }
                CurrentLength = hit.distance;
                return;
            }
            CurrentLength = _maxLength;
        }

        /// <summary>今の段階に合わせて、線の位置・太さ・色を変える。</summary>
        private void DrawBeam()
        {
            Vector2 end = _origin + _direction * CurrentLength;
            _lineRenderer.SetPosition(LineStartIndex, _origin);
            _lineRenderer.SetPosition(LineEndIndex, end);

            float width;
            Color color;
            if (CurrentPhase == BossLaserPhase.Warning)
            {
                width = _warningWidth;
                color = _warningColor;
                // sin で透明度を上げ下げして点滅させる
                float blink = Mathf.Sin(_phaseTimer * _blinkSpeed) * BlinkHalf + BlinkHalf;
                float charge = Mathf.Clamp01(_phaseTimer / Mathf.Max(0.001f, _warningDuration));
                color = Color.Lerp(color, new Color(1f, 0.48f, 0.35f), charge * charge);
                color.a *= Mathf.Lerp(0.55f + blink * 0.2f, 1f, charge);
                width *= Mathf.Lerp(0.75f, 1f, charge);
            }
            else
            {
                width = _fireWidth;
                color = _fireColor;
            }

            _lineRenderer.startWidth = width;
            _lineRenderer.endWidth = width;
            _lineRenderer.startColor = color;
            _lineRenderer.endColor = color;
        }

        /// <summary>
        /// ビームの細長い四角の中にいるプレイヤーにダメージを与える。
        /// 遮蔽物の後ろにいるプレイヤーには当てない。
        /// </summary>
        private void DamagePlayersInBeam()
        {
            if (CurrentLength <= 0f)
            {
                return;
            }

            // ビームの真ん中・大きさ・角度で四角を作って、重なっているものを全部調べる
            Vector2 center = _origin + _direction * (CurrentLength * HalfRatio);
            Vector2 size = new Vector2(CurrentLength, _fireWidth);
            float angle = Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg;
            Collider2D[] hits = Physics2D.OverlapBoxAll(center, size, angle);

            foreach (Collider2D other in hits)
            {
                // 撃ったボス自身は無視する
                if (_owner != null && other.transform.IsChildOf(_owner.transform))
                {
                    continue;
                }

                PlayerController player = other.GetComponentInParent<PlayerController>();
                if (player == null || !player.IsAlive || _hitPlayers.Contains(player))
                {
                    continue;
                }

                if (IsBehindCover(player.transform.position))
                {
                    continue;
                }

                _hitPlayers.Add(player);
                IDamageable target = player;
                target.TakeDamage(_damage, _direction * _knockbackForce);
            }
        }

        /// <summary>ビームの出る位置からその地点までの間に遮蔽物があるなら true。</summary>
        private bool IsBehindCover(Vector2 position)
        {
            Vector2 toTarget = position - _origin;
            float distance = toTarget.magnitude - CoverCheckPadding;
            if (distance <= 0f)
            {
                return false;
            }

            RaycastHit2D[] hits = Physics2D.RaycastAll(_origin, toTarget.normalized, distance, _coverLayers);
            foreach (RaycastHit2D hit in hits)
            {
                if (ShouldIgnoreCoverHit(hit.collider))
                {
                    continue;
                }
                return true;
            }
            return false;
        }

        /// <summary>遮蔽物の判定から外すコライダー（撃ったボス自身・トリガー・プレイヤー）なら true。</summary>
        private bool ShouldIgnoreCoverHit(Collider2D hitCollider)
        {
            if (hitCollider == null || hitCollider.isTrigger)
            {
                return true;
            }
            if (_owner != null && hitCollider.transform.IsChildOf(_owner.transform))
            {
                return true;
            }
            return hitCollider.GetComponentInParent<PlayerController>() != null;
        }

        /// <summary>LineRenderer が未設定のとき、子オブジェクトに作る。</summary>
        private void CreateLineRenderer()
        {
            GameObject lineObject = new GameObject("LaserLine");
            lineObject.transform.SetParent(transform, false);
            _lineRenderer = lineObject.AddComponent<LineRenderer>();

            if (_lineMaterial != null)
            {
                _lineRenderer.sharedMaterial = _lineMaterial;
            }
            else
            {
                Shader shader = Shader.Find(FallbackShaderName);
                if (shader != null)
                {
                    _createdMaterial = new Material(shader);
                    _lineRenderer.sharedMaterial = _createdMaterial;
                }
            }

            _lineRenderer.sortingOrder = _sortingOrder;
        }
    }
}
