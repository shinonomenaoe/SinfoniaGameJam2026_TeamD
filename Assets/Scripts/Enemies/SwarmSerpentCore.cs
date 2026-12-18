using GravityGame.Core;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Enemies
{
    // 群れの各コアと突進機で共通の被弾・接触処理。
    [RequireComponent(typeof(Rigidbody2D), typeof(Collider2D))]
    public sealed class SwarmSerpentCore : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1)] private int _hp = 1;
        [SerializeField, Min(0)] private int _contactDamage = 1;
        [SerializeField, Min(0)] private float _knockback = 6f;

        public static event System.Action<SwarmSerpentCore, bool> OnCoreDefeated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEvents() => OnCoreDefeated = null;

        public bool IsAlive => _hp > 0;
        public Rigidbody2D Body { get; private set; }

        private void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
        }

        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (!IsAlive || amount <= 0) return;
            _hp = Mathf.Max(0, _hp - amount);
            if (!IsAlive)
            {
                OnCoreDefeated?.Invoke(this, isCrush);
                Destroy(gameObject);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsAlive || (InGameManager.Instance != null && !InGameManager.Instance.IsPlaying())) return;
            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive) return;

            Vector2 away = (Vector2)player.transform.position - Body.position;
            player.TakeDamage(_contactDamage, away.normalized * _knockback);
        }
    }
}
