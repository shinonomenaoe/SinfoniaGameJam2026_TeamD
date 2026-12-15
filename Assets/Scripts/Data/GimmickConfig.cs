using UnityEngine;

namespace GravityGame.Data
{
    /// <summary>
    /// 重力で動くギミック（箱・瓦礫・崩れる壁）の調整値。
    /// </summary>
    [CreateAssetMenu(fileName = "GimmickConfig", menuName = "GravityGame/Gimmick Config")]
    public class GimmickConfig : ScriptableObject
    {
        [Header("重力")]
        [Tooltip("ギミックにかかる重力の倍率。1 より大きいとプレイヤーより速く落ちる。")]
        public float gravityMultiplier = 1.25f;

        [Header("圧殺")]
        [Tooltip("このスピード以上でぶつかったら、相手を押し潰す。")]
        public float crushMinSpeed = 4.5f;

        [Tooltip("押し潰したときのダメージ。")]
        public int crushDamage = 999;

        [Tooltip("押し潰したときに相手を吹き飛ばす速さ。")]
        public float crushKnockback = 8.0f;

        [Header("崩れる壁")]
        [Tooltip("崩れる壁が崩れるまでに耐えられるダメージ。")]
        public int breakableWallMaxHp = 3;

        [Header("瓦礫")]
        [Tooltip("瓦礫が自動で消えるまでの秒数。")]
        public float debrisLifeTime = 12.0f;
    }
}
