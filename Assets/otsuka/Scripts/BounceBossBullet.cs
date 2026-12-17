using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// 地形に当たると、消えずに跳ね返るボスの弾（跳ね返り弾）。
    /// 跳ね返れる回数を使い切ったあとに地形に当たると消える。
    ///
    /// 【しくみ】
    /// 毎フレーム、進む先にレイ（見えない線）を飛ばして、地形にぶつかりそうかを調べる。
    /// ぶつかりそうなら、当たった面の向き（法線）を使って、鏡のように向きを反転させる。
    ///
    /// 【大事な設定】
    /// 親クラスの「Ground Layers」は必ず Nothing（何も選ばない）にすること。
    /// そこに地形が入っていると、跳ね返る前に親クラスが弾を消してしまう。
    /// 跳ね返る地形は、この弾の「Bounce Layers」で選ぶ。
    /// </summary>
    public class BounceBossBullet : MultiShotBossBulletBase
    {
        // 弾の大きさがわからないときに使う半径（ワールド単位）
        private const float DefaultRadius = 0.1f;

        [Header("跳ね返り")]
        [Tooltip("跳ね返る地形のレイヤー（Ground など）。")]
        [SerializeField] private LayerMask _bounceLayers;

        [Tooltip("地形で跳ね返れる回数。使い切ったら、次に地形に当たったときに消える。")]
        [SerializeField] private int _maxBounceCount = 3;

        // 今飛んでいる向き（親クラスの MoveDirection は途中で変えられないので、自分で持つ）
        private Vector2 _currentDirection;

        // あと何回跳ね返れるか
        private int _remainingBounceCount;

        // 弾の半径（地形にぶつかるかを調べるのに使う）
        private float _radius = DefaultRadius;

        protected override void Awake()
        {
            base.Awake();

            // コライダーの大きさから弾の半径を求める（縦と横の小さいほう）
            Collider2D bulletCollider = GetComponent<Collider2D>();
            Vector3 extents = bulletCollider.bounds.extents;
            _radius = Mathf.Max(Mathf.Min(extents.x, extents.y), DefaultRadius);
        }

        protected override void OnFired()
        {
            // 同時に何発も出す処理（親クラス）を先に行う
            base.OnFired();

            _currentDirection = MoveDirection;
            _remainingBounceCount = _maxBounceCount;
        }

        /// <summary>
        /// 進む先に地形があれば跳ね返る（回数が無ければ消える）。無ければそのまま進む。
        /// </summary>
        /// <param name="deltaTime">前のフレームからの経過時間（秒）。</param>
        protected override void UpdateMovement(float deltaTime)
        {
            // このフレームで進む距離だけ先に、弾と同じ太さの円を飛ばして地形を探す
            float moveDistance = Speed * deltaTime;
            RaycastHit2D[] hits = Physics2D.CircleCastAll(Rigidbody.position, _radius, _currentDirection, moveDistance, _bounceLayers);

            // 見つかったもの（近い順に並んでいる）から、いちばん近い「地形」を探す
            RaycastHit2D groundHit = default;
            bool hasGroundHit = false;
            foreach (RaycastHit2D hit in hits)
            {
                // distance が 0 のものは、すでにめり込んでいるので跳ね返りの判定には使わない
                if (hit.distance > 0f && IsGround(hit.collider))
                {
                    groundHit = hit;
                    hasGroundHit = true;
                    break;
                }
            }

            if (hasGroundHit)
            {
                if (_remainingBounceCount <= 0)
                {
                    // 回数を使い切ったので消える
                    Destroy(gameObject);
                    return;
                }

                _remainingBounceCount--;

                // 当たった面の向きを使って、鏡のように跳ね返る向きを求める
                _currentDirection = Vector2.Reflect(_currentDirection, groundHit.normal).normalized;
            }

            Rigidbody.linearVelocity = _currentDirection * Speed;

            // 見た目も飛んでいる向きに合わせる
            RotateToDirection(_currentDirection);
        }

        /// <summary>
        /// 跳ね返る相手（地形）かどうかを調べる。
        /// プレイヤー・撃ったボス・弾・トリガーは地形ではないので跳ね返らない
        /// （プレイヤーに当たったときのダメージは、親クラスがやってくれる）。
        /// </summary>
        /// <param name="other">調べるコライダー。</param>
        private bool IsGround(Collider2D other)
        {
            if (other.isTrigger)
            {
                return false;
            }

            if (Owner != null && other.transform.IsChildOf(Owner.transform))
            {
                return false;
            }

            if (other.GetComponentInParent<PlayerController>() != null)
            {
                return false;
            }

            if (other.GetComponent<BossBulletBase>() != null || other.GetComponent<PlayerBullet>() != null)
            {
                return false;
            }

            return true;
        }
    }
}
