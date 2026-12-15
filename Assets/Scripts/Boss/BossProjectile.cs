using GravityGame.Core;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// ボスが撃つ弾。まっすぐ飛んで、プレイヤーに当たるとダメージを与えて消える。
    /// Collider2D は「Is Trigger」として使う（Awake で自動的にオンにする）。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public class BossProjectile : MonoBehaviour
    {
        [Header("寿命")]
        [Tooltip("この秒数が過ぎたら自動で消える。")]
        [SerializeField] private float lifeTime = 5.0f;

        [Header("当たり判定")]
        [Tooltip("当たったら弾が消える地形のレイヤー。")]
        [SerializeField] private LayerMask groundLayers;

        [Tooltip("プレイヤーに当たったときに押し返す速さ。")]
        [SerializeField] private float knockbackForce = 5.0f;

        [Header("見た目")]
        [Tooltip("ON なら、飛ぶ向きに合わせて弾を回転させる（右向きの画像を想定）。")]
        [SerializeField] private bool rotateToDirection = true;

        private Rigidbody2D rb;
        private GameObject owner;
        private int damage = 1;
        private Vector2 moveDirection = Vector2.right;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f; // 弾は重力の影響を受けない
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous; // 速い弾のすり抜け防止

            GetComponent<Collider2D>().isTrigger = true;
        }

        private void Start()
        {
            Destroy(gameObject, lifeTime);
        }

        /// <summary>
        /// 弾を発射する。生成した直後に呼ぶ。
        /// </summary>
        /// <param name="direction">飛ぶ向き。</param>
        /// <param name="speed">スピード。</param>
        /// <param name="damage">当たったときのダメージ。</param>
        /// <param name="owner">撃ったボス（自分には当たらない）。</param>
        public void Initialize(Vector2 direction, float speed, int damage, GameObject owner)
        {
            this.damage = damage;
            this.owner = owner;

            if (direction.sqrMagnitude > 0.0001f)
            {
                moveDirection = direction.normalized;
            }
            rb.linearVelocity = moveDirection * speed;

            if (rotateToDirection)
            {
                float angle = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            // 撃ったボス自身には当たらない
            if (owner != null && other.transform.IsChildOf(owner.transform))
            {
                return;
            }

            // ほかのボスの弾には当たらない
            if (other.GetComponent<BossProjectile>() != null)
            {
                return;
            }

            // プレイヤーに当たったらダメージを与えて消える（倒れているプレイヤーはすり抜ける）
            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player != null)
            {
                if (player.IsAlive)
                {
                    IDamageable target = player;
                    target.TakeDamage(damage, moveDirection * knockbackForce);
                    Destroy(gameObject);
                }
                return;
            }

            // 地形に当たったら消える
            if (IsInLayerMask(other.gameObject.layer, groundLayers))
            {
                Destroy(gameObject);
            }
        }

        /// <summary>レイヤーがレイヤーマスクに含まれているか調べる。</summary>
        private static bool IsInLayerMask(int layer, LayerMask mask)
        {
            return (mask.value & (1 << layer)) != 0;
        }
    }
}
