using System.Collections;
using GravityGame.Core;
using GravityGame.Gravity;
using UnityEngine;
using UnityEngine.Events;

namespace GravityGame.Boss
{
    public sealed class BossShield : MonoBehaviour
    {
        [SerializeField] private BossShieldBreaker _rockPrefab;
        [SerializeField, Min(0.1f)] private float _radius = 3.9f;
        [SerializeField, Min(0.1f)] private float _dropHeight = 5f;
        [SerializeField, Min(0.1f)] private float _timeout = 2f;
        [SerializeField] private Color _color = Color.cyan;
        [SerializeField] private UnityEvent _onDropStarted = new();
        [SerializeField] private UnityEvent _onShieldBroken = new();

        public bool IsShieldBroken { get; private set; }
        public bool IsBreaking { get; private set; }
        public float Radius => _radius;

        private LineRenderer _ring;
        private CircleCollider2D _boundary;

        private void Awake()
        {
            _boundary = gameObject.AddComponent<CircleCollider2D>();
            _boundary.isTrigger = true;
            _boundary.radius = _radius;
            _ring = gameObject.AddComponent<LineRenderer>();
            _ring.sharedMaterial = GetComponent<SpriteRenderer>().sharedMaterial;
            _ring.sortingOrder = 46;
            _ring.useWorldSpace = false;
            _ring.loop = true;
            _ring.widthMultiplier = 0.12f;
            _ring.startColor = _ring.endColor = _color;
            _ring.positionCount = 96;
            for (int i = 0; i < _ring.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2f / _ring.positionCount;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * _radius);
            }
        }

        public IEnumerator BreakByRock(System.Action onComplete)
        {
            IsBreaking = true;
            _onDropStarted.Invoke();
            if (_rockPrefab != null)
            {
                GravityController gravity = GravityController.Instance;
                Vector3 direction = gravity != null && gravity.CurrentDirection == GravityDirection.Up
                    ? Vector3.up
                    : Vector3.down;
                Vector3 start = transform.position - direction * (_radius + _dropHeight);
                BossShieldBreaker rock = Instantiate(_rockPrefab, start, Quaternion.identity, transform);
                float elapsed = 0f;
                while (rock != null && elapsed < _timeout && !rock.Fall(transform.position, _radius, direction))
                {
                    elapsed += Time.deltaTime;
                    yield return null;
                }
                if (rock != null) Destroy(rock.gameObject);
            }

            _boundary.enabled = false;
            IsShieldBroken = true;
            _onShieldBroken.Invoke();
            _ring.startColor = _ring.endColor = Color.white;
            const float duration = 0.15f;
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                transform.localScale = Vector3.one * (1f + t);
                _ring.widthMultiplier = 0.2f * (1f - t / duration);
                yield return null;
            }
            _ring.enabled = false;
            IsBreaking = false;
            onComplete();
        }
    }
}
