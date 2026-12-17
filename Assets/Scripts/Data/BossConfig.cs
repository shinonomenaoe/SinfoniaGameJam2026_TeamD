using UnityEngine;

namespace GravityGame.Data
{
    /// <summary>
    /// ボスの調整値。
    /// </summary>
    [CreateAssetMenu(fileName = "BossConfig", menuName = "GravityGame/Boss Config")]
    public class BossConfig : ScriptableObject
    {
        [Header("体力")]
        [Tooltip("ボスの最大HP。")]
        [SerializeField] private int _maxHp = 60;

        [Header("追跡パート")]
        [Tooltip("逃げるときの移動スピード。")]
        [SerializeField] private float _chaseMoveSpeed = 4.5f;

        // PrefabCatalogBuilder ??????????????????
        [SerializeField, HideInInspector] private float _bossLostTimeout;

        [SerializeField, Min(0f)] private float _escapeDistance = 7f;
        [SerializeField, Min(0f)] private float _edgeInset = 1.5f;

        public float EscapeDistance => _escapeDistance;
        public float EdgeInset => _edgeInset;

        [Header("攻撃")]
        [Tooltip("敵や瓦礫を生み出す間隔（秒）。")]
        [SerializeField] private float _spawnInterval = 3.5f;

        [Tooltip("攻撃する間隔（秒）。")]
        [SerializeField] private float _attackInterval = 2.5f;

        /// <summary>ボスの最大HP。</summary>
        public int MaxHp => _maxHp;

        /// <summary>逃げるときの移動スピード。</summary>
        public float ChaseMoveSpeed => _chaseMoveSpeed;

        [SerializeField] private AnimationCurve _distanceMultiplier = new AnimationCurve(
            new Keyframe(5f, 1.5f), new Keyframe(10f, 1f),
            new Keyframe(15f, 0.6f), new Keyframe(20f, 0.3f));

        public float GetChaseSpeed(float lead) =>
            _chaseMoveSpeed * Mathf.Max(0f, _distanceMultiplier.Evaluate(lead));


        /// <summary>敵や瓦礫を生み出す間隔（秒）。</summary>
        public float SpawnInterval => _spawnInterval;

        /// <summary>攻撃する間隔（秒）。</summary>
        public float AttackInterval => _attackInterval;
    }
}
