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
        [Header("Cinemachine（任意）")]
        [Tooltip("プレイヤーをまとめて追いかける TargetGroup。未設定なら使わない。")]
        [SerializeField] private CinemachineTargetGroup targetGroup;

        [Tooltip("ズームを変える CinemachineCamera。未設定なら下の Camera を直接動かす。")]
        [SerializeField] private CinemachineCamera cinemachineCamera;

        [Header("通常カメラ（任意）")]
        [Tooltip("Cinemachine を使わないときに動かすカメラ。未設定なら Camera.main を使う。")]
        [SerializeField] private Camera fallbackCamera;

        [Header("プレイヤー")]
        [Tooltip("映すプレイヤー。空ならシーン内の PlayerController を自動で探す。")]
        [SerializeField] private List<PlayerController> players = new List<PlayerController>();

        [Tooltip("TargetGroup に入れるときのプレイヤーの重み。")]
        [SerializeField] private float playerWeight = 1f;

        [Tooltip("TargetGroup に入れるときのプレイヤーの半径。")]
        [SerializeField] private float playerRadius = 1f;

        [Header("ズーム")]
        [Tooltip("ターゲットの左右に空ける余白（ワールド単位）。")]
        [SerializeField] private float paddingX = 3f;

        [Tooltip("ターゲットの上下に空ける余白（ワールド単位）。")]
        [SerializeField] private float paddingY = 2f;

        [Tooltip("一番ズームインしたときの OrthographicSize。")]
        [SerializeField] private float minOrthoSize = 5f;

        [Tooltip("一番ズームアウトしたときの OrthographicSize。")]
        [SerializeField] private float maxOrthoSize = 12f;

        [Tooltip("ズームが目標に追いつくまでのおおよその秒数。小さいほど素早い。")]
        [SerializeField] private float zoomSmoothTime = 0.4f;

        [Header("通常カメラの追従")]
        [Tooltip("通常カメラの位置が目標に追いつくまでのおおよその秒数。")]
        [SerializeField] private float followSmoothTime = 0.25f;

        /// <summary>
        /// プレイヤー以外に追加で映すターゲット（ボスなど）。
        /// </summary>
        private class ExtraTarget
        {
            public Transform target;
            public float weight;
            public float radius;
        }

        private readonly List<ExtraTarget> extraTargets = new List<ExtraTarget>();

        private float currentOrthoSize;   // 今のズーム
        private float zoomVelocity;       // SmoothDamp 用
        private Vector3 followVelocity;   // SmoothDamp 用

        // エリア固定（ボス部屋など）
        private bool isAreaLocked;
        private Vector2 lockedCenter;
        private float lockedOrthoSize;
        private Transform lockAnchor;           // 固定中に CinemachineCamera が追いかける目印
        private Transform followBeforeLock;     // 固定前に CinemachineCamera が追いかけていたもの

        /// <summary>エリア固定中なら true。</summary>
        public bool IsAreaLocked => isAreaLocked;

        /// <summary>今のズーム（OrthographicSize）。</summary>
        public float CurrentOrthoSize => currentOrthoSize;

        private void Start()
        {
            // プレイヤーが未設定なら、シーン内から探す
            if (players.Count == 0)
            {
                PlayerController[] found = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
                players.AddRange(found);
            }

            if (fallbackCamera == null)
            {
                fallbackCamera = Camera.main;
            }

            if (cinemachineCamera == null && fallbackCamera == null)
            {
                Debug.LogWarning($"{name}: 動かすカメラが見つかりません（CinemachineCamera も Camera.main もありません）。");
            }

            // 今のカメラのズームから始める
            currentOrthoSize = minOrthoSize;
            if (cinemachineCamera != null)
            {
                currentOrthoSize = cinemachineCamera.Lens.OrthographicSize;
            }
            else if (fallbackCamera != null)
            {
                currentOrthoSize = fallbackCamera.orthographicSize;
            }
        }

        private void LateUpdate()
        {
            RemoveDestroyedExtraTargets();
            SyncPlayersToTargetGroup();

            // 目標の中心とズームを決める
            Vector2 targetCenter;
            float targetOrthoSize;
            if (isAreaLocked)
            {
                targetCenter = lockedCenter;
                targetOrthoSize = lockedOrthoSize;
            }
            else if (!TryCalculateFraming(out targetCenter, out targetOrthoSize))
            {
                // 映すものが何も無いときは、今のまま
                return;
            }

            // ズームを滑らかに近づける
            currentOrthoSize = Mathf.SmoothDamp(currentOrthoSize, targetOrthoSize, ref zoomVelocity, zoomSmoothTime);

            if (cinemachineCamera != null)
            {
                // 位置は Cinemachine に任せて、ズームだけ変える
                cinemachineCamera.Lens.OrthographicSize = currentOrthoSize;
            }
            else if (fallbackCamera != null)
            {
                // 通常カメラは位置もズームも自分で動かす（Z はそのまま）
                Vector3 current = fallbackCamera.transform.position;
                Vector3 goal = new Vector3(targetCenter.x, targetCenter.y, current.z);
                fallbackCamera.transform.position = Vector3.SmoothDamp(current, goal, ref followVelocity, followSmoothTime);
                fallbackCamera.orthographicSize = currentOrthoSize;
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
        public void AddTarget(Transform target, float weight = 1f, float radius = 1f)
        {
            if (target == null)
            {
                Debug.LogWarning($"{name}: AddTarget に null が渡されました。");
                return;
            }
            if (FindExtraTargetIndex(target) >= 0)
            {
                return; // もう追加済み
            }

            ExtraTarget extra = new ExtraTarget();
            extra.target = target;
            extra.weight = weight;
            extra.radius = radius;
            extraTargets.Add(extra);

            if (targetGroup != null && targetGroup.FindMember(target) < 0)
            {
                targetGroup.AddMember(target, weight, radius);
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
            if (index >= 0)
            {
                extraTargets.RemoveAt(index);
            }

            if (targetGroup != null && targetGroup.FindMember(target) >= 0)
            {
                targetGroup.RemoveMember(target);
            }
        }

        /// <summary>
        /// カメラを決まった場所・ズームに固定する（ボス部屋など）。
        /// </summary>
        /// <param name="center">画面の中心にしたい位置。</param>
        /// <param name="orthoSize">固定するズーム（OrthographicSize）。</param>
        public void LockToArea(Vector2 center, float orthoSize)
        {
            lockedCenter = center;
            lockedOrthoSize = Mathf.Max(0.1f, orthoSize);

            if (cinemachineCamera != null)
            {
                // CinemachineCamera には、固定位置に置いた目印を追いかけさせる
                if (lockAnchor == null)
                {
                    lockAnchor = new GameObject("CameraLockAnchor").transform;
                }
                lockAnchor.position = new Vector3(center.x, center.y, 0f);

                if (!isAreaLocked)
                {
                    followBeforeLock = cinemachineCamera.Follow;
                }
                cinemachineCamera.Follow = lockAnchor;
            }

            isAreaLocked = true;
        }

        /// <summary>
        /// LockToArea の固定を解除して、プレイヤーを追いかける動きに戻す。
        /// </summary>
        public void UnlockArea()
        {
            if (!isAreaLocked)
            {
                return;
            }

            isAreaLocked = false;

            if (cinemachineCamera != null)
            {
                cinemachineCamera.Follow = followBeforeLock;
            }
            followBeforeLock = null;
        }

        /// <summary>
        /// ワールド座標の点が画面に映っているか調べる。
        /// </summary>
        /// <param name="worldPoint">調べたい位置。</param>
        /// <param name="viewportMargin">画面の端からどれだけ内側を「見えている」とするか（0〜0.5）。</param>
        /// <returns>映っていれば true。カメラが無ければ false。</returns>
        public bool IsWorldPointVisible(Vector3 worldPoint, float viewportMargin = 0f)
        {
            Camera cam = GetOutputCamera();
            if (cam == null)
            {
                return false;
            }

            Vector3 viewport = cam.WorldToViewportPoint(worldPoint);
            if (viewport.z < 0f)
            {
                return false; // カメラの後ろ
            }

            bool insideX = viewport.x >= viewportMargin && viewport.x <= 1f - viewportMargin;
            bool insideY = viewport.y >= viewportMargin && viewport.y <= 1f - viewportMargin;
            return insideX && insideY;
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
            if (targetGroup == null)
            {
                return;
            }

            foreach (PlayerController player in players)
            {
                if (player == null)
                {
                    continue;
                }

                bool isInGroup = targetGroup.FindMember(player.transform) >= 0;
                if (player.IsAlive && !isInGroup)
                {
                    targetGroup.AddMember(player.transform, playerWeight, playerRadius);
                }
                else if (!player.IsAlive && isInGroup)
                {
                    targetGroup.RemoveMember(player.transform);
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
            orthoSize = minOrthoSize;

            bool hasAny = false;
            Vector2 min = Vector2.zero;
            Vector2 max = Vector2.zero;

            // 生きているプレイヤー
            foreach (PlayerController player in players)
            {
                if (player == null || !player.IsAlive)
                {
                    continue;
                }
                AddPointToBounds(player.transform.position, playerRadius, ref hasAny, ref min, ref max);
            }

            // 追加ターゲット
            foreach (ExtraTarget extra in extraTargets)
            {
                AddPointToBounds(extra.target.position, extra.radius, ref hasAny, ref min, ref max);
            }

            if (!hasAny)
            {
                return false;
            }

            center = (min + max) * 0.5f;

            // 縦に必要な大きさと、横に必要な大きさ（画面の縦横比で縦に直す）の大きい方
            float halfHeight = (max.y - min.y) * 0.5f + paddingY;
            float halfWidth = (max.x - min.x) * 0.5f + paddingX;
            float sizeForWidth = halfWidth / GetAspect();
            float needed = Mathf.Max(halfHeight, sizeForWidth);

            orthoSize = Mathf.Clamp(needed, minOrthoSize, maxOrthoSize);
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
            Camera cam = GetOutputCamera();
            if (cam != null && cam.aspect > 0f)
            {
                return cam.aspect;
            }
            return 16f / 9f;
        }

        /// <summary>実際に画面を描いているカメラ（未設定なら Camera.main）。</summary>
        private Camera GetOutputCamera()
        {
            if (fallbackCamera != null)
            {
                return fallbackCamera;
            }
            return Camera.main;
        }

        /// <summary>追加ターゲットのリストから、消えてしまったものを取り除く。</summary>
        private void RemoveDestroyedExtraTargets()
        {
            for (int i = extraTargets.Count - 1; i >= 0; i--)
            {
                if (extraTargets[i].target == null)
                {
                    extraTargets.RemoveAt(i);
                }
            }
        }

        /// <summary>追加ターゲットのリストの中で、target が何番目か。無ければ -1。</summary>
        private int FindExtraTargetIndex(Transform target)
        {
            for (int i = 0; i < extraTargets.Count; i++)
            {
                if (extraTargets[i].target == target)
                {
                    return i;
                }
            }
            return -1;
        }

        private void OnDestroy()
        {
            if (lockAnchor != null)
            {
                Destroy(lockAnchor.gameObject);
            }
        }
    }
}
