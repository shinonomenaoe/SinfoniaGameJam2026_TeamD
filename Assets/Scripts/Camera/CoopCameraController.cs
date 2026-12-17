using System.Collections.Generic;
using GravityGame.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace GravityGame.CameraControl
{
    /// <summary>
    /// 2P 協力プレイ用のカメラ。生きているプレイヤー全員（＋追加したターゲット）が画面に入るように、
    /// カメラの位置とズーム（OrthographicSize）を滑らかに調整する。
    /// CinemachineCamera があればそのレンズを、無ければ普通の Camera を直接動かす。
    /// </summary>
    public class CoopCameraController : MonoBehaviour
    {
        // AddTarget で重み・半径を省略したときの値
        private const float DefaultTargetWeight = 1f;
        private const float DefaultTargetRadius = 1f;

        // LockToArea で指定できる一番小さいズーム（0 以下だと画面が壊れるのを防ぐ）
        private const float MinLockedOrthoSize = 0.1f;

        // カメラが無くて画面の縦横比が分からないときに使う比率（よくある 16:9 の画面）
        private const float DefaultAspect = 16f / 9f;

        // ビューポート座標で画面の右端・上端を表す値（左端・下端は 0、右端・上端は 1）
        private const float ViewportMax = 1f;

        // FindExtraTargetIndex で見つからなかったときに返す値
        private const int NotFoundIndex = -1;

        [Header("Cinemachine（任意）")]
        [Tooltip("プレイヤーをまとめて追いかける TargetGroup。未設定なら使わない。")]
        [SerializeField] private CinemachineTargetGroup _targetGroup;

        [Tooltip("ズームを変える CinemachineCamera。未設定なら下の Camera を直接動かす。")]
        [SerializeField] private CinemachineCamera _cinemachineCamera;

        [Header("通常カメラ（任意）")]
        [Tooltip("Cinemachine を使わないときに動かすカメラ。未設定なら Camera.main を使う。")]
        [SerializeField] private Camera _fallbackCamera;

        [Header("プレイヤー")]
        [Tooltip("映すプレイヤー。空ならシーン内の PlayerController を自動で探す。")]
        [SerializeField] private List<PlayerController> _players = new List<PlayerController>();

        [Tooltip("TargetGroup に入れるときのプレイヤーの重み。")]
        [SerializeField] private float _playerWeight = 1f;

        [Tooltip("TargetGroup に入れるときのプレイヤーの半径。")]
        [SerializeField] private float _playerRadius = 1f;

        [Header("ズーム")]
        [Tooltip("ターゲットの左右に空ける余白（ワールド単位）。")]
        [SerializeField] private float _paddingX = 3f;

        [Tooltip("ターゲットの上下に空ける余白（ワールド単位）。")]
        [SerializeField] private float _paddingY = 2f;

        [Tooltip("一番ズームインしたときの OrthographicSize。")]
        [SerializeField] private float _minOrthoSize = 5f;

        [Tooltip("一番ズームアウトしたときの OrthographicSize。")]
        [SerializeField] private float _maxOrthoSize = 12f;

        [Tooltip("ズームが目標に追いつくまでのおおよその秒数。小さいほど素早い。")]
        [SerializeField] private float _zoomSmoothTime = 0.4f;

        [Header("通常カメラの追従")]
        [Tooltip("通常カメラの位置が目標に追いつくまでのおおよその秒数。")]
        [SerializeField] private float _followSmoothTime = 0.25f;

        /// <summary>
        /// プレイヤー以外に追加で映すターゲット（ボスなど）。
        /// </summary>
        private class ExtraTarget
        {
            public ExtraTarget(Transform target, float weight, float radius)
            {
                Target = target;
                Weight = weight;
                Radius = radius;
            }

            /// <summary>映したいもの。</summary>
            public Transform Target { get; }

            /// <summary>TargetGroup での重み。</summary>
            public float Weight { get; }

            /// <summary>ターゲットの半径（この分だけ余白が増える）。</summary>
            public float Radius { get; }
        }

        private readonly List<ExtraTarget> _extraTargets = new List<ExtraTarget>();

        private float _currentOrthoSize; // 今のズーム
        private float _zoomVelocity;     // SmoothDamp 用
        private Vector3 _followVelocity; // SmoothDamp 用

        // エリア固定（ボス部屋など）
        private bool _isAreaLocked;
        private Vector2 _lockedCenter;
        private float _lockedOrthoSize;
        private Transform _lockAnchor;       // 固定中に CinemachineCamera が追いかける目印
        private Transform _followBeforeLock; // 固定前に CinemachineCamera が追いかけていたもの

        /// <summary>エリア固定中なら true。</summary>
        public bool IsAreaLocked => _isAreaLocked;

        /// <summary>今のズーム（OrthographicSize）。</summary>
        public float CurrentOrthoSize => _currentOrthoSize;

        private void Start()
        {
            // プレイヤーが未設定なら、シーン内から探す
            if (_players.Count == 0)
            {
                PlayerController[] found = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
                _players.AddRange(found);
            }

            if (_fallbackCamera == null)
            {
                _fallbackCamera = Camera.main;
            }

            if (_cinemachineCamera == null && _fallbackCamera == null)
            {
                Debug.LogWarning($"{name}: 動かすカメラが見つかりません（CinemachineCamera も Camera.main もありません）。");
            }

            // 今のカメラのズームから始める
            _currentOrthoSize = _minOrthoSize;
            if (_cinemachineCamera != null)
            {
                _currentOrthoSize = _cinemachineCamera.Lens.OrthographicSize;
            }
            else if (_fallbackCamera != null)
            {
                _currentOrthoSize = _fallbackCamera.orthographicSize;
            }
        }

        [SerializeField, Min(0.1f)] private float _verticalCutDistance = 6f;
        [SerializeField, Min(0f)] private float _cutInvincibilitySeconds = 1f;
        private float? _previousCameraY;
        private float? _previousTargetY;

        private void CheckVerticalCut(float height, ref float? previous)
        {
            bool jumped = previous.HasValue && Mathf.Abs(height - previous.Value) >= _verticalCutDistance;
            previous = height;
            if (!jumped)
                return;

            foreach (PlayerController player in _players)
            {
                if (player != null && player.isActiveAndEnabled)
                    player.GrantInvincibility(_cutInvincibilitySeconds);
            }
        }

        private void FixedUpdate()
        {
            Camera output = GetOutputCamera();
            if (output != null)
                CheckVerticalCut(output.transform.position.y, ref _previousCameraY);
        }

        private void LateUpdate()
        {
            RemoveDestroyedExtraTargets();
            SyncPlayersToTargetGroup();

            // 目標の中心とズームを決める
            Vector2 targetCenter;
            float targetOrthoSize;
            if (_isAreaLocked)
            {
                targetCenter = _lockedCenter;
                targetOrthoSize = _lockedOrthoSize;
            }
            else if (!TryCalculateFraming(out targetCenter, out targetOrthoSize))
            {
                // 映すものが何も無いときは、今のまま
                return;
            }

            // ズームを滑らかに近づける
            CheckVerticalCut(targetCenter.y, ref _previousTargetY);
            _currentOrthoSize = Mathf.SmoothDamp(_currentOrthoSize, targetOrthoSize, ref _zoomVelocity, _zoomSmoothTime);

            if (_cinemachineCamera != null)
            {
                // 位置は Cinemachine に任せて、ズームだけ変える
                _cinemachineCamera.Lens.OrthographicSize = _currentOrthoSize;
            }
            else if (_fallbackCamera != null)
            {
                // 通常カメラは位置もズームも自分で動かす（Z はそのまま）
                Vector3 current = _fallbackCamera.transform.position;
                Vector3 goal = new Vector3(targetCenter.x, targetCenter.y, current.z);
                _fallbackCamera.transform.position = Vector3.SmoothDamp(current, goal, ref _followVelocity, _followSmoothTime);
                _fallbackCamera.orthographicSize = _currentOrthoSize;
            }
        }

        // =====================================================================
        // 公開メソッド
        // =====================================================================

        /// <summary>
        /// プレイヤー以外のターゲット（ボスなど）を追加で映す。
        /// </summary>
        /// <param name="target">映したいもの。</param>
        /// <param name="weight">TargetGroup での重み。</param>
        /// <param name="radius">ターゲットの半径（この分だけ余白が増える）。</param>
        public void AddTarget(Transform target, float weight = DefaultTargetWeight, float radius = DefaultTargetRadius)
        {
            if (target == null)
            {
                Debug.LogWarning($"{name}: AddTarget に null が渡されました。");
                return;
            }
            if (FindExtraTargetIndex(target) != NotFoundIndex)
            {
                return; // もう追加済み
            }

            ExtraTarget extra = new ExtraTarget(target, weight, radius);
            _extraTargets.Add(extra);

            if (_targetGroup != null && _targetGroup.FindMember(target) < 0)
            {
                _targetGroup.AddMember(target, weight, radius);
            }
        }

        /// <summary>
        /// AddTarget で追加したターゲットを外す。
        /// </summary>
        public void RemoveTarget(Transform target)
        {
            if (target == null)
            {
                return;
            }

            int index = FindExtraTargetIndex(target);
            if (index != NotFoundIndex)
            {
                _extraTargets.RemoveAt(index);
            }

            if (_targetGroup != null && _targetGroup.FindMember(target) >= 0)
            {
                _targetGroup.RemoveMember(target);
            }
        }

        /// <summary>
        /// カメラを決まった場所・ズームに固定する（ボス部屋など）。
        /// </summary>
        /// <param name="center">画面の中心にしたい位置。</param>
        /// <param name="orthoSize">固定するズーム（OrthographicSize）。</param>
        public void LockToArea(Vector2 center, float orthoSize)
        {
            _lockedCenter = center;
            _lockedOrthoSize = Mathf.Max(MinLockedOrthoSize, orthoSize);

            if (_cinemachineCamera != null)
            {
                // CinemachineCamera には、固定位置に置いた目印を追いかけさせる
                if (_lockAnchor == null)
                {
                    _lockAnchor = new GameObject("CameraLockAnchor").transform;
                }
                _lockAnchor.position = new Vector3(center.x, center.y, 0f);

                if (!_isAreaLocked)
                {
                    _followBeforeLock = _cinemachineCamera.Follow;
                }
                _cinemachineCamera.Follow = _lockAnchor;
            }

            _isAreaLocked = true;
        }

        /// <summary>
        /// LockToArea の固定を解除して、プレイヤーを追いかける動きに戻す。
        /// </summary>
        public void UnlockArea()
        {
            if (!_isAreaLocked)
            {
                return;
            }

            _isAreaLocked = false;

            if (_cinemachineCamera != null)
            {
                _cinemachineCamera.Follow = _followBeforeLock;
            }
            _followBeforeLock = null;
        }

        /// <summary>
        /// ワールド座標の点が画面に映っているか調べる。
        /// </summary>
        /// <param name="worldPoint">調べたい位置。</param>
        /// <param name="viewportMargin">画面の端からどれだけ内側を「見えている」とするか（0〜0.5）。</param>
        /// <returns>映っていれば true。カメラが無ければ false。</returns>
        public bool IsWorldPointVisible(Vector3 worldPoint, float viewportMargin = 0f)
        {
            Camera outputCamera = GetOutputCamera();
            if (outputCamera == null)
            {
                return false;
            }

            Vector3 viewport = outputCamera.WorldToViewportPoint(worldPoint);
            if (viewport.z < 0f)
            {
                return false; // z が負ならカメラの後ろ
            }

            bool isInsideX = viewport.x >= viewportMargin && viewport.x <= ViewportMax - viewportMargin;
            bool isInsideY = viewport.y >= viewportMargin && viewport.y <= ViewportMax - viewportMargin;
            return isInsideX && isInsideY;
        }

        // =====================================================================
        // 内部処理
        // =====================================================================

        /// <summary>
        /// 生きているプレイヤーだけが TargetGroup に入っているようにする。
        /// 倒れたプレイヤーは外して、生き残っている方にカメラを向ける。
        /// </summary>
        private void SyncPlayersToTargetGroup()
        {
            if (_targetGroup == null)
            {
                return;
            }

            foreach (PlayerController player in _players)
            {
                if (player == null)
                {
                    continue;
                }

                bool isInGroup = _targetGroup.FindMember(player.transform) >= 0;
                if (player.IsAlive && !isInGroup)
                {
                    _targetGroup.AddMember(player.transform, _playerWeight, _playerRadius);
                }
                else if (!player.IsAlive && isInGroup)
                {
                    _targetGroup.RemoveMember(player.transform);
                }
            }
        }

        /// <summary>
        /// 映すもの全員が入る四角形を求めて、画面の中心と必要なズームを計算する。
        /// </summary>
        /// <returns>映すものが1つも無ければ false。</returns>
        private bool TryCalculateFraming(out Vector2 center, out float orthoSize)
        {
            center = Vector2.zero;
            orthoSize = _minOrthoSize;

            bool hasAny = false;
            Vector2 min = Vector2.zero;
            Vector2 max = Vector2.zero;

            // 生きているプレイヤー
            foreach (PlayerController player in _players)
            {
                if (player == null || !player.IsAlive)
                {
                    continue;
                }
                AddPointToBounds(player.transform.position, _playerRadius, ref hasAny, ref min, ref max);
            }

            // 追加ターゲット
            foreach (ExtraTarget extra in _extraTargets)
            {
                AddPointToBounds(extra.Target.position, extra.Radius, ref hasAny, ref min, ref max);
            }

            if (!hasAny)
            {
                return false;
            }

            center = (min + max) * 0.5f; // 四角形の中心（最小と最大の平均）

            // 縦に必要な大きさと、横に必要な大きさ（画面の縦横比で縦に直す）の大きい方
            float halfHeight = (max.y - min.y) * 0.5f + _paddingY; // OrthographicSize は画面の高さの半分なので、高さを半分にする
            float halfWidth = (max.x - min.x) * 0.5f + _paddingX;  // 横も同じく半分にする
            float sizeForWidth = halfWidth / GetAspect();
            float needed = Mathf.Max(halfHeight, sizeForWidth);

            orthoSize = Mathf.Clamp(needed, _minOrthoSize, _maxOrthoSize);
            return true;
        }

        /// <summary>
        /// 点（と半径）を四角形の範囲に含める。
        /// </summary>
        private static void AddPointToBounds(Vector2 point, float radius, ref bool hasAny, ref Vector2 min, ref Vector2 max)
        {
            Vector2 pointMin = point - new Vector2(radius, radius);
            Vector2 pointMax = point + new Vector2(radius, radius);

            if (!hasAny)
            {
                min = pointMin;
                max = pointMax;
                hasAny = true;
                return;
            }

            min = Vector2.Min(min, pointMin);
            max = Vector2.Max(max, pointMax);
        }

        /// <summary>画面の横幅 ÷ 縦幅。カメラが無ければ 16:9 とする。</summary>
        private float GetAspect()
        {
            Camera outputCamera = GetOutputCamera();
            if (outputCamera != null && outputCamera.aspect > 0f)
            {
                return outputCamera.aspect;
            }
            return DefaultAspect;
        }

        /// <summary>実際に画面を描いているカメラ（未設定なら Camera.main）。</summary>
        private Camera GetOutputCamera()
        {
            if (_fallbackCamera != null)
            {
                return _fallbackCamera;
            }
            return Camera.main;
        }

        /// <summary>追加ターゲットのリストから、消えてしまったものを取り除く。</summary>
        private void RemoveDestroyedExtraTargets()
        {
            for (int i = _extraTargets.Count - 1; i >= 0; i--)
            {
                if (_extraTargets[i].Target == null)
                {
                    _extraTargets.RemoveAt(i);
                }
            }
        }

        /// <summary>追加ターゲットのリストの中で、target が何番目か。無ければ -1。</summary>
        private int FindExtraTargetIndex(Transform target)
        {
            for (int i = 0; i < _extraTargets.Count; i++)
            {
                if (_extraTargets[i].Target == target)
                {
                    return i;
                }
            }
            return NotFoundIndex;
        }

        private void OnDestroy()
        {
            if (_lockAnchor != null)
            {
                Destroy(_lockAnchor.gameObject);
            }
        }
    }
}
