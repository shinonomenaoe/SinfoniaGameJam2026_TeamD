using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// 最初はゆっくり飛び、だんだん速くなるボスの弾（加速弾）。
    /// 撃たれた瞬間のスピードは「基本」の Speed。そこから毎秒「加速度」ずつ速くなり、「最高スピード」で止まる。
    /// 「重力の影響を受ける」の設定は、この弾では使わない（まっすぐ加速するだけ）。
    /// </summary>
    public class AcceleratingBossBullet : MultiShotBossBulletBase
    {
        [Header("加速")]
        [Tooltip("1秒ごとに増えるスピード。")]
        [SerializeField] private float _acceleration = 10f;

        [Tooltip("これ以上は速くならない、最高スピード。")]
        [SerializeField] private float _maxSpeed = 18f;

        /// <summary>
        /// 撃たれてからの時間に合わせてスピードを上げて飛ぶ。
        /// </summary>
        /// <param name="deltaTime">前のフレームからの経過時間（秒）。</param>
        protected override void UpdateMovement(float deltaTime)
        {
            // 今のスピード ＝ 最初のスピード ＋ 加速度 × 経過時間（ただし最高スピードまで）
            float currentSpeed = Mathf.Min(Speed + _acceleration * ElapsedTime, _maxSpeed);
            Rigidbody.linearVelocity = MoveDirection * currentSpeed;
        }
    }
}
