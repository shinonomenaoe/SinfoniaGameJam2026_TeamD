using System;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Gravity;
using UnityEngine;

namespace GravityGame.Gimmicks
{
    /// <summary>
    /// 重力反転で動くギミック（箱・瓦礫・崩れる壁）の共通の親クラス。
    /// 重力の方向に速いスピードでぶつかった相手を押し潰す（圧殺）。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(GravityBody2D), typeof(Collider2D))]
    public class GravityObjectBase : MonoBehaviour
    {
        [Header("設定")]
        [Tooltip("ギミックの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] protected GimmickConfig config;

        [Header("圧殺")]
        [Tooltip("押し潰せる相手のレイヤー（敵・崩れる壁など）。")]
        [SerializeField] protected LayerMask crushTargetLayers;

        [Header("演出")]
        [Tooltip("重力で動かせる物だと分かるように光らせるパーティクル（無くてもよい）。")]
        [SerializeField] protected ParticleSystem gravityAuraParticle;

        /// <summary>相手を押し潰したときに呼ばれる。引数は押し潰した相手。</summary>
        public event Action<GameObject> OnCrushedTarget;

        protected Rigidbody2D rb;
        protected GravityBody2D gravityBody;

        // 1つ前の FixedUpdate で記録した「重力方向のスピード」。
        // ぶつかった瞬間はもう速度が 0 になっていることがあるので、ぶつかる前の値を覚えておく。
        protected float lastGravitySpeed;

        /// <summary>ギミックの調整値。</summary>
        protected GimmickConfig Config => config;

        protected virtual void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            gravityBody = GetComponent<GravityBody2D>();

            if (config == null)
            {
                Debug.LogWarning($"{name}: GimmickConfig が設定されていません。デフォルト値を使います。");
                config = ScriptableObject.CreateInstance<GimmickConfig>();
            }

            gravityBody.GravityMultiplier = config.gravityMultiplier;
        }

        protected virtual void OnEnable()
        {
            gravityBody.OnGravityFlipped += OnGravityFlipped;
        }

        protected virtual void OnDisable()
        {
            gravityBody.OnGravityFlipped -= OnGravityFlipped;
        }

        protected virtual void FixedUpdate()
        {
            lastGravitySpeed = gravityBody.GetSpeedAlongGravity();
        }

        protected virtual void OnCollisionEnter2D(Collision2D collision)
        {
            // 重力で動いていないときは押し潰さない
            if (!gravityBody.IsGravityEnabled)
            {
                return;
            }

            // ぶつかる前のスピードが遅ければ押し潰さない
            if (lastGravitySpeed < config.crushMinSpeed)
            {
                return;
            }

            // 押し潰せるレイヤーか調べる
            GameObject targetObject = collision.gameObject;
            if ((crushTargetLayers.value & (1 << targetObject.layer)) == 0)
            {
                return;
            }

            // 相手が重力の方向（自分の落ちていく先）にいるか調べる。横からぶつかっただけなら潰さない
            Vector2 fallDirection = -gravityBody.GravityUpDirection;
            Vector2 toTarget = collision.collider.bounds.center - transform.position;
            if (Vector2.Dot(toTarget.normalized, fallDirection) < 0.3f)
            {
                return;
            }

            // ダメージを受けられる相手か調べる
            IDamageable target = collision.collider.GetComponentInParent<IDamageable>();
            if (target == null || !target.IsAlive)
            {
                return;
            }

            // 押し潰す！
            target.TakeDamage(config.crushDamage, fallDirection * config.crushKnockback, true);
            OnCrushedTarget?.Invoke(targetObject);
            OnCrushed(targetObject);
        }

        /// <summary>
        /// 重力で動かせることを示すパーティクルのオン・オフ。
        /// </summary>
        public void SetGravityAuraActive(bool active)
        {
            if (gravityAuraParticle == null)
            {
                return;
            }

            if (active)
            {
                gravityAuraParticle.Play();
            }
            else
            {
                gravityAuraParticle.Stop();
            }
        }

        /// <summary>
        /// 重力が反転したときに呼ばれる。子クラスで処理を追加できる。
        /// </summary>
        protected virtual void OnGravityFlipped(GravityDirection newDirection)
        {
        }

        /// <summary>
        /// 相手を押し潰したときに呼ばれる。子クラスで処理を追加できる。
        /// </summary>
        protected virtual void OnCrushed(GameObject target)
        {
        }
    }
}
