using UnityEngine;

namespace GravityGame.Gimmicks
{
    [RequireComponent(typeof(ReleasableFallingDebris), typeof(SpriteRenderer))]
    public sealed class RespawningFallingWall : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float _respawnSeconds = 10f;
        private Vector2 _origin;
        private float _readyAt;
        private ReleasableFallingDebris _debris;
        private SpriteRenderer _sprite;

        private void Awake()
        {
            _origin = transform.position;
            _debris = GetComponent<ReleasableFallingDebris>();
            _sprite = GetComponent<SpriteRenderer>();
        }

        internal void BeginCooldown()
        {
            _sprite.enabled = false;
            _readyAt = Time.time + _respawnSeconds;
        }

        private void Update()
        {
            if (_debris.State == ReleasableFallingDebris.DebrisState.Waiting && Time.time >= _readyAt)
            {
                _debris.Rearm(_origin);
                _sprite.enabled = true;
            }
        }
    }
}
