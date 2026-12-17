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

        public bool Fall(Vector3 center, float radius)
        {
            _speed += _acceleration * Time.deltaTime;
            transform.position += Vector3.down * (_speed * Time.deltaTime);
            return transform.position.y - _diameter * 0.5f <= center.y + radius;
        }
    }
}
