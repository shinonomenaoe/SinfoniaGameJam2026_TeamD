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
        // 1P の HP
        // =====================================================================

        /// <summary>1P の今の HP。</summary>
        public int Player1Hp { get; private set; }

        /// <summary>1P の最大 HP。</summary>
        public int Player1MaxHp { get; private set; }

        /// <summary>1P の HP の割合（0〜1）。</summary>
        public float Player1HpNormalized => ToNormalized(Player1Hp, Player1MaxHp);

        /// <summary>1P の HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnPlayer1HpChanged;

        // =====================================================================
        // 2P の HP
        // =====================================================================

        /// <summary>2P の今の HP。</summary>
        public int Player2Hp { get; private set; }

        /// <summary>2P の最大 HP。</summary>
        public int Player2MaxHp { get; private set; }

        /// <summary>2P の HP の割合（0〜1）。</summary>
        public float Player2HpNormalized => ToNormalized(Player2Hp, Player2MaxHp);

        /// <summary>2P の HP が変わったときに呼ばれる。引数は（今の HP, 最大 HP）。</summary>
        public event Action<int, int> OnPlayer2HpChanged;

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
        // ボスの見失い警告
        // =====================================================================

        /// <summary>見失いゲージの進み具合（0〜1）。</summary>
        public float BossLostProgress { get; private set; }

        /// <summary>見失い警告中なら true。</summary>
        public bool IsBossLostWarning { get; private set; }

        /// <summary>見失い警告が変わったときに呼ばれる。引数は（ゲージ 0〜1, 警告中か）。</summary>
        public event Action<float, bool> OnBossLostWarningChanged;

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

        /// <summary>1P の HP を更新する。</summary>
        public void SetPlayer1Hp(int hp, int maxHp)
        {
            if (Player1Hp == hp && Player1MaxHp == maxHp)
            {
                return;
            }

            Player1Hp = hp;
            Player1MaxHp = maxHp;
            OnPlayer1HpChanged?.Invoke(Player1Hp, Player1MaxHp);
        }

        /// <summary>2P の HP を更新する。</summary>
        public void SetPlayer2Hp(int hp, int maxHp)
        {
            if (Player2Hp == hp && Player2MaxHp == maxHp)
            {
                return;
            }

            Player2Hp = hp;
            Player2MaxHp = maxHp;
            OnPlayer2HpChanged?.Invoke(Player2Hp, Player2MaxHp);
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

        /// <summary>ボスの見失い警告を更新する。</summary>
        public void SetBossLostWarning(float progress, bool isWarning)
        {
            if (Mathf.Abs(BossLostProgress - progress) < FloatTolerance && IsBossLostWarning == isWarning)
            {
                return;
            }

            BossLostProgress = progress;
            IsBossLostWarning = isWarning;
            OnBossLostWarningChanged?.Invoke(BossLostProgress, IsBossLostWarning);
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
            OnPlayer1HpChanged?.Invoke(Player1Hp, Player1MaxHp);
            OnPlayer2HpChanged?.Invoke(Player2Hp, Player2MaxHp);
            OnGravityStateChanged?.Invoke(CurrentGravity, GravityCooldownNormalized, CanFlipUp, CanFlipDown);
            OnBossHpChanged?.Invoke(BossHp, BossMaxHp, IsBossHpVisible);
            OnBossLostWarningChanged?.Invoke(BossLostProgress, IsBossLostWarning);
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
