using UnityEngine;

namespace GravityGame.Gimmicks
{
    public class GravityDebris : GravityObjectBase
    {
        // Legacy serialized key required by MockSceneBuilder.
        [SerializeField, HideInInspector] private bool _shouldUseLifeTime;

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
