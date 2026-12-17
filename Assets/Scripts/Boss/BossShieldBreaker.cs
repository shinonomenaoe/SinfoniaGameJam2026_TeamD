using UnityEngine;

namespace GravityGame.Boss
{
    public sealed class BossShieldBreaker : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float _acceleration = 30f;
        [SerializeField, Min(0.1f)] private float _diameter = 1.6f;
        private float _speed;

        private void Awake()
        {
            SpriteRenderer view = GetComponent<SpriteRenderer>();
            if (view.sprite != null)
                transform.localScale = Vector3.one * (_diameter / view.sprite.bounds.size.y);
        }

        public bool Fall(Vector3 center, float radius, Vector3 direction)
        {
            _speed += _acceleration * Time.deltaTime;
            transform.position += direction * (_speed * Time.deltaTime);
            float distanceAlongFall = Vector3.Dot(center - transform.position, direction);
            return distanceAlongFall <= radius + _diameter * 0.5f;
        }
    }
}
