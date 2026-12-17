using System;
using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Gimmicks
{
    /// <summary>
    /// 崩れる壁。最初はその場に固定されていて、ダメージを受けて耐久が 0 になると崩れる。
    /// 崩れた後は重力反転で落ちる（上がる）ようになり、敵を押し潰せる。
    /// 箱に押し潰されると一撃で崩れる。
    /// </summary>
    public class BreakableWall : GravityObjectBase, IDamageable
    {
        /// <summary>壁が崩れたときに呼ばれる。</summary>
        public event Action OnCollapsed;

        private int _currentHp;
        private bool _isCollapsed;

        /// <summary>今の耐久値。</summary>
        public int CurrentHp => _currentHp;

        /// <summary>もう崩れたなら true。</summary>
        public bool IsCollapsed => _isCollapsed;

        /// <summary>まだ崩れていない（ダメージを受けられる）なら true。</summary>
        public bool IsAlive => !_isCollapsed;

        protected override void Awake()
        {
            base.Awake();

            _currentHp = Config.BreakableWallMaxHp;

            // 崩れるまではその場に固定する
            _gravityBody.SetGravityEnabled(false);
            _rigidbody.bodyType = RigidbodyType2D.Kinematic;
            _rigidbody.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// ダメージを受ける。押し潰し攻撃なら一撃で崩れる。
        /// </summary>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (_isCollapsed)
            {
                return;
            }

            if (isCrush)
            {
                _currentHp = 0;
            }
            else
            {
                _currentHp -= amount;
            }

            if (_currentHp <= 0)
            {
                Collapse();
            }
        }

        /// <summary>
        /// 壁を崩す。固定を解除して、重力で動くようにする。
        /// </summary>
        public void Collapse()
        {
            if (_isCollapsed)
            {
                return;
            }

            _isCollapsed = true;
            _currentHp = 0;

            _rigidbody.bodyType = RigidbodyType2D.Dynamic;
            _gravityBody.SetGravityEnabled(true);

            OnCollapsed?.Invoke();
        }

        protected override void OnCollisionEnter2D(Collision2D collision)
        {
            HandleBreakableHit(collision.collider, IsLanding(collision, _gravityBody.GravityUpDirection));
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            HandleBreakableHit(other, false);
        }
    }
}
