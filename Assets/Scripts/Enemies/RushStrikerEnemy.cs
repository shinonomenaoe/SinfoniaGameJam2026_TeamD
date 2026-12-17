using GravityGame.Core;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Enemies
{
    [RequireComponent(typeof(SwarmSerpentCore), typeof(SpriteRenderer))]
    public sealed class RushStrikerEnemy : MonoBehaviour
    {
        private enum Phase { Waiting, Warning, Charging, Returning }
        private const float BlinkInterval = 0.08f;

        [SerializeField, Min(0.1f)] private float _range = 9f;
        [SerializeField, Min(0)] private float _warningDuration = 0.55f;
        [SerializeField, Min(0.1f)] private float _chargeSpeed = 13f;
        [SerializeField, Min(0.1f)] private float _returnSpeed = 5f;
        [SerializeField, Min(0)] private float _cooldown = 0.8f;

        private readonly EnemyVisibilityChecker _visibility = new EnemyVisibilityChecker();
        private Rigidbody2D _body;
        private SpriteRenderer _sprite;
        private Color _normal;
        private Vector2 _home;
        private Vector2 _destination;
        private PlayerController[] _players;
        private PlayerController _target;
        private Phase _phase;
        private float _timer;

        private void Start()
        {
            _body = GetComponent<Rigidbody2D>();
            _sprite = GetComponent<SpriteRenderer>();
            _normal = _sprite.color;
            _home = _body.position;
            _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        }

        private void OnDisable()
        {
            _visibility.Resume(_body);
        }

        private void FixedUpdate()
        {
            if (InGameManager.Instance != null && !InGameManager.Instance.IsPlaying()) return;
            _timer -= Time.fixedDeltaTime;
            switch (_phase)
            {
                case Phase.Waiting:
                    if (!_visibility.CanAct(_body) || _timer > 0f) return;
                    _target = FindTarget();
                    if (_target == null) return;
                    _phase = Phase.Warning;
                    _timer = _warningDuration;
                    break;

                case Phase.Warning:
                    _sprite.color = Mathf.FloorToInt(_timer / BlinkInterval) % 2 == 0 ? Color.red : _normal;
                    if (_timer > 0f) return;
                    _sprite.color = _normal;
                    if (_target == null || !_target.IsAlive || !_target.isActiveAndEnabled)
                    {
                        _phase = Phase.Waiting;
                        return;
                    }
                    Vector2 delta = (Vector2)_target.transform.position - _home;
                    _destination = _home + Vector2.ClampMagnitude(delta, _range);
                    _phase = Phase.Charging;
                    break;

                case Phase.Charging:
                    if (MoveTo(_destination, _chargeSpeed)) _phase = Phase.Returning;
                    break;

                case Phase.Returning:
                    if (!MoveTo(_home, _returnSpeed)) return;
                    _timer = _cooldown;
                    _phase = Phase.Waiting;
                    break;
            }
        }

        private bool MoveTo(Vector2 goal, float speed)
        {
            if (_body.position == goal) return true;
            _body.MovePosition(Vector2.MoveTowards(_body.position, goal, speed * Time.fixedDeltaTime));
            return false;
        }

        private PlayerController FindTarget()
        {
            PlayerController nearest = null;
            float best = _range;
            foreach (PlayerController player in _players)
            {
                if (player == null || !player.isActiveAndEnabled || !player.IsAlive) continue;
                float distance = Vector2.Distance(_home, player.transform.position);
                if (distance > best) continue;
                best = distance;
                nearest = player;
            }
            return nearest;
        }
    }
}
