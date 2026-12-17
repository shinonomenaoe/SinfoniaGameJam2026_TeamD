using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// ボスの弾の土台に、2つの機能を足したもの。追尾弾・分裂弾・加速弾・跳ね返り弾は、これを継承している。
    ///   1. 1回撃たれたら、同じ弾を何発も扇形に出す。
    ///   2. プレイヤーの弾を決まった回数当てられると消える（撃ち落とせる）。
    ///
    /// 【何発も出すしくみ】
    /// ボスが撃った1発目（元の弾）は、撃たれた瞬間に自分のコピーを「同時に出す数」だけ扇形に出して、自分は消える。
    /// コピーは「もう分けない」印を付けてから発射するので、コピーがさらに増えることはない。
    /// 「同時に出す数」が 1 のときは、何もせずにふつうの弾として飛ぶ。
    ///
    /// 【撃ち落とせるしくみ】
    /// IDamageable（ダメージを受けられるもの）を実装している。
    /// プレイヤーの弾は IDamageable を持つ相手に当たると TakeDamage を呼んで消えるので、
    /// そのたびに「あと何発で消えるか」を1つ減らし、0 になったら消える。
    ///
    /// 【子クラスで OnFired を override するとき】
    /// 最初に base.OnFired() を呼ぶこと（呼ばないと何発も出なくなる）。
    /// </summary>
    public abstract class MultiShotBossBulletBase : BossBulletBase, IDamageable
    {
        [Header("同時に出す数")]
        [Tooltip("1回撃ったときに同時に出す弾の数。1 ならふつうの1発。")]
        [Min(1)]
        [SerializeField] private int _shotCount = 5;

        [Tooltip("扇形の広がり（度）。両端の弾どうしの角度。0 なら全部同じ向き（重なる）。")]
        [SerializeField] private float _spreadAngle = 40f;

        [Header("撃ち落とし")]
        [Tooltip("プレイヤーの弾を何発当てると消えるか。0 なら撃ち落とせない（プレイヤーの弾はすり抜ける）。")]
        [Min(0)]
        [SerializeField] private int _hitsToDestroy = 3;

        // コピーとして出された弾か（コピーはもう増やさない）
        private bool _isCopy;

        // あと何発当てられると消えるか
        private int _remainingHits;

        /// <summary>
        /// まだ撃ち落とされていないなら true。
        /// 撃ち落とせない設定（0）のときは false にして、プレイヤーの弾をすり抜けさせる。
        /// </summary>
        public bool IsAlive => _remainingHits > 0;

        /// <summary>
        /// プレイヤーの弾が当たったときに呼ばれる。ダメージ量に関係なく、1発で1つ減らす。
        /// </summary>
        /// <param name="amount">ダメージ量（この弾では使わない）。</param>
        /// <param name="knockback">吹き飛ばす速度（この弾では使わない）。</param>
        /// <param name="isCrush">押し潰された攻撃か（この弾では使わない）。</param>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive)
            {
                return;
            }

            _remainingHits--;
            if (_remainingHits <= 0)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// 「コピー」の印を付ける。印の付いた弾は、撃たれても何発にも増えない。
        /// Initialize（発射）より前に呼ぶこと。分裂弾が分かれたあとの弾にも使う。
        /// </summary>
        public void MarkAsCopy()
        {
            _isCopy = true;
        }

        protected override void OnFired()
        {
            // 撃たれるたびに、あと何発で消えるかを最初の数に戻す
            _remainingHits = _hitsToDestroy;

            // コピーの弾や、1発だけの設定なら、ふつうの弾として飛ぶ
            if (_isCopy || _shotCount <= 1)
            {
                return;
            }

            // 狙っている向き（真ん中の弾の向き）の角度（度）
            float centerAngle = Mathf.Atan2(MoveDirection.y, MoveDirection.x) * Mathf.Rad2Deg;

            for (int i = 0; i < _shotCount; i++)
            {
                // 扇形の左端から右端まで、同じ間隔で並べる
                float ratio = (float)i / (_shotCount - 1); // 0（左端）〜 1（右端）
                float offset = Mathf.Lerp(-_spreadAngle / 2f, _spreadAngle / 2f, ratio);

                float angleRadians = (centerAngle + offset) * Mathf.Deg2Rad;
                Vector2 direction = new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians));

                // 自分のコピーを作り、「コピー」の印を付けてから発射する
                MultiShotBossBulletBase copy = Instantiate(this, transform.position, Quaternion.identity);
                copy.MarkAsCopy();
                copy.Initialize(direction, Owner, TargetPlayer);
            }

            // 元の弾は飛ばずに消える（コピーたちが代わりに飛ぶ）
            Destroy(gameObject);
        }
    }
}
