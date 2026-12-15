using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Gravity;
using GravityGame.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityGame.UI
{
    /// <summary>
    /// HUD の Presenter（MVP の P）。
    /// ゲーム内のイベント（プレイヤー・重力・ボス・ステート）を受け取って HudModel を更新し、
    /// HudModel の変化を UI（Slider / Image / TMP_Text / GameObject）に反映する。
    /// UI パーツはどれも任意。未設定のパーツは更新をスキップする。
    /// </summary>
    public class HudPresenter : MonoBehaviour
    {
        [Header("シーン内の参照（未設定なら自動で探す）")]
        [Tooltip("1P のプレイヤー。")]
        [SerializeField] private PlayerController player1;

        [Tooltip("2P のプレイヤー。")]
        [SerializeField] private PlayerController player2;

        [Tooltip("ボス。")]
        [SerializeField] private BossController bossController;

        [Header("1P の HP")]
        [Tooltip("1P の HP バー。")]
        [SerializeField] private Slider player1HpSlider;

        [Tooltip("1P の HP の文字（例：3 / 5）。")]
        [SerializeField] private TMP_Text player1HpText;

        [Header("2P の HP")]
        [Tooltip("2P の HP バー。")]
        [SerializeField] private Slider player2HpSlider;

        [Tooltip("2P の HP の文字（例：3 / 5）。")]
        [SerializeField] private TMP_Text player2HpText;

        [Header("重力")]
        [Tooltip("重力反転のクールタイムゲージ（Slider 版）。反転できるとき 1（満タン）になる。")]
        [SerializeField] private Slider gravityCooldownSlider;

        [Tooltip("重力反転のクールタイムゲージ（Image の fillAmount 版）。反転できるとき 1（満タン）になる。")]
        [SerializeField] private Image gravityCooldownFillImage;

        [Tooltip("今の重力の向きを表示する文字。")]
        [SerializeField] private TMP_Text gravityDirectionText;

        [Tooltip("1P の「上へ反転できる」マーク。色が変わる。")]
        [SerializeField] private Image flipUpIndicator;

        [Tooltip("2P の「下へ反転できる」マーク。色が変わる。")]
        [SerializeField] private Image flipDownIndicator;

        [Tooltip("1P が反転できるときだけ表示するオブジェクト（例：「↑OK」の文字）。")]
        [SerializeField] private GameObject flipUpReadyObject;

        [Tooltip("2P が反転できるときだけ表示するオブジェクト（例：「↓OK」の文字）。")]
        [SerializeField] private GameObject flipDownReadyObject;

        [Tooltip("反転できるときのマークの色。")]
        [SerializeField] private Color readyColor = new Color(0.3f, 1f, 0.4f, 1f);

        [Tooltip("反転できないときのマークの色。")]
        [SerializeField] private Color notReadyColor = new Color(0.4f, 0.4f, 0.4f, 0.6f);

        [Header("ボスの HP")]
        [Tooltip("ボスの HP バー全体（ボス戦中だけ表示する）。")]
        [SerializeField] private GameObject bossHpRoot;

        [Tooltip("ボスの HP バー。")]
        [SerializeField] private Slider bossHpSlider;

        [Tooltip("ボスの HP の文字。")]
        [SerializeField] private TMP_Text bossHpText;

        [Header("ボスの見失い警告")]
        [Tooltip("「ボスを見失いそう！」の警告パネル（画面外にいる間だけ表示する）。")]
        [SerializeField] private GameObject bossLostWarningPanel;

        [Tooltip("見失いゲージ（Slider 版）。1 で見失い。")]
        [SerializeField] private Slider bossLostSlider;

        [Tooltip("見失いゲージ（Image の fillAmount 版）。1 で見失い。")]
        [SerializeField] private Image bossLostFillImage;

        /// <summary>HUD のデータ（Model）。</summary>
        public HudModel Model { get; private set; }

        // 購読したときの相手を覚えておき、解除するときに同じ相手から外す
        private InGameManager subscribedManager;
        private bool isSubscribed;
        private bool hasStarted;

        private void Awake()
        {
            Model = new HudModel();
        }

        private void OnEnable()
        {
            // 初回は Start で購読する（ほかのスクリプトの Awake が終わってから参照を探すため）
            if (hasStarted)
            {
                SubscribeAll();
                SyncFromScene();
            }
        }

        private void Start()
        {
            FindMissingReferences();
            SubscribeAll();
            hasStarted = true;

            SyncFromScene();
            Model.NotifyAll(); // 値が変わっていなくても、画面を一度合わせる
        }

        private void OnDisable()
        {
            UnsubscribeAll();
        }

        private void Update()
        {
            // 重力のクールタイムは毎フレーム変わるので、イベントではなく毎フレーム読む
            GravityController gravity = GravityController.Instance;
            if (gravity != null)
            {
                Model.SetGravityState(gravity.CurrentDirection, gravity.CooldownNormalized, gravity.CanFlipUp, gravity.CanFlipDown);
            }
        }

        // =====================================================================
        // 参照の準備と購読
        // =====================================================================

        /// <summary>Inspector で未設定の参照を、シーン内から探す。</summary>
        private void FindMissingReferences()
        {
            if (player1 == null || player2 == null)
            {
                PlayerController[] found = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
                foreach (PlayerController player in found)
                {
                    if (player1 == null && player.PlayerId == PlayerId.Player1)
                    {
                        player1 = player;
                    }
                    else if (player2 == null && player.PlayerId == PlayerId.Player2)
                    {
                        player2 = player;
                    }
                }
            }

            if (bossController == null)
            {
                bossController = FindFirstObjectByType<BossController>();
            }
        }

        /// <summary>すべてのイベントを購読する（二重に購読しないようにフラグで管理）。</summary>
        private void SubscribeAll()
        {
            if (isSubscribed)
            {
                return;
            }
            isSubscribed = true;

            // Model → UI
            Model.OnPlayer1HpChanged += RefreshPlayer1Hp;
            Model.OnPlayer2HpChanged += RefreshPlayer2Hp;
            Model.OnGravityStateChanged += RefreshGravity;
            Model.OnBossHpChanged += RefreshBossHp;
            Model.OnBossLostWarningChanged += RefreshBossLostWarning;

            // ゲーム → Model
            if (player1 != null)
            {
                player1.OnHpChanged += HandlePlayer1HpChanged;
            }
            if (player2 != null)
            {
                player2.OnHpChanged += HandlePlayer2HpChanged;
            }
            if (bossController != null)
            {
                bossController.OnHpChanged += HandleBossHpChanged;
                bossController.OnPhaseChanged += HandleBossPhaseChanged;
                bossController.OnLostProgressChanged += HandleBossLostProgressChanged;
                bossController.OnLostWarningChanged += HandleBossLostWarningChanged;
            }

            subscribedManager = InGameManager.Instance;
            if (subscribedManager != null)
            {
                subscribedManager.OnStateChanged += HandleGameStateChanged;
            }
        }

        /// <summary>すべてのイベントの購読を解除する。</summary>
        private void UnsubscribeAll()
        {
            if (!isSubscribed)
            {
                return;
            }
            isSubscribed = false;

            if (Model != null)
            {
                Model.OnPlayer1HpChanged -= RefreshPlayer1Hp;
                Model.OnPlayer2HpChanged -= RefreshPlayer2Hp;
                Model.OnGravityStateChanged -= RefreshGravity;
                Model.OnBossHpChanged -= RefreshBossHp;
                Model.OnBossLostWarningChanged -= RefreshBossLostWarning;
            }

            if (player1 != null)
            {
                player1.OnHpChanged -= HandlePlayer1HpChanged;
            }
            if (player2 != null)
            {
                player2.OnHpChanged -= HandlePlayer2HpChanged;
            }
            if (bossController != null)
            {
                bossController.OnHpChanged -= HandleBossHpChanged;
                bossController.OnPhaseChanged -= HandleBossPhaseChanged;
                bossController.OnLostProgressChanged -= HandleBossLostProgressChanged;
                bossController.OnLostWarningChanged -= HandleBossLostWarningChanged;
            }

            if (subscribedManager != null)
            {
                subscribedManager.OnStateChanged -= HandleGameStateChanged;
            }
            subscribedManager = null;
        }

        /// <summary>今のシーンの状態を Model に読み込む。</summary>
        private void SyncFromScene()
        {
            if (player1 != null)
            {
                Model.SetPlayer1Hp(player1.CurrentHp, player1.MaxHp);
            }
            if (player2 != null)
            {
                Model.SetPlayer2Hp(player2.CurrentHp, player2.MaxHp);
            }
            if (bossController != null)
            {
                Model.SetBossHp(bossController.CurrentHp, bossController.MaxHp, IsBossBattle(bossController.CurrentPhase));
                Model.SetBossLostWarning(bossController.LostProgressNormalized, bossController.IsLostWarningActive);
            }
            if (InGameManager.Instance != null)
            {
                Model.SetGameState(InGameManager.Instance.CurrentState);
            }
        }

        // =====================================================================
        // ゲーム → Model
        // =====================================================================

        private void HandlePlayer1HpChanged(int hp, int maxHp)
        {
            Model.SetPlayer1Hp(hp, maxHp);
        }

        private void HandlePlayer2HpChanged(int hp, int maxHp)
        {
            Model.SetPlayer2Hp(hp, maxHp);
        }

        private void HandleBossHpChanged(int hp, int maxHp)
        {
            Model.SetBossHp(hp, maxHp, Model.IsBossHpVisible);
        }

        private void HandleBossPhaseChanged(BossPhase previousPhase, BossPhase nextPhase)
        {
            Model.SetBossHp(bossController.CurrentHp, bossController.MaxHp, IsBossBattle(nextPhase));
        }

        private void HandleBossLostProgressChanged(float progress)
        {
            Model.SetBossLostWarning(progress, bossController.IsLostWarningActive);
        }

        private void HandleBossLostWarningChanged(bool isWarning)
        {
            Model.SetBossLostWarning(bossController.LostProgressNormalized, isWarning);
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            Model.SetGameState(nextState);
        }

        /// <summary>ボスの HP バーを表示するフェーズなら true。</summary>
        private static bool IsBossBattle(BossPhase phase)
        {
            return phase == BossPhase.Battle;
        }

        // =====================================================================
        // Model → UI
        // =====================================================================

        private void RefreshPlayer1Hp(int hp, int maxHp)
        {
            SetSlider(player1HpSlider, Model.Player1HpNormalized);
            SetText(player1HpText, $"{hp} / {maxHp}");
        }

        private void RefreshPlayer2Hp(int hp, int maxHp)
        {
            SetSlider(player2HpSlider, Model.Player2HpNormalized);
            SetText(player2HpText, $"{hp} / {maxHp}");
        }

        private void RefreshGravity(GravityDirection direction, float cooldownNormalized, bool canFlipUp, bool canFlipDown)
        {
            // ゲージは「たまっていくほど満タンに近づく」表示にする（反転できるとき 1）
            float charge = 1f - cooldownNormalized;
            SetSlider(gravityCooldownSlider, charge);
            if (gravityCooldownFillImage != null)
            {
                gravityCooldownFillImage.fillAmount = charge;
            }

            SetText(gravityDirectionText, direction == GravityDirection.Down ? "GRAVITY: DOWN" : "GRAVITY: UP");

            if (flipUpIndicator != null)
            {
                flipUpIndicator.color = canFlipUp ? readyColor : notReadyColor;
            }
            if (flipDownIndicator != null)
            {
                flipDownIndicator.color = canFlipDown ? readyColor : notReadyColor;
            }
            SetActive(flipUpReadyObject, canFlipUp);
            SetActive(flipDownReadyObject, canFlipDown);
        }

        private void RefreshBossHp(int hp, int maxHp, bool isVisible)
        {
            SetActive(bossHpRoot, isVisible);
            SetSlider(bossHpSlider, Model.BossHpNormalized);
            SetText(bossHpText, $"{hp} / {maxHp}");
        }

        private void RefreshBossLostWarning(float progress, bool isWarning)
        {
            SetActive(bossLostWarningPanel, isWarning);
            SetSlider(bossLostSlider, progress);
            if (bossLostFillImage != null)
            {
                bossLostFillImage.fillAmount = progress;
            }
        }

        // =====================================================================
        // UI を安全に書き換える小さな道具（null なら何もしない）
        // =====================================================================

        private static void SetSlider(Slider slider, float normalized)
        {
            if (slider == null)
            {
                return;
            }
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = normalized;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active)
            {
                target.SetActive(active);
            }
        }
    }
}
