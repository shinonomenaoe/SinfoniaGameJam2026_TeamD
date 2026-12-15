using UnityEngine;

namespace GravityGame.Data
{
    /// <summary>
    /// プレイヤーの調整値（移動・体力・射撃）。
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerConfig", menuName = "GravityGame/Player Config")]
    public class PlayerConfig : ScriptableObject
    {
        [Header("移動")]
        [Tooltip("左右の移動スピード。")]
        public float moveSpeed = 7.0f;

        [Tooltip("空中での操作の効きやすさ（0〜1）。1 で地上と同じ。")]
        [Range(0f, 1f)]
        public float airControlRate = 0.85f;

        [Tooltip("ジャンプの初速。")]
        public float jumpForce = 9.5f;

        [Tooltip("足元から何メートル下まで地面を探すか。")]
        public float groundCheckDistance = 0.15f;

        [Header("体力")]
        [Tooltip("最大HP。")]
        public int maxHp = 5;

        [Tooltip("ダメージを受けた後の無敵時間（秒）。")]
        public float invincibleDuration = 1.0f;

        [Header("通常射撃")]
        [Tooltip("通常弾を撃てる間隔（秒）。")]
        public float normalFireInterval = 0.25f;

        [Tooltip("通常弾のスピード。")]
        public float normalBulletSpeed = 16.0f;

        [Tooltip("通常弾のダメージ。")]
        public int normalDamage = 1;

        [Header("溜め射撃")]
        [Tooltip("溜め弾になるまでボタンを押し続ける秒数。")]
        public float chargeRequiredTime = 0.8f;

        [Tooltip("溜め弾のスピード。")]
        public float chargeBulletSpeed = 20.0f;

        [Tooltip("溜め弾のダメージ。")]
        public int chargeDamage = 4;

        [Tooltip("溜め弾の大きさの倍率。")]
        public float chargeBulletScale = 1.8f;
    }
}
