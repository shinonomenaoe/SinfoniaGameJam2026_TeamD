using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Player
{
    /// <summary>
    /// プレイヤーが撃つ弾。まっすぐ飛んで、敵や壊せる物に当たるとダメージを与える。
    /// Collider2D は「Is Trigger」として使う（Awake で自動的にオンにする）。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class PlayerBullet : MonoBehaviour
    {
        // Unity の「Default」レイヤーの番号
        private const int DefaultLayer = 0;

        // Initialize が呼ばれる前に当たったときのダメージ
        private const int DefaultDamage = 1;

        [Header("寿命")]
        [Tooltip("この秒数が過ぎたら自動で消える。")]
        [SerializeField] private float _lifeTime = 3.0f;

        [Header("当たり判定")]
        [Tooltip("当たったら弾が消える地形のレイヤー。")]
        [SerializeField] private LayerMask _groundLayers;

        [Tooltip("溜め弾のとき、敵を貫通するか。")]
        [SerializeField] private bool _canPierceOnCharge = false;

        private Rigidbody2D _rigidbody;
        private GameObject _owner;
        private int _damage = DefaultDamage;
        private bool _isCharged;

        /// <summary>溜め弾なら true。</summary>
        public bool IsCharged => _isCharged;

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();
            _rigidbody.gravityScale = 0f; // 弾は重力の影響を受けない
            _rigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous; // 速い弾のすり抜け防止

            GetComponent<Collider2D>().isTrigger = true;
        }

        private void Start()
        {
            Destroy(gameObject, _lifeTime);
        }

        /// <summary>
        /// 弾を発射する。生成した直後に呼ぶ。
        /// </summary>
        /// <param name="direction">飛ぶ向き。</param>
        /// <param name="speed">スピード。</param>
        /// <param name="damage">当たったときのダメージ。</param>
        /// <param name="isCharged">溜め弾なら true。</param>
        /// <param name="owner">撃ったプレイヤー（自分には当たらない）。</param>
        public void Initialize(Vector2 direction, float speed, int damage, bool isCharged, GameObject owner)
        {
            _damage = damage;
            _isCharged = isCharged;
            _owner = owner;
            _rigidbody.linearVelocity = direction.normalized * speed;
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            GameObject otherObject = other.gameObject;

            // 撃った本人と、同じプレイヤーレイヤーのものには当たらない
            // （Default レイヤーは敵や地形も使うので、同じレイヤーでも無視しない）
            if (_owner != null)
            {
                bool isOwner = other.transform.IsChildOf(_owner.transform);
                bool isSamePlayerLayer = _owner.layer != DefaultLayer && otherObject.layer == _owner.layer;
                if (isOwner || isSamePlayerLayer)
                {
                    return;
                }
            }

            // 味方のプレイヤーと、ほかの弾には当たらない
            if (other.GetComponentInParent<PlayerController>() != null || other.GetComponent<PlayerBullet>() != null)
            {
                return;
            }

            // ダメージを受けられる相手なら、ダメージを与える
            IDamageable target = other.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive)
            {
                target.TakeDamage(_damage);

                // 溜め弾で貫通がオンなら、消えずに飛び続ける
                bool canPierce = _isCharged && _canPierceOnCharge;
                if (!canPierce)
                {
                    Destroy(gameObject);
                }
                return;
            }

            // 地形に当たったら消える
            if (!other.isTrigger && IsInLayerMask(otherObject.layer, _groundLayers))
            {
                Destroy(gameObject);
            }
        }

        /// <summary>レイヤーがレイヤーマスクに含まれているか調べる。</summary>
        private static bool IsInLayerMask(int layer, LayerMask mask)
        {
            // 1 << layer で「そのレイヤーだけ 1 のビット」を作り、マスクと重なるか調べる
            return (mask.value & (1 << layer)) != 0;
        }
    }
}
