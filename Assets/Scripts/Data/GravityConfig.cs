using UnityEngine;

namespace GravityGame.Data
{
    /// <summary>
    /// 重力まわりの調整値。Project ウィンドウの右クリック → Create → GravityGame から作れる。
    /// </summary>
    [CreateAssetMenu(fileName = "GravityConfig", menuName = "GravityGame/Gravity Config")]
    public class GravityConfig : ScriptableObject
    {
        [Header("重力")]
        [Tooltip("重力の強さ。小さいほどふわふわ（宇宙船の低重力）。")]
        public float gravityStrength = 12f;

        [Tooltip("落下（上昇）スピードの上限。")]
        public float maxFallSpeed = 14f;

        [Header("重力反転")]
        [Tooltip("重力反転してから次に反転できるまでの秒数。")]
        public float flipCooldown = 1.0f;

        [Tooltip("反転した瞬間に、床・天井からスッと離れるための初速。")]
        public float flipImpulse = 2.0f;
    }
}
