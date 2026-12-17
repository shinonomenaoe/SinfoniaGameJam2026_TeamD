using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Gravity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GravityGame.UI
{
    /// <summary>
    /// HUD の Presenter（MVP の P）。
    /// ゲーム内のイベント（チーム共有HP・重力・ボス・ステート）を受け取って HudModel を更新し、
    /// HudModel の変化を UI（Slider / Image / TMP_Text / Text / GameObject）に反映する。
    /// UI パーツはどれも任意。未設定のパーツは更新をスキップする。
    /// </summary>
    public class HudPresenter : MonoBehaviour
    {
        // ゲージの値の範囲（0 = 空、1 = 満タン）。Slider もこの範囲にそろえる
        private const float GaugeEmpty = 0f;
        private const float GaugeFull = 1f;

        // 重力の向きを表示する文字
        private const string GravityDownLabel = "GRAVITY ↓";
        private const string GravityUpLabel = "GRAVITY ↑";

        // 反転できる・できないマークの色の初期値（RGBA、0〜1）
        private static readonly Color DefaultReadyColor = new Color(0.3f, 1f, 0.4f, 1f);
        private static readonly Color DefaultNotReadyColor = new Color(0.4f, 0.4f, 0.4f, 0.6f);

        [Header("シーン内の参照（未設定なら自動で探す）")]
        [Tooltip("ボス。")]
        [SerializeField] private BossController _bossController;

        [Header("チーム共有 HP")]
        [Tooltip("チーム共有の HP バー。")]
        [SerializeField] private Slider _teamHpSlider;

        [Tooltip("チーム共有の HP の文字（例：6 / 6）。")]
        [SerializeField] private TMP_Text _teamHpText;

        [Tooltip("チーム共有の HP をアイコンの個数で表示する部品（任意）。")]
        [SerializeField] private HealthIconView _teamHealthIcons;

        [Tooltip("チーム共有の HP の文字（標準の Text 版・任意）。")]
        [SerializeField] private Text _teamHpLegacyText;

        [Header("重力")]
        [Tooltip("重力反転のクールタイムゲージ（Slider 版）。反転できるとき 1（満タン）になる。")]
        [SerializeField] private Slider _gravityCooldownSlider;

        [Tooltip("重力反転のクールタイムゲージ（Image の fillAmount 版）。反転できるとき 1（満タン）になる。")]
        [SerializeField] private Image _gravityCooldownFillImage;

        [Tooltip("今の重力の向きを表示する文字。")]
        [SerializeField] private TMP_Text _gravityDirectionText;

        [Tooltip("今の重力の向きを表示する文字（標準の Text 版・任意）。")]
        [SerializeField] private Text _gravityDirectionLegacyText;

        [Tooltip("今の重力の向きを示すアイコン（任意）。下の 2 つのイラストが未設定なら、上下反転で向きを表す。")]
        [SerializeField] private Image _gravityDirectionIcon;

        [Tooltip("下向き重力のときのイラスト（任意）。")]
        [SerializeField] private Sprite _gravityDownSprite;

        [Tooltip("上向き重力のときのイラスト（任意）。")]
        [SerializeField] private Sprite _gravityUpSprite;

        [Tooltip("1P の「上へ反転できる」マーク。色が変わる。")]
        [SerializeField] private Image _flipUpIndicator;

        [Tooltip("2P の「下へ反転できる」マーク。色が変わる。")]
        [SerializeField] private Image _flipDownIndicator;

        [Tooltip("1P が反転できるときだけ表示するオブジェクト（例：「↑OK」の文字）。")]
        [SerializeField] private GameObject _flipUpReadyObject;

        [Tooltip("2P が反転できるときだけ表示するオブジェクト（例：「↓OK」の文字）。")]
        [SerializeField] private GameObject _flipDownReadyObject;

        [Tooltip("反転できるときのマークの色。")]
        [SerializeField] private Color _readyColor = DefaultReadyColor;

        [Tooltip("反転できないときのマークの色。")]
        [SerializeField] private Color _notReadyColor = DefaultNotReadyColor;

        [Header("ボスの HP")]
        [Tooltip("ボスの HP バー全体（ボス戦中だけ表示する。設定により追跡中も表示）。")]
        [SerializeField] private GameObject _bossHpRoot;

        [Tooltip("ボスの HP バー。")]
        [SerializeField] private Slider _bossHpSlider;

        [Tooltip("ボスの HP の文字。")]
        [SerializeField] private TMP_Text _bossHpText;

        [Tooltip("ボスの HP の文字（標準の Text 版・任意）。")]
        [SerializeField] private Text _bossHpLegacyText;

        [Tooltip("ボスが逃げている間（追跡パート）も HP バーを表示するか。")]
        [SerializeField] private bool _shouldShowBossHpInChase = true;

        /// <summary>HUD のデータ（Model）。</summary>
        public HudModel Model { get; private set; }

        // 購読したときの相手を覚えておき、解除するときに同じ相手から外す
        private InGameManager _subscribedManager;
        private bool _isSubscribed;
        private bool _hasStarted;

        private void Awake()
        {
            Model = new HudModel();
        }

        private void OnEnable()
        {
            // 初回は Start で購読する（ほかのスクリプトの Awake が終わってから参照を探すため）
            if (_hasStarted)
            {
                SubscribeAll();
                SyncFromScene();
            }
        }

        private void Start()
        {
            FindMissingReferences();
            SubscribeAll();
            _hasStarted = true;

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
            if (_bossController == null)
            {
                _bossController = FindFirstObjectByType<BossController>();
            }
        }

        /// <summary>すべてのイベントを購読する（二重に購読しないようにフラグで管理）。</summary>
        private void SubscribeAll()
        {
            if (_isSubscribed)
            {
                return;
            }
            _isSubscribed = true;

            // Model → UI
            Model.OnTeamHpChanged += RefreshTeamHp;
            Model.OnGravityStateChanged += RefreshGravity;
            Model.OnBossHpChanged += RefreshBossHp;

            // ゲーム → Model
            if (_bossController != null)
            {
                _bossController.OnHpChanged += HandleBossHpChanged;
                _bossController.OnPhaseChanged += HandleBossPhaseChanged;
            }

            _subscribedManager = InGameManager.Instance;
            if (_subscribedManager != null)
            {
                _subscribedManager.OnStateChanged += HandleGameStateChanged;
                _subscribedManager.OnTeamHpChanged += HandleTeamHpChanged;
            }
        }

        /// <summary>すべてのイベントの購読を解除する。</summary>
        private void UnsubscribeAll()
        {
            if (!_isSubscribed)
            {
                return;
            }
            _isSubscribed = false;

            if (Model != null)
            {
                Model.OnTeamHpChanged -= RefreshTeamHp;
                Model.OnGravityStateChanged -= RefreshGravity;
                Model.OnBossHpChanged -= RefreshBossHp;
            }

            if (_bossController != null)
            {
                _bossController.OnHpChanged -= HandleBossHpChanged;
                _bossController.OnPhaseChanged -= HandleBossPhaseChanged;
            }

            if (_subscribedManager != null)
            {
                _subscribedManager.OnStateChanged -= HandleGameStateChanged;
                _subscribedManager.OnTeamHpChanged -= HandleTeamHpChanged;
            }
            _subscribedManager = null;
        }

        /// <summary>今のシーンの状態を Model に読み込む。</summary>
        private void SyncFromScene()
        {
            if (_bossController != null)
            {
                Model.SetBossHp(_bossController.CurrentHp, _bossController.MaxHp, ShouldShowBossHp(_bossController.CurrentPhase));
            }
            InGameManager manager = InGameManager.Instance;
            if (manager != null)
            {
                Model.SetGameState(manager.CurrentState);
                Model.SetTeamHp(manager.TeamCurrentHp, manager.TeamMaxHp);
            }
        }

        // =====================================================================
        // ゲーム → Model
        // =====================================================================

        private void HandleTeamHpChanged(int hp, int maxHp)
        {
            Model.SetTeamHp(hp, maxHp);
        }

        private void HandleBossHpChanged(int hp, int maxHp)
        {
            Model.SetBossHp(hp, maxHp, Model.IsBossHpVisible);
        }

        private void HandleBossPhaseChanged(BossPhase previousPhase, BossPhase nextPhase)
        {
            Model.SetBossHp(_bossController.CurrentHp, _bossController.MaxHp, ShouldShowBossHp(nextPhase));
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            Model.SetGameState(nextState);
        }

        /// <summary>ボスの HP バーを表示するフェーズなら true。</summary>
        private bool ShouldShowBossHp(BossPhase phase)
        {
            return phase == BossPhase.Battle || (_shouldShowBossHpInChase && phase == BossPhase.Chase);
        }

        // =====================================================================
        // Model → UI
        // =====================================================================

        private void RefreshTeamHp(int hp, int maxHp)
        {
            SetSlider(_teamHpSlider, Model.TeamHpNormalized);
            SetText(_teamHpText, $"{hp} / {maxHp}");
            SetLegacyText(_teamHpLegacyText, $"{hp} / {maxHp}");

            if (_teamHealthIcons != null)
            {
                _teamHealthIcons.SetHealth(hp, maxHp);
            }
        }

        private void RefreshGravity(GravityDirection direction, float cooldownNormalized, bool canFlipUp, bool canFlipDown)
        {
            // ゲージは「たまっていくほど満タンに近づく」表示にする（反転できるとき 1）
            float charge = GaugeFull - cooldownNormalized;
            SetSlider(_gravityCooldownSlider, charge);
            if (_gravityCooldownFillImage != null)
            {
                _gravityCooldownFillImage.fillAmount = charge;
            }

            bool isDown = direction == GravityDirection.Down;
            string directionLabel = isDown ? GravityDownLabel : GravityUpLabel;
            SetText(_gravityDirectionText, directionLabel);
            SetLegacyText(_gravityDirectionLegacyText, directionLabel);
            RefreshGravityIcon(isDown);

            if (_flipUpIndicator != null)
            {
                _flipUpIndicator.color = canFlipUp ? _readyColor : _notReadyColor;
            }
            if (_flipDownIndicator != null)
            {
                _flipDownIndicator.color = canFlipDown ? _readyColor : _notReadyColor;
            }
            SetActive(_flipUpReadyObject, canFlipUp);
            SetActive(_flipDownReadyObject, canFlipDown);
        }

        private void RefreshBossHp(int hp, int maxHp, bool isVisible)
        {
            SetActive(_bossHpRoot, isVisible);
            SetSlider(_bossHpSlider, Model.BossHpNormalized);
            SetText(_bossHpText, $"{hp} / {maxHp}");
            SetLegacyText(_bossHpLegacyText, $"BOSS  {hp} / {maxHp}");
        }

        /// <summary>
        /// 重力の向きのアイコンを切り替える。
        /// 上下それぞれのイラストがあれば差し替え、なければアイコンを上下反転して向きを表す。
        /// </summary>
        private void RefreshGravityIcon(bool isDown)
        {
            if (_gravityDirectionIcon == null)
            {
                return;
            }

            Sprite directionSprite = isDown ? _gravityDownSprite : _gravityUpSprite;
            if (directionSprite != null)
            {
                _gravityDirectionIcon.sprite = directionSprite;
                return;
            }

            // イラストが無いときは、Y の拡大率の符号で上下を表す（下向き = +、上向き = -）
            RectTransform iconTransform = _gravityDirectionIcon.rectTransform;
            Vector3 scale = iconTransform.localScale;
            float sizeY = Mathf.Abs(scale.y);
            scale.y = isDown ? sizeY : -sizeY;
            iconTransform.localScale = scale;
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
            slider.minValue = GaugeEmpty;
            slider.maxValue = GaugeFull;
            slider.value = normalized;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private static void SetLegacyText(Text text, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
        }

        private static void SetActive(GameObject target, bool isActive)
        {
            if (target != null && target.activeSelf != isActive)
            {
                target.SetActive(isActive);
            }
        }
    }
}
