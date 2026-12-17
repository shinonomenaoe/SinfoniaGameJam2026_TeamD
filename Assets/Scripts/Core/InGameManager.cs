using System;
using UnityEngine;

namespace GravityGame.Core
{
    /// <summary>
    /// シーン内のゲーム進行（ステート）を管理する。
    /// 1P・2P で共有するチームHPも管理し、0 になったらゲームオーバーにする。
    /// </summary>
    public class InGameManager : MonoBehaviour
    {
        // チーム共有HPの最大値の下限（0 以下だと始まった瞬間にゲームオーバーになるため）
        private const int MinTeamMaxHp = 1;

        /// <summary>シーンに1つだけあるこのマネージャー。無ければ null。</summary>
        public static InGameManager Instance { get; private set; }

        [Header("開始設定")]
        [Tooltip("シーン開始時のステート。テストですぐ遊びたいときは Chase にする。")]
        [SerializeField] private GameState _initialState = GameState.Chase;

        [Header("チーム共有HP")]
        [Tooltip("1P・2P で共有する最大HP。")]
        [SerializeField] private int _teamMaxHp = 6;

        /// <summary>今のステート。</summary>
        public GameState CurrentState { get; private set; }

        /// <summary>ステートが変わったときに呼ばれる。引数は（前のステート, 新しいステート）。</summary>
        public event Action<GameState, GameState> OnStateChanged;

        /// <summary>チーム共有の最大HP（1 以上）。</summary>
        public int TeamMaxHp => Mathf.Max(MinTeamMaxHp, _teamMaxHp);

        /// <summary>チーム共有の今のHP。</summary>
        public int TeamCurrentHp { get; private set; }

        /// <summary>チームのHPが残っているなら true。</summary>
        public bool IsTeamAlive => TeamCurrentHp > 0;

        /// <summary>チーム共有HPが変わったときに呼ばれる。引数は（今のHP, 最大HP）。</summary>
        public event Action<int, int> OnTeamHpChanged;

        /// <summary>チームがダメージを受けたときに呼ばれる。引数は（ダメージを受けたプレイヤー, ダメージ量）。</summary>
        public event Action<PlayerId, int> OnTeamDamaged;

        private void Awake()
        {
            // 2つ目のマネージャーは消す
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("InGameManager がシーンに2つあります。後から来た方を削除します。");
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // Awake で決めておくと、他のスクリプトの Start から正しいステートが読める
            CurrentState = _initialState;

            // チーム共有HPを満タンにする（プレイヤーの Start から正しい値が読めるように Awake で決める）
            TeamCurrentHp = TeamMaxHp;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// ステートを変更し、OnStateChanged を発火する。同じステートなら何もしない。
        /// </summary>
        public void ChangeState(GameState nextState)
        {
            if (CurrentState == nextState)
            {
                return;
            }

            GameState previousState = CurrentState;
            CurrentState = nextState;
            OnStateChanged?.Invoke(previousState, nextState);
        }

        /// <summary>追跡パートを始める。</summary>
        public void StartChase()
        {
            ChangeState(GameState.Chase);
        }

        /// <summary>ボス戦を始める。</summary>
        public void StartBossBattle()
        {
            ChangeState(GameState.Boss);
        }

        /// <summary>ボスを倒したときに呼ぶ。クリアになる。</summary>
        public void NotifyBossDefeated()
        {
            if (IsPlaying())
            {
                ChangeState(GameState.Clear);
            }
        }

        /// <summary>
        /// チーム共有HPを減らす。0 になったらゲームオーバーにする。
        /// 無敵時間はプレイヤーごとに PlayerController 側で管理する。
        /// </summary>
        /// <param name="amount">ダメージ量。</param>
        /// <param name="damagedPlayer">ダメージを受けたプレイヤー。</param>
        /// <returns>HP を減らしたら true。もう 0 のときや、ダメージ量が 0 以下のときは false。</returns>
        public bool DamageTeam(int amount, PlayerId damagedPlayer)
        {
            if (!IsTeamAlive || amount <= 0)
            {
                return false;
            }

            TeamCurrentHp = Mathf.Max(0, TeamCurrentHp - amount);
            OnTeamHpChanged?.Invoke(TeamCurrentHp, TeamMaxHp);
            OnTeamDamaged?.Invoke(damagedPlayer, amount);

            if (TeamCurrentHp <= 0 && IsPlaying())
            {
                ChangeState(GameState.GameOver);
            }
            return true;
        }

        /// <summary>今がプレイ中（追跡パートかボス戦）なら true。</summary>
        public bool IsPlaying()
        {
            return CurrentState == GameState.Chase || CurrentState == GameState.Boss;
        }
    }
}
