using UnityEngine;

namespace GravityGame.Enemies
{
    internal sealed class EnemyVisibilityChecker
    {
        private const float ExitMargin = 0.03f;
        private bool _paused;

        public bool CanAct(Rigidbody2D body)
        {
            Camera camera = Camera.main;
            bool outside = false;
            if (camera != null)
            {
                Vector3 point = camera.WorldToViewportPoint(body.transform.position);
                float margin = _paused ? 0f : ExitMargin;
                outside = point.z < camera.nearClipPlane || point.z > camera.farClipPlane ||
                    point.x < -margin || point.x > 1f + margin ||
                    point.y < -margin || point.y > 1f + margin;
            }

            if (_paused != outside)
            {
                if (outside && body.simulated)
                {
                    body.simulated = false;
                    _paused = true;
                }
                else if (!outside)
                {
                    Resume(body);
                }
            }
            return !outside;
        }

        public void Resume(Rigidbody2D body)
        {
            if (_paused && body != null)
                body.simulated = true;
            _paused = false;
        }
    }
}
