using System;
using System.Collections.Generic;
using UnityEngine;

namespace GravityGame.Core
{
    /// <summary>
    /// シーン内のゲーム進行（ステート）を管理する。
    /// プレイヤーの生存も見張り、全員倒れたらゲームオーバーにする。
    /// </summary>
    public class InGameManager : MonoBehaviour
    {
        /// <summary>シーンに1つだけあるこのマネージャー。無ければ null。</summary>
        public static InGameManager Instance { get; private set; }

        [Header("開始設定")]
        [Tooltip("シーン開始時のステート。テストですぐ遊びたいときは Chase にする。")]
        [SerializeField] private GameState initialState = GameState.Chase;

        /// <summary>今のステート。</summary>
        public GameState CurrentState { get; private set; }

        /// <summary>ステートが変わったときに呼ばれる。引数は（前のステート, 新しいステート）。</summary>
        public event Action<GameState, GameState> OnStateChanged;

        // 登録中のプレイヤーと、そのうち倒れたプレイヤー
        private readonly List<PlayerId> registeredPlayers = new List<PlayerId>();
        private readonly List<PlayerId> defeatedPlayers = new List<PlayerId>();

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
            CurrentState = initialState;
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

        /// <summary>ボスを見失った（逃げられた）ときに呼ぶ。ゲームオーバーになる。</summary>
        public void NotifyBossLost()
        {
            if (IsPlaying())
            {
                ChangeState(GameState.GameOver);
            }
        }

        /// <summary>プレイヤーを生存監視の対象に登録する。</summary>
        public void RegisterPlayer(PlayerId id)
        {
            if (!registeredPlayers.Contains(id))
            {
                registeredPlayers.Add(id);
            }
        }

        /// <summary>プレイヤーを生存監視の対象から外す。</summary>
        public void UnregisterPlayer(PlayerId id)
        {
            registeredPlayers.Remove(id);
            defeatedPlayers.Remove(id);
        }

        /// <summary>
        /// プレイヤーが倒れたときに呼ぶ。
        /// 登録中のプレイヤー全員が倒れていたらゲームオーバーにする（1人だけのテストでも動く）。
        /// </summary>
        public void NotifyPlayerDefeated(PlayerId id)
        {
            if (!defeatedPlayers.Contains(id))
            {
                defeatedPlayers.Add(id);
            }

            if (!IsPlaying())
            {
                return;
            }

            // 登録中のプレイヤーが全員倒れているか調べる
            bool allDefeated = registeredPlayers.Count > 0;
            foreach (PlayerId player in registeredPlayers)
            {
                if (!defeatedPlayers.Contains(player))
                {
                    allDefeated = false;
                    break;
                }
            }

            if (allDefeated)
            {
                ChangeState(GameState.GameOver);
            }
        }

        /// <summary>今がプレイ中（追跡パートかボス戦）なら true。</summary>
        public bool IsPlaying()
        {
            return CurrentState == GameState.Chase || CurrentState == GameState.Boss;
        }
    }
}
