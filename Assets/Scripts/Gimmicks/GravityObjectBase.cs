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
        // 相手が「落ちていく先」にいるとみなす向きの近さ（内積。1 で真下、0 で真横）。
        // これより小さいときは、横からぶつかっただけとして押し潰さない
        private const float CrushDirectionDotThreshold = 0.3f;

        [Header("設定")]
        [Tooltip("ギミックの調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] protected GimmickConfig _config;

        [Header("圧殺")]
        [Tooltip("押し潰せる相手のレイヤー（敵・崩れる壁など）。")]
        [SerializeField] protected LayerMask _crushTargetLayers;

        [Header("演出")]
        [Tooltip("重力で動かせる物だと分かるように光らせるパーティクル（無くてもよい）。")]
        [SerializeField] protected ParticleSystem _gravityAuraParticle;

        /// <summary>相手を押し潰したときに呼ばれる。引数は押し潰した相手。</summary>
        public event Action<GameObject> OnCrushedTarget;

        protected Rigidbody2D _rigidbody;
        protected GravityBody2D _gravityBody;

        // 1つ前の FixedUpdate で記録した「重力方向のスピード」。
        // ぶつかった瞬間はもう速度が 0 になっていることがあるので、ぶつかる前の値を覚えておく。
        protected float _lastGravitySpeed;

        /// <summary>ギミックの調整値。</summary>
        protected GimmickConfig Config => _config;

        protected virtual void Awake()
        {
            _rigidbody = GetComponent<Rigidbody2D>();
            _gravityBody = GetComponent<GravityBody2D>();

            if (_config == null)
            {
                Debug.LogWarning($"{name}: GimmickConfig が設定されていません。デフォルト値を使います。");
                _config = ScriptableObject.CreateInstance<GimmickConfig>();
            }

            _gravityBody.GravityMultiplier = _config.GravityMultiplier;
        }

        protected virtual void OnEnable()
        {
            _gravityBody.OnGravityFlipped += OnGravityFlipped;
        }

        protected virtual void OnDisable()
        {
            _gravityBody.OnGravityFlipped -= OnGravityFlipped;
        }

        protected virtual void FixedUpdate()
        {
            _lastGravitySpeed = _gravityBody.GetSpeedAlongGravity();
        }

        private bool _spent;

        protected void HandleBreakableHit(Collider2D other, bool landed)
        {
            if (_spent || !_gravityBody.IsGravityEnabled || _lastGravitySpeed <= 0f)
            {
                return;
            }

            IDamageable target = other.GetComponentInParent<IDamageable>();
            if (IsEnemy(target))
            {
                _spent = true;
                target.TakeDamage(Config.CrushDamage, -_gravityBody.GravityUpDirection * Config.CrushKnockback, true);
                OnCrushedTarget?.Invoke(other.gameObject);
            }
            else if (landed)
            {
                _spent = true;
            }
            else
            {
                return;
            }

            Destroy(gameObject);
        }

        internal static bool IsEnemy(IDamageable target)
        {
            return target is Enemies.EnemyController || target is Enemies.FlyingShooterEnemy ||
                   target is Boss.BossController;
        }

        internal static bool IsLanding(Collision2D collision, Vector2 up)
        {
            if (collision.rigidbody != null && collision.rigidbody.bodyType != RigidbodyType2D.Static)
            {
                return false;
            }

            for (int i = 0; i < collision.contactCount; i++)
            {
                if (Vector2.Dot(collision.GetContact(i).normal, up) > 0.5f)
                {
                    return true;
                }
            }
            return false;
        }

        protected virtual void OnCollisionEnter2D(Collision2D collision)
        {
            // 重力で動いていないときは押し潰さない
            if (!_gravityBody.IsGravityEnabled)
            {
                return;
            }

            // ぶつかる前のスピードが遅ければ押し潰さない
            if (_lastGravitySpeed < _config.CrushMinSpeed)
            {
                return;
            }

            // 押し潰せるレイヤーか調べる
            // （1 << layer で「そのレイヤーだけ 1 のビット」を作り、マスクと重なるか調べる）
            GameObject targetObject = collision.gameObject;
            if ((_crushTargetLayers.value & (1 << targetObject.layer)) == 0)
            {
                return;
            }

            // 相手が重力の方向（自分の落ちていく先）にいるか調べる。横からぶつかっただけなら潰さない
            Vector2 fallDirection = -_gravityBody.GravityUpDirection;
            Vector2 toTarget = collision.collider.bounds.center - transform.position;
            if (Vector2.Dot(toTarget.normalized, fallDirection) < CrushDirectionDotThreshold)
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
            target.TakeDamage(_config.CrushDamage, fallDirection * _config.CrushKnockback, true);
            OnCrushedTarget?.Invoke(targetObject);
            OnCrushed(targetObject);
        }

        /// <summary>
        /// 重力で動かせることを示すパーティクルのオン・オフ。
        /// </summary>
        public void SetGravityAuraActive(bool isActive)
        {
            if (_gravityAuraParticle == null)
            {
                return;
            }

            if (isActive)
            {
                _gravityAuraParticle.Play();
            }
            else
            {
                _gravityAuraParticle.Stop();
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
