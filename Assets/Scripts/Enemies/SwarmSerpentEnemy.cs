using GravityGame.Core;
using GravityGame.Gravity;
using UnityEngine;

namespace GravityGame.Enemies
{
    public sealed class SwarmSerpentEnemy : MonoBehaviour
    {
        [SerializeField] private SwarmSerpentCore _corePrefab;
        [SerializeField, Range(1, 64)] private int _count = 10;
        [SerializeField, Min(0.1f)] private float _spacing = 0.65f;
        [SerializeField, Min(0.1f)] private float _speed = 4f;
        [SerializeField, Min(0)] private float _amplitude = 0.8f;
        [SerializeField, Min(0.1f)] private float _waveLength = 6f;
        [SerializeField, Min(0)] private float _gravityOffset = 1.2f;
        [SerializeField, Min(0.1f)] private float _verticalSpeed = 3f;
        [SerializeField, Min(1)] private float _travelDistance = 36f;

        private SwarmSerpentCore[] _cores;
        private float _distance;
        private float _height;

#if UNITY_EDITOR
        // Sceneビューだけに描画し、配置データにプレビュー用の子を残さない。
        private void OnDrawGizmos()
        {
            if (Application.IsPlaying(gameObject) || UnityEditor.SceneView.currentDrawingSceneView == null ||
                _corePrefab == null || !_corePrefab.TryGetComponent(out SpriteRenderer source)) return;

            Sprite sprite = source.sprite;
            if (sprite == null) return;

            Vector3 size = Vector3.Scale(sprite.bounds.size,
                Vector3.Scale(transform.lossyScale, source.transform.localScale));

            for (int i = 0; i < _count; i++)
            {
                Vector3 center = GetStartPosition(i);
                Rect bounds = new Rect(center.x - size.x * 0.5f, center.y - size.y * 0.5f, size.x, size.y);
                Gizmos.DrawGUITexture(bounds, sprite.texture);
            }
        }
#endif

        private Vector3 GetStartPosition(int index)
        {
            return transform.position + Vector3.right * (index * _spacing);
        }

        private void FixedUpdate()
        {
            if (InGameManager.Instance != null && !InGameManager.Instance.IsPlaying()) return;
            if (_cores == null)
            {
                Camera camera = Camera.main;
                if (camera != null)
                {
                    Vector3 point = camera.WorldToViewportPoint(transform.position);
                    if (point.z <= 0 || point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1) return;
                }

                _cores = new SwarmSerpentCore[_count];
                for (int i = 0; i < _cores.Length; i++)
                {
                    Vector3 start = GetStartPosition(i);
                    _cores[i] = Instantiate(_corePrefab, start, Quaternion.identity, transform);
                }
            }

            float step = _speed * Time.fixedDeltaTime;
            _distance += step;
            GravityController gravity = GravityController.Instance;
            float sign = gravity == null ? -1f : (int)gravity.CurrentDirection;
            _height = Mathf.MoveTowards(_height, sign * _gravityOffset, _verticalSpeed * Time.fixedDeltaTime);

            bool hasSurvivors = false;
            for (int i = 0; i < _cores.Length; i++)
            {
                SwarmSerpentCore core = _cores[i];
                if (core == null || !core.IsAlive) continue;
                hasSurvivors = true;

                // 各コアが開始地点を通過した順に同じ波形へ入る。撃破されても間隔は詰めない。
                float progress = _distance - i * _spacing;
                float wave = Mathf.Sin(Mathf.Max(0f, progress) * 2f * Mathf.PI / _waveLength);
                Vector2 offset = new Vector2(-progress, _height + wave * _amplitude);
                core.Body.MovePosition((Vector2)transform.position + offset);
            }

            if (!hasSurvivors || _distance > _travelDistance + (_cores.Length - 1) * _spacing)
                Destroy(gameObject);
        }
    }
}
