using UnityEngine;

namespace GravityGame.Data
{
    /// <summary>
    /// 雑魚敵の調整値（体力・移動・接触ダメージ・圧殺演出）。
    /// </summary>
    [CreateAssetMenu(fileName = "EnemyConfig", menuName = "GravityGame/Enemy Config")]
    public class EnemyConfig : ScriptableObject
    {
        [Header("体力")]
        [Tooltip("最大HP。")]
        public int maxHp = 3;

        [Header("移動")]
        [Tooltip("左右の移動スピード。")]
        public float moveSpeed = 2.5f;

        [Tooltip("敵にかかる重力の倍率。1 で普通。")]
        public float gravityMultiplier = 1.0f;

        [Tooltip("スタート地点から左右に何メートルまで歩くか。0 以下なら距離の制限なし（壁に当たるまで歩く）。")]
        public float patrolDistance = 4.0f;

        [Tooltip("前方の壁を探す距離（体の端からの距離）。")]
        public float wallCheckDistance = 0.6f;

        [Header("接触攻撃")]
        [Tooltip("プレイヤーに触れたときに与えるダメージ。")]
        public int contactDamage = 1;

        [Tooltip("プレイヤーに触れたときに押し返す速さ。")]
        public float contactKnockback = 6.0f;

        [Header("圧殺されたときの演出")]
        [Tooltip("押し潰されたときに吹き飛ぶスピード。")]
        public float crushFlySpeed = 14.0f;

        [Tooltip("押し潰されて吹き飛ぶときの回転スピード（度/秒）。")]
        public float crushSpinSpeed = 720.0f;

        [Tooltip("押し潰されて吹き飛んでから消えるまでの秒数。")]
        public float crushDestroyDelay = 0.6f;
    }
}
