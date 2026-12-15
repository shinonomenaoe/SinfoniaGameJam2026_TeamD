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

        private int currentHp;
        private bool isCollapsed;

        /// <summary>今の耐久値。</summary>
        public int CurrentHp => currentHp;

        /// <summary>もう崩れたなら true。</summary>
        public bool IsCollapsed => isCollapsed;

        /// <summary>まだ崩れていない（ダメージを受けられる）なら true。</summary>
        public bool IsAlive => !isCollapsed;

        protected override void Awake()
        {
            base.Awake();

            currentHp = Config.breakableWallMaxHp;

            // 崩れるまではその場に固定する
            gravityBody.SetGravityEnabled(false);
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// ダメージを受ける。押し潰し攻撃なら一撃で崩れる。
        /// </summary>
        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (isCollapsed)
            {
                return;
            }

            if (isCrush)
            {
                currentHp = 0;
            }
            else
            {
                currentHp -= amount;
            }

            if (currentHp <= 0)
            {
                Collapse();
            }
        }

        /// <summary>
        /// 壁を崩す。固定を解除して、重力で動くようにする。
        /// </summary>
        public void Collapse()
        {
            if (isCollapsed)
            {
                return;
            }

            isCollapsed = true;
            currentHp = 0;

            rb.bodyType = RigidbodyType2D.Dynamic;
            gravityBody.SetGravityEnabled(true);

            OnCollapsed?.Invoke();
        }
    }
}
