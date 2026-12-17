using UnityEngine;

namespace GravityGame.Boss
{
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class BossPatternBullet : MonoBehaviour
    {
        [Min(0.01f)] public float Diameter = 1f;
        [Min(0.1f)] public float SpeedMultiplier = 1f;
        [Min(0)] public int Damage = 1;
        [Min(0)] public int HitPoints;
        [Min(0)] public float BlastRadius;
        public Sprite ArmedSprite;
    }
}
