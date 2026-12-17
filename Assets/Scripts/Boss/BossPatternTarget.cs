using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Boss
{
    public sealed class BossPatternTarget : MonoBehaviour, IDamageable
    {
        public int Hp { get; set; }
        public bool IsAlive => Hp > 0;

        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            Hp -= amount;
            if (!IsAlive) gameObject.SetActive(false);
        }
    }
}
