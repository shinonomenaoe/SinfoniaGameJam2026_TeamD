using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// 狙ったプレイヤーのほうへ、少しずつ曲がって追いかけるボスの弾（追尾弾）。
    /// 追いかけるのは撃たれてから「追尾する時間」の間だけ。それを過ぎると、そのときの向きでまっすぐ飛ぶ。
    /// 一瞬で向きを変えると避けられないので、1秒に曲がれる角度に上限をつけている。
    /// 「重力の影響を受ける」の設定は、この弾では使わない。
    /// </summary>
    public class HomingBossBullet : MultiShotBossBulletBase
    {
        [Header("追尾")]
        [Tooltip("撃たれてから何秒間、プレイヤーを追いかけるか。")]
        [SerializeField] private float _homingDuration = 2.0f;

        [Tooltip("1秒間に曲がれる最大の角度（度）。大きいほどよく曲がって避けにくい。")]
        [SerializeField] private float _turnSpeedDegrees = 90f;

        // 今飛んでいる向き（親クラスの MoveDirection は途中で変えられないので、自分で持つ）
        private Vector2 _currentDirection;

        protected override void OnFired()
        {
            // 同時に何発も出す処理（親クラス）を先に行う
            base.OnFired();

            // 最初は撃たれた向きで飛ぶ
            _currentDirection = MoveDirection;
        }

        /// <summary>
        /// 追尾する時間の間は、プレイヤーのほうへ少しずつ向きを変えてから進む。
        /// </summary>
        /// <param name="deltaTime">前のフレームからの経過時間（秒）。</param>
        protected override void UpdateMovement(float deltaTime)
        {
            bool isHoming = ElapsedTime < _homingDuration && TargetPlayer != null;
            if (isHoming)
            {
                // 今の向きの角度と、プレイヤーがいる方向の角度（度）
                Vector2 toTarget = (Vector2)TargetPlayer.position - Rigidbody.position;
                float currentAngle = Mathf.Atan2(_currentDirection.y, _currentDirection.x) * Mathf.Rad2Deg;
                float targetAngle = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg;

                // 1フレームで曲がれる角度だけ、プレイヤーのほうへ近づける
                float maxTurn = _turnSpeedDegrees * deltaTime;
                float newAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, maxTurn);

                // 角度を向き（長さ 1 のベクトル）に戻す
                float newAngleRadians = newAngle * Mathf.Deg2Rad;
                _currentDirection = new Vector2(Mathf.Cos(newAngleRadians), Mathf.Sin(newAngleRadians));
            }

            Rigidbody.linearVelocity = _currentDirection * Speed;

            // 見た目も飛んでいる向きに合わせる
            RotateToDirection(_currentDirection);
        }
    }
}
