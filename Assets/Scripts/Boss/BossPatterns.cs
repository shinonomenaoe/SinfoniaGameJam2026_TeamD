using System.Collections;
using System.Collections.Generic;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    internal sealed class BossPatterns
    {
        private readonly BossPatternArt _art;
        private readonly PlayerController[] _players;
        private readonly Vector2 _origin;
        private readonly Vector2 _center;
        private readonly Vector2 _half;
        private readonly GameObject _root = new GameObject("Boss special");
        private readonly IEnumerator _routine;
        private float _dt;
        private Transform _well;

        public BossPatterns(BossPatternArt art, Camera view, PlayerController[] players,
            Vector2 origin, int index)
        {
            _art = art;
            _players = players;
            _origin = origin;
            _center = view.transform.position;
            _half = new Vector2(view.aspect, 1f) * view.orthographicSize;
            _routine = index switch
            {
                0 => GravityWell(),
                1 => AirStrike(),
                2 => Shutter(),
                3 => Mines(),
                _ => Replay()
            };
        }

        public bool Tick(float dt)
        {
            _dt = dt;
            return _routine.MoveNext();
        }

        public void Clear()
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }

        private Transform Spawn(BossPatternBullet prefab, Vector2 position, float scale = 1f)
        {
            var bullet = Object.Instantiate(prefab, position, Quaternion.identity, _root.transform);
            var go = bullet.gameObject;
            var sprite = bullet.GetComponent<SpriteRenderer>().sprite;
            float extent = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
            go.transform.localScale = Vector3.one * (prefab.Diameter * scale / extent);
            int hp = prefab.HitPoints;
            if (hp > 0)
            {
                var hit = go.AddComponent<CircleCollider2D>();
                hit.isTrigger = true;
                hit.radius = extent * 0.5f;
                go.AddComponent<BossPatternTarget>().Hp = hp;
            }
            return go.transform;
        }

        private static bool Active(PlayerController p) => p && p.isActiveAndEnabled && p.IsAlive;

        private void Hit(Vector2 point, float radius, BossPatternBullet source)
        {
            foreach (var p in _players)
                if (Active(p) && Vector2.Distance(point, p.transform.position) <= radius + 0.35f)
                    p.TakeDamage(source.Damage);
        }

        public void Pull()
        {
            if (!_well || !_well.gameObject.activeSelf) return;
            foreach (var p in _players)
            {
                if (!Active(p)) continue;
                Vector2 delta = _well.position - p.transform.position;
                if (delta.magnitude < 6f) p.AddExternalPullVelocity(delta.normalized * 3f);
            }
        }

        private IEnumerator GravityWell()
        {
            var orb = Spawn(_art.GravityWell, _origin);
            float travel = 0.75f / _art.GravityWell.SpeedMultiplier;
            for (float t = 0; t < travel + 3f; t += _dt)
            {
                if (!orb.gameObject.activeSelf) yield break;
                orb.position = Vector2.Lerp(_origin, _center, t / travel);
                if (t >= travel) _well = orb;
                orb.Rotate(0, 0, 220 * _dt);
                if (t > travel + 2.25f) orb.GetComponent<SpriteRenderer>().color = Color.Lerp(Color.white, Color.red, Mathf.PingPong(t * 8, 1));
                yield return null;
            }
            _well = null;
            if (!orb.gameObject.activeSelf) yield break;
            orb.gameObject.SetActive(false);
            Spawn(_art.GravityExplosion, _center);
            Hit(_center, _art.GravityExplosion.BlastRadius, _art.GravityExplosion);
            for (float t = 0; t < 0.2f; t += _dt) yield return null;
        }

        private IEnumerator AirStrike()
        {
            var marks = new List<Transform>();
            var rockets = new List<Transform>();
            foreach (var p in _players)
            {
                if (!Active(p)) continue;
                Vector2 point = p.transform.position;
                var mark = Spawn(_art.LockOnMarker, point);
                marks.Add(mark);
                rockets.Add(Spawn(_art.AirStrikeRocket, new Vector2(point.x, _center.y + _half.y)));
            }
            float flight = 0.7f / _art.AirStrikeRocket.SpeedMultiplier;
            for (float t = 0; t < 1.5f + flight + _dt; t += _dt)
            {
                for (int i = 0; i < marks.Count; i++)
                {
                    float progress = (t - 1.1f - i * 0.4f) / flight;
                    var rocket = rockets[i];
                    if (!rocket.gameObject.activeSelf) continue;
                    Vector2 point = marks[i].position;
                    marks[i].Rotate(0, 0, 180 * _dt);
                    rocket.position = Vector2.Lerp(new Vector2(point.x, _center.y + _half.y), point, progress);
                    if (progress > 0) Hit(rocket.position, _art.AirStrikeRocket.Diameter * 0.31f, _art.AirStrikeRocket);
                    if (progress >= 1)
                    {
                        Hit(point, _art.AirStrikeRocket.BlastRadius, _art.AirStrikeRocket);
                        rocket.gameObject.SetActive(false);
                        marks[i].gameObject.SetActive(false);
                    }
                }
                yield return null;
            }
        }

        private IEnumerator Shutter()
        {
            int count = Mathf.Max(6, Mathf.CeilToInt(_half.y * 2));
            float step = _half.y * 2 / count;
            var shots = new Transform[count];
            float side = _origin.x >= _center.x ? 1 : -1;
            for (int i = 0; i < count; i++)
            {
                bool weak = i < 3 || i >= count - 3;
                Vector2 pos = _center + new Vector2(side * _half.x, (i + 0.5f) * step - _half.y);
                shots[i] = Spawn(weak ? _art.ShutterWeak : _art.ShutterNormal, pos, step);
            }
            const float travelFraction = 0.8f;
            const float crossingSeconds = 3.6f;
            float duration = crossingSeconds * travelFraction / Mathf.Min(_art.ShutterNormal.SpeedMultiplier, _art.ShutterWeak.SpeedMultiplier);
            for (float t = 0; t < duration; t += _dt)
            {
                foreach (var shot in shots)
                {
                    if (!shot.gameObject.activeSelf) continue;
                    var bullet = shot.GetComponent<BossPatternBullet>();
                    float progress = t * bullet.SpeedMultiplier / crossingSeconds;
                    if (progress >= travelFraction)
                    {
                        shot.gameObject.SetActive(false);
                        continue;
                    }
                    shot.position = new Vector2(_center.x + side * _half.x * (1 - 2 * progress), shot.position.y);
                    Hit(shot.position, step * bullet.Diameter * 0.45f, bullet);
                }
                yield return null;
            }
        }

        private IEnumerator Mines()
        {
            var mines = new Transform[6];
            Vector2 start = _center - Vector2.right * 5;
            foreach (var p in _players)
                if (Active(p)) { start.y = p.transform.position.y; break; }
            for (int i = 0; i < mines.Length; i++)
                mines[i] = Spawn(_art.ChainMine, start + Vector2.right * (2 * i));

            for (int i = 0; i < mines.Length; i++)
            {
                var mine = mines[i];
                mine.GetComponent<SpriteRenderer>().sprite = _art.ChainMine.ArmedSprite;
                for (float t = 0; t < (i == 0 ? 1.6f : 0.32f); t += _dt)
                {
                    if (!mine.gameObject.activeSelf) yield break;
                    mine.Rotate(0, 0, 360 * _dt);
                    yield return null;
                }
                if (!mine.gameObject.activeSelf) yield break;
                mine.gameObject.SetActive(false);
                var flash = Spawn(_art.MineExplosion, mine.position);
                Hit(mine.position, _art.MineExplosion.BlastRadius, _art.MineExplosion);
                for (float t = 0; t < 0.1f; t += _dt) yield return null;
                flash.gameObject.SetActive(false);
            }
        }

        private IEnumerator Replay()
        {
            var paths = new List<Vector2>[_players.Length];
            var echoes = new Transform[paths.Length];
            for (int i = 0; i < paths.Length; i++) paths[i] = new List<Vector2>();
            float next = 0;
            for (float t = 0; t < 2; t += _dt)
            {
                while (next <= t)
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        if (!Active(_players[i])) continue;
                        Vector2 pos = _players[i].transform.position;
                        paths[i].Add(pos);
                        if (paths[i].Count % 3 == 1)
                            Spawn(_art.ReplayTrail, pos);
                    }
                    next += 0.05f;
                }
                yield return null;
            }
            float duration = 1.5f / _art.ReplayBullet.SpeedMultiplier;
            for (float t = 0; t < 0.4f + duration; t += _dt)
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    var path = paths[i];
                    if (path.Count == 0) continue;
                    if (!echoes[i]) echoes[i] = Spawn(_art.ReplayBullet, path[^1]);
                    float sample = Mathf.Clamp01((t - 0.4f) / duration) * (path.Count - 1);
                    int k = Mathf.FloorToInt(sample);
                    echoes[i].position = Vector2.Lerp(path[^(k + 1)], path[Mathf.Max(0, path.Count - 2 - k)], sample - k);
                    if (t >= 0.4f) Hit(echoes[i].position, _art.ReplayBullet.Diameter * 0.5f, _art.ReplayBullet);
                }
                yield return null;
            }
        }
    }
}
