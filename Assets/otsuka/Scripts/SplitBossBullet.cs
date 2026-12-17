using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// しばらくまっすぐ飛んだあと、扇形に何発かの弾に分かれるボスの弾（分裂弾）。
    /// 分かれたあとの弾は「分裂後の弾」に入れたプレハブで、自分（分裂弾）は消える。
    /// 「分裂後の弾」に分裂弾そのものを入れると、分かれた弾がさらに分かれて増え続けるので入れないこと。
    /// </summary>
    public class SplitBossBullet : MultiShotBossBulletBase
    {
        [Header("分裂")]
        [Tooltip("撃たれてから何秒後に分かれるか。")]
        [SerializeField] private float _splitTime = 0.8f;

        [Tooltip("分かれたあとの弾の数。")]
        [SerializeField] private int _splitCount = 5;

        [Tooltip("分かれるときの扇形の広がり（度）。両端の弾どうしの角度。")]
        [SerializeField] private float _splitSpreadAngle = 90f;

        [Tooltip("分かれたあとの弾のプレハブ（例：BossBullet_Straight）。分裂弾そのものは入れない。")]
        [SerializeField] private BossBulletBase _childBulletPrefab;

        // もう分かれたか（同じ弾が2回分かれないようにする）
        private bool _hasSplit;

        /// <summary>
        /// 分かれる時間になるまではまっすぐ飛び、時間が来たら分かれて消える。
        /// </summary>
        /// <param name="deltaTime">前のフレームからの経過時間（秒）。</param>
        protected override void UpdateMovement(float deltaTime)
        {
            if (!_hasSplit && ElapsedTime >= _splitTime)
            {
                Split();
                return;
            }

            base.UpdateMovement(deltaTime);
        }

        /// <summary>扇形に弾を生み出して、自分は消える。</summary>
        private void Split()
        {
            _hasSplit = true;

            if (_childBulletPrefab == null)
            {
                Debug.LogWarning($"{name}: 分裂後の弾（Child Bullet Prefab）が入っていないので、分裂せずにまっすぐ飛びます。", this);
                return;
            }

            // 今の向きの角度（度）
            float centerAngle = Mathf.Atan2(MoveDirection.y, MoveDirection.x) * Mathf.Rad2Deg;

            for (int i = 0; i < _splitCount; i++)
            {
                // 1発だけなら真ん中へ。2発以上なら、扇形の左端から右端まで同じ間隔で並べる
                float offset = 0f;
                if (_splitCount > 1)
                {
                    float ratio = (float)i / (_splitCount - 1); // 0（左端）〜 1（右端）
                    offset = Mathf.Lerp(-_splitSpreadAngle / 2f, _splitSpreadAngle / 2f, ratio);
                }

                float angleRadians = (centerAngle + offset) * Mathf.Deg2Rad;
                Vector2 direction = new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians));

                BossBulletBase child = Instantiate(_childBulletPrefab, transform.position, Quaternion.identity);

                // 分かれたあとの弾が「何発も出す弾」なら、そこからさらに増えないように印を付ける
                if (child is MultiShotBossBulletBase multiShotChild)
                {
                    multiShotChild.MarkAsCopy();
                }

                child.Initialize(direction, Owner, TargetPlayer);
            }

            Destroy(gameObject);
        }
    }
}
