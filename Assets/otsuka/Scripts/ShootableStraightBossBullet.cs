namespace GravityGame.Boss
{
    /// <summary>
    /// まっすぐ飛ぶ、撃ち落とせるボスの弾。
    /// 共有の StraightBossBullet と同じ動きに、MultiShotBossBulletBase の
    /// 「同時に何発も出す」「プレイヤーの弾を決まった回数当てると消える」を足したもの。
    /// </summary>
    public class ShootableStraightBossBullet : MultiShotBossBulletBase
    {
        // まっすぐ飛ぶだけなので、何も書かなくてよい。
        // 動きは BossBulletBase の UpdateMovement（向き × スピード）、
        // 何発も出す・撃ち落とせる機能は MultiShotBossBulletBase がやってくれる。
    }
}
