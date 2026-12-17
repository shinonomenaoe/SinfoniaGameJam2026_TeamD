using System;
using GravityGame.Core;
using UnityEngine;

namespace GravityGame.UI
{
    /// <summary>
    /// HUD に表示するデータを持つクラス（MVP の Model）。MonoBehaviour ではない普通の C# クラス。
    /// 値は Set～ メソッドで更新し、値が変わったときだけ On～Changed イベントで知らせる。
    /// </summary>
    public class HudModel
    {
        // 小数の値が「変わった」とみなす最小の差
        private const float FloatTolerance = 0.001f;

        // =====================================================================
        // チーム共有の HP
        // =====================================================================

        /// <summary>チーム共有の今の HP。</summary>
        public int TeamHp { get; private set; }

        /// <summary>チーム共有の最大 HP。</summary>
        public int TeamMaxHp { get; private set; }

        /// <summary>チーム共有の HP の割合（0〜1）。</summary>
        public float TeamHpNormalized => ToNormalized(TeamHp, TeamMaxHp);

        /// <summary>チーム共有の HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnTeamHpChanged;

        // =====================================================================
        // 重力
        // =====================================================================

        /// <summary>今の重力の向き。</summary>
        public GravityDirection CurrentGravity { get; private set; } = GravityDirection.Down;

        /// <summary>重力反転のクールタイムの残り割合（1 = 反転した直後、0 = 反転できる）。</summary>
        public float GravityCooldownNormalized { get; private set; }

        /// <summary>1P が今「上へ反転」できるなら true。</summary>
        public bool CanFlipUp { get; private set; }

        /// <summary>2P が今「下へ反転」できるなら true。</summary>
        public bool CanFlipDown { get; private set; }

        /// <summary>重力の状態が変わったときに呼ばれる。引数は（向き, クールタイム割合, 上へ反転できるか, 下へ反転できるか）。</summary>
        public event Action<GravityDirection, float, bool, bool> OnGravityStateChanged;

        // =====================================================================
        // ボスの HP
        // =====================================================================

        /// <summary>ボスの今の HP。</summary>
        public int BossHp { get; private set; }

        /// <summary>ボスの最大 HP。</summary>
        public int BossMaxHp { get; private set; }

        /// <summary>ボスの HP の割合（0〜1）。</summary>
        public float BossHpNormalized => ToNormalized(BossHp, BossMaxHp);

        /// <summary>ボスの HP バーを表示するなら true（ボス戦中だけ表示する）。</summary>
        public bool IsBossHpVisible { get; private set; }

        /// <summary>ボスの HP か表示状態が変わったときに呼ばれる。引数は（今の HP, 最大 HP, 表示するか）。</summary>
        public event Action<int, int, bool> OnBossHpChanged;

        // =====================================================================
        // ゲームステート
        // =====================================================================

        /// <summary>今のゲームステート。</summary>
        public GameState CurrentGameState { get; private set; } = GameState.Title;

        /// <summary>ゲームステートが変わったときに呼ばれる。引数は新しいステート。</summary>
        public event Action<GameState> OnGameStateChanged;

        // =====================================================================
        // 更新メソッド（値が変わったときだけイベントを発火する）
        // =====================================================================

        /// <summary>チーム共有の HP を更新する。</summary>
        public void SetTeamHp(int hp, int maxHp)
        {
            if (TeamHp == hp && TeamMaxHp == maxHp)
            {
                return;
            }

            TeamHp = hp;
            TeamMaxHp = maxHp;
            OnTeamHpChanged?.Invoke(TeamHp, TeamMaxHp);
        }

        /// <summary>重力の状態を更新する。</summary>
        public void SetGravityState(GravityDirection direction, float cooldownNormalized, bool canFlipUp, bool canFlipDown)
        {
            bool isSame = CurrentGravity == direction
                && Mathf.Abs(GravityCooldownNormalized - cooldownNormalized) < FloatTolerance
                && CanFlipUp == canFlipUp
                && CanFlipDown == canFlipDown;
            if (isSame)
            {
                return;
            }

            CurrentGravity = direction;
            GravityCooldownNormalized = cooldownNormalized;
            CanFlipUp = canFlipUp;
            CanFlipDown = canFlipDown;
            OnGravityStateChanged?.Invoke(CurrentGravity, GravityCooldownNormalized, CanFlipUp, CanFlipDown);
        }

        /// <summary>ボスの HP と表示状態を更新する。</summary>
        public void SetBossHp(int hp, int maxHp, bool isVisible)
        {
            if (BossHp == hp && BossMaxHp == maxHp && IsBossHpVisible == isVisible)
            {
                return;
            }

            BossHp = hp;
            BossMaxHp = maxHp;
            IsBossHpVisible = isVisible;
            OnBossHpChanged?.Invoke(BossHp, BossMaxHp, IsBossHpVisible);
        }

        /// <summary>ゲームステートを更新する。</summary>
        public void SetGameState(GameState state)
        {
            if (CurrentGameState == state)
            {
                return;
            }

            CurrentGameState = state;
            OnGameStateChanged?.Invoke(CurrentGameState);
        }

        /// <summary>
        /// 値が変わっていなくても、全部のイベントを発火する（画面を最初に合わせるときに使う）。
        /// </summary>
        public void NotifyAll()
        {
            OnTeamHpChanged?.Invoke(TeamHp, TeamMaxHp);
            OnGravityStateChanged?.Invoke(CurrentGravity, GravityCooldownNormalized, CanFlipUp, CanFlipDown);
            OnBossHpChanged?.Invoke(BossHp, BossMaxHp, IsBossHpVisible);
            OnGameStateChanged?.Invoke(CurrentGameState);
        }

        /// <summary>HP を 0〜1 の割合にする。最大 HP が 0 以下なら 0。</summary>
        private static float ToNormalized(int hp, int maxHp)
        {
            if (maxHp <= 0)
            {
                return 0f;
            }
            return Mathf.Clamp01((float)hp / maxHp);
        }
    }
}
