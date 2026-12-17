using System.Collections;
using System.Collections.Generic;
using GravityGame.Core;
using GravityGame.Gravity;
using GravityGame.Player;
using UnityEngine;
using UnityEngine.Events;

namespace GravityGame.Gimmicks
{
    [RequireComponent(typeof(BoxCollider2D))]
    public sealed class FallingRockSpawner : MonoBehaviour, IDamageable
    {
        private enum TriggerMode { Proximity, Shot, GravityFlip, External, Automatic }

        [SerializeField] private ReleasableFallingDebris _rock;
        [SerializeField] private TriggerMode _mode;
        [SerializeField, Min(0.1f)] private float _radius = 4f;
        [Tooltip("通路の中心から天井・床側の生成位置までの距離")]
        [SerializeField, Min(0)] private float _height = 3f;
        [SerializeField, Min(0)] private float _warning = 0.6f;
        [SerializeField, Min(1)] private int _count = 1;
        [SerializeField, Min(0.05f)] private float _interval = 0.8f;
        [SerializeField] private bool _canRepeat;
        [SerializeField, Min(0.05f)] private float _cooldown = 3f;
        [SerializeField] private UnityEvent _onTriggered = new UnityEvent();
        [SerializeField] private UnityEvent _onImpact = new UnityEvent();

        private readonly List<Collider2D> _hits = new List<Collider2D>();
        private GravityController _gravity;
        private bool _busy;
        private bool _spent;

        public bool IsAlive => _mode == TriggerMode.Shot && CanTrigger;
        private bool CanTrigger => isActiveAndEnabled && !_busy && !_spent && _rock != null;

        private void OnEnable()
        {
            SetTargetVisible(IsAlive);
            Subscribe();
        }

        private void Start() => Subscribe();

        private void Subscribe()
        {
            if (_mode != TriggerMode.GravityFlip || _gravity != null) return;
            _gravity = GravityController.Instance;
            if (_gravity != null) _gravity.OnGravityChanged += HandleFlip;
        }

        private void OnDisable()
        {
            if (_gravity != null) _gravity.OnGravityChanged -= HandleFlip;
            _gravity = null;
            StopAllCoroutines();
            _busy = false;
            SetTargetVisible(false);
        }

        private void SetTargetVisible(bool visible)
        {
            GetComponent<BoxCollider2D>().enabled = visible;
            if (TryGetComponent(out SpriteRenderer sprite)) sprite.enabled = visible;
        }

        private void HandleFlip(GravityDirection direction) => TriggerDrop();

        public void TakeDamage(int amount, Vector2 knockback = default, bool isCrush = false)
        {
            if (IsAlive && amount > 0 && !isCrush) TriggerDrop();
        }

        private void FixedUpdate()
        {
            if (!CanTrigger) return;
            if (_mode == TriggerMode.Automatic)
            {
                TriggerDrop();
                return;
            }
            if (_mode != TriggerMode.Proximity) return;

            Physics2D.OverlapCircle(transform.position, _radius, new ContactFilter2D { useTriggers = true }, _hits);
            foreach (Collider2D hit in _hits)
            {
                if (hit.GetComponentInParent<PlayerController>() == null) continue;
                TriggerDrop();
                return;
            }
        }

        public void TriggerDrop()
        {
            if (CanTrigger) StartCoroutine(SpawnBurst());
        }

        private IEnumerator SpawnBurst()
        {
            _busy = true;
            _spent = !_canRepeat;
            SetTargetVisible(false);
            _onTriggered.Invoke();
            for (int i = 0; i < _count; i++)
            {
                if (i > 0) yield return new WaitForSeconds(_interval);
                GravityController gravity = GravityController.Instance;
                GravityDirection direction = gravity == null ? GravityDirection.Down : gravity.CurrentDirection;
                Vector3 position = transform.position - Vector3.up * ((int)direction * _height);
                var rock = Instantiate(_rock, position, Quaternion.identity);
                rock.OnDestroyed += HandleImpact;
                rock.ScheduleDrop(direction, _warning);
            }
            yield return new WaitForSeconds(_cooldown);
            _busy = false;
            SetTargetVisible(IsAlive);
        }

        private void HandleImpact(ReleasableFallingDebris rock)
        {
            if (this != null) _onImpact.Invoke();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            if (_mode == TriggerMode.Proximity) Gizmos.DrawWireSphere(transform.position, _radius);
            Gizmos.DrawWireCube(transform.position + Vector3.up * _height, Vector3.one);
            Gizmos.DrawWireCube(transform.position - Vector3.up * _height, Vector3.one);
        }
    }
}
