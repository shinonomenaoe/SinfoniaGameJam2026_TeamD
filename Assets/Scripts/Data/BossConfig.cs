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
        public int maxHp = 60;

        [Header("追跡パート")]
        [Tooltip("逃げるときの移動スピード。")]
        public float chaseMoveSpeed = 4.5f;

        [Tooltip("ボスが画面から消えてから、見失った（ゲームオーバー）になるまでの秒数。")]
        public float bossLostTimeout = 6.0f;

        [Header("攻撃")]
        [Tooltip("敵や瓦礫を生み出す間隔（秒）。")]
        public float spawnInterval = 3.5f;

        [Tooltip("攻撃する間隔（秒）。")]
        public float attackInterval = 2.5f;
    }
}
