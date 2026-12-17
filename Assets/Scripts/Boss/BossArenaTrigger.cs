using System;
using GravityGame.Player;
using UnityEngine;

namespace GravityGame.Boss
{
    /// <summary>
    /// ボス部屋の入口に置くトリガー。プレイヤーが入ったら一度だけボス戦を始める。
    /// Collider2D は「Is Trigger」として使う（Awake で自動的にオンにする）。
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class BossArenaTrigger : MonoBehaviour
    {
        [Header("参照")]
        [Tooltip("ボス戦を始めるボス。未設定ならシーン内から自動で探す。")]
        [SerializeField] private BossController _bossController;

        /// <summary>プレイヤーがボス部屋に入ってボス戦が始まったときに呼ばれる（一度だけ）。</summary>
        public event Action OnArenaEntered;

        /// <summary>もうボス戦を始めたなら true。</summary>
        public bool HasTriggered { get; private set; }

        private Collider2D _areaCollider;
        private PlayerController[] _players;

        [SerializeField, Min(0f)] private float _arenaInvincibilitySeconds = 1f;

        private void Awake()
        {
            _areaCollider = GetComponent<Collider2D>();
            _areaCollider.isTrigger = true;
        }

        private void Start()
        {
            if (_bossController == null)
            {
                _bossController = FindFirstObjectByType<BossController>();
                if (_bossController == null)
                {
                    Debug.LogWarning($"{name}: BossController が見つかりません。ボス戦を始められません。");
                }
            }

            _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            CheckEnter(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            CheckEnter(other);
        }

        /// <summary>入ってきたのがプレイヤーなら、条件を満たしているか調べてボス戦を始める。</summary>
        private void CheckEnter(Collider2D other)
        {
            if (HasTriggered)
            {
                return;
            }

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || !player.IsAlive)
            {
                return;
            }

            if (_bossController == null || !_bossController.IsAlive || !AreBothPlayersInside())
            {
                return;
            }

            HasTriggered = true;
            foreach (PlayerController participant in _players)
            {
                if (participant != null && participant.isActiveAndEnabled &&
                    participant.gameObject.scene == gameObject.scene)
                    participant.GrantInvincibility(_arenaInvincibilitySeconds);
            }

            if (_bossController.CurrentPhase == BossPhase.Battle)
            {
                OnArenaEntered?.Invoke();
                return;
            }
            _bossController.OnPhaseChanged += HandleBattleStarted;
            _bossController.EnterBattlePhase();
        }

        private void OnDestroy()
        {
            if (_bossController != null) _bossController.OnPhaseChanged -= HandleBattleStarted;
        }

        private void HandleBattleStarted(BossPhase previous, BossPhase current)
        {
            if (current != BossPhase.Battle) return;
            _bossController.OnPhaseChanged -= HandleBattleStarted;
            foreach (PlayerController player in _players)
            {
                if (player != null && player.isActiveAndEnabled && player.gameObject.scene == gameObject.scene)
                    player.GrantInvincibility(_arenaInvincibilitySeconds);
            }
            OnArenaEntered?.Invoke();
        }

        private bool AreBothPlayersInside()
        {
            if (_players.Length < 2 || System.Array.Exists(_players, player => player == null))
            {
                _players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            }

            int inside = 0;
            foreach (PlayerController player in _players)
            {
                if (player.gameObject.scene == gameObject.scene && player.isActiveAndEnabled &&
                    player.IsAlive && _areaCollider.OverlapPoint(player.transform.position))
                {
                    inside++;
                }
            }
            return inside >= 2;
        }
    }
}
