using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Enemies;
using GravityGame.Gimmicks;
using GravityGame.Input;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GravityGame.UI
{
    /// <summary>
    /// 戦績まわりの uGUI 表示をまとめて担当する。
    /// ・プレイ中：右上に撃破数・迎撃数を表示
    /// ・MULTI CRUSH（箱でまとめて潰した）ときに中央へ一時的にバナーを表示
    /// ・クリア画面の戦績、ゲームオーバー画面の敗因を表示
    /// ・タイトルの操作説明と、キーボードショートカット（Space / Enter でスタート、R でリトライ）
    /// UI パーツはどれも任意。未設定のものは更新をスキップするので、Canvas を別シーンに置くだけでも動く。
    /// Text（標準）と TMP_Text（TextMeshPro）のどちらを使ってもよい。
    /// </summary>
    public class BattleStatsUI : MonoBehaviour
    {
        // MULTI CRUSH バナーを出しておく秒数の初期値
        private const float DefaultMultiCrushBannerDuration = 2.0f;

        // ゲームオーバーの理由の文字
        private const string TeamDownReason = "チームHP 0...";

        // 操作説明の文字（共通射撃モード：1つの攻撃キーで2人同時に撃つ）
        private const string SharedFireGuide =
            "1P: A/D移動 Space/Wジャンプ Q/E重力↑  |  " +
            "2P: ←/→移動 Space/↑ジャンプ /・RCtrl重力↓  |  共通射撃(長押しで2人同時に連射): F/Shift/Enter  |  R: リトライ";

        // 操作説明の文字（個別射撃モード：それぞれの攻撃キーで撃つ）
        private const string SeparateFireGuide =
            "1P: A/D移動 Space/Wジャンプ F/LShift長押し連射 Q/E重力↑  |  " +
            "2P: ←/→移動 Space/↑ジャンプ Enter/RShift長押し連射 /・RCtrl重力↓  |  R: リトライ";

        [Header("連携コンポーネント（未設定なら自動検索）")]
        [Tooltip("スタート・リトライの処理に使う。")]
        [SerializeField] private GameFlowUI _gameFlowUI;

        [Tooltip("MULTI CRUSH を見張る箱。空ならシーン内の箱をすべて自動で集める。")]
        [SerializeField] private GravityCrate[] _crates;

        [Header("撃破・迎撃カウント（右上・任意で非表示可）")]
        [Tooltip("撃破数・迎撃数の表示全体。丸ごと隠したいときに使う。")]
        [SerializeField] private GameObject _statsRoot;

        [Tooltip("オフにすると、起動時に撃破数・迎撃数の表示を隠す。")]
        [SerializeField] private bool _isStatsVisible = true;

        [Tooltip("撃破数の文字（標準の Text 版）。")]
        [SerializeField] private Text _defeatedCountText;

        [Tooltip("撃破数の文字（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _defeatedCountTmpText;

        [Tooltip("迎撃数の文字（標準の Text 版）。")]
        [SerializeField] private Text _interceptedCountText;

        [Tooltip("迎撃数の文字（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _interceptedCountTmpText;

        [Header("MULTI CRUSH バナー")]
        [Tooltip("バナー全体。表示中だけ出る。")]
        [SerializeField] private GameObject _multiCrushBannerRoot;

        [Tooltip("バナーの文字（標準の Text 版）。")]
        [SerializeField] private Text _multiCrushBannerText;

        [Tooltip("バナーの文字（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _multiCrushBannerTmpText;

        [Tooltip("バナーを出しておく秒数。")]
        [SerializeField] private float _multiCrushBannerDuration = DefaultMultiCrushBannerDuration;

        [Header("タイトル・リザルトの文字")]
        [Tooltip("タイトルの操作説明（標準の Text 版）。射撃モードに合わせて自動で書き換わる。")]
        [SerializeField] private Text _controlsGuideText;

        [Tooltip("タイトルの操作説明（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _controlsGuideTmpText;

        [Tooltip("クリア画面の戦績（標準の Text 版）。")]
        [SerializeField] private Text _clearStatsText;

        [Tooltip("クリア画面の戦績（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _clearStatsTmpText;

        [Tooltip("ゲームオーバー画面の敗因（標準の Text 版）。")]
        [SerializeField] private Text _gameOverReasonText;

        [Tooltip("ゲームオーバー画面の敗因（TextMeshPro 版）。")]
        [SerializeField] private TMP_Text _gameOverReasonTmpText;

        [Header("キーボードショートカット")]
        [Tooltip("タイトルで Space / Enter → スタート、R → リトライ を有効にするか。")]
        [SerializeField] private bool _shouldEnableKeyboardShortcuts = true;

        private int _defeatedEnemies;          // 倒した敵の数（地上の敵も飛行敵も数える）
        private int _interceptedProjectiles;   // 撃ち落とした敵の弾の数（迎撃）

        private float _multiCrushTimer;        // MULTI CRUSH バナーの残り時間

        private bool _isRetryRequested;        // リトライを頼んだら true（R キーの連打で2回読み込まないため）

        // 購読したときの相手を覚えておき、解除するときに同じ相手から外す
        private InGameManager _subscribedManager;
        private bool _isSubscribed;
        private bool _hasStarted;

        private void OnEnable()
        {
            // 初回は Start で購読する（ほかのスクリプトの Awake が終わってから参照を探すため）
            if (_hasStarted)
            {
                SubscribeAll();
            }
        }

        private void Start()
        {
            FindMissingReferences();
            SubscribeAll();
            _hasStarted = true;

            if (_statsRoot != null && !_isStatsVisible)
            {
                _statsRoot.SetActive(false);
            }

            SetBannerVisible(false);
            RefreshCounts();
            RefreshControlsGuide();
            RefreshResultTexts();
        }

        private void OnDisable()
        {
            UnsubscribeAll();
        }

        private void Update()
        {
            UpdateMultiCrushBanner();
            HandleKeyboardShortcuts();
        }

        // =====================================================================
        // 参照の準備と購読
        // =====================================================================

        /// <summary>Inspector で未設定の参照を、シーン内から探す。</summary>
        private void FindMissingReferences()
        {
            if (_gameFlowUI == null)
            {
                _gameFlowUI = FindFirstObjectByType<GameFlowUI>();
            }
            if (_crates == null || _crates.Length == 0)
            {
                _crates = FindObjectsByType<GravityCrate>(FindObjectsSortMode.None);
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

            // static イベントなので、最初から居た敵も、後から生まれた敵もまとめて受け取れる
            EnemyController.OnAnyEnemyDefeated += HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated += HandleFlyingEnemyDefeated;
            BossProjectile.OnAnyProjectileDestroyed += HandleProjectileDestroyed;

            if (_crates != null)
            {
                foreach (GravityCrate crate in _crates)
                {
                    if (crate != null)
                    {
                        crate.OnMultiCrush += HandleMultiCrush;
                    }
                }
            }

            _subscribedManager = InGameManager.Instance;
            if (_subscribedManager != null)
            {
                _subscribedManager.OnStateChanged += HandleGameStateChanged;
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

            EnemyController.OnAnyEnemyDefeated -= HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated -= HandleFlyingEnemyDefeated;
            BossProjectile.OnAnyProjectileDestroyed -= HandleProjectileDestroyed;

            // 壊れて消えた箱（null 扱い）は飛ばす
            if (_crates != null)
            {
                foreach (GravityCrate crate in _crates)
                {
                    if (crate != null)
                    {
                        crate.OnMultiCrush -= HandleMultiCrush;
                    }
                }
            }

            if (_subscribedManager != null)
            {
                _subscribedManager.OnStateChanged -= HandleGameStateChanged;
            }
            _subscribedManager = null;
        }

        // =====================================================================
        // イベントを受け取ったときの処理
        // =====================================================================

        private void HandleEnemyDefeated(EnemyController enemy, bool isCrush)
        {
            _defeatedEnemies++;
            RefreshCounts();
        }

        private void HandleFlyingEnemyDefeated(FlyingShooterEnemy enemy)
        {
            _defeatedEnemies++;
            RefreshCounts();
        }

        private void HandleProjectileDestroyed(BossProjectile projectile)
        {
            _interceptedProjectiles++;
            RefreshCounts();
        }

        private void HandleMultiCrush(int crushCount)
        {
            SetText(_multiCrushBannerText, _multiCrushBannerTmpText, $"MULTI CRUSH x{crushCount}!");
            SetBannerVisible(true);
            _multiCrushTimer = _multiCrushBannerDuration;
        }

        private void HandleGameStateChanged(GameState previousState, GameState nextState)
        {
            if (nextState == GameState.Clear || nextState == GameState.GameOver)
            {
                RefreshResultTexts();
            }
        }

        // =====================================================================
        // 毎フレームの処理
        // =====================================================================

        /// <summary>MULTI CRUSH バナーの残り時間を減らし、0 になったら隠す。</summary>
        private void UpdateMultiCrushBanner()
        {
            if (_multiCrushTimer <= 0f)
            {
                return;
            }

            // ヒットストップ中も普通の速さで減るように、実時間（unscaled）を使う
            _multiCrushTimer -= Time.unscaledDeltaTime;
            if (_multiCrushTimer <= 0f)
            {
                SetBannerVisible(false);
            }
        }

        /// <summary>キーボードのショートカット（Space / Enter でスタート、R でリトライ）。</summary>
        private void HandleKeyboardShortcuts()
        {
            if (!_shouldEnableKeyboardShortcuts || _gameFlowUI == null)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            // タイトル画面のときだけ、Space / Enter でスタート
            bool isTitle = InGameManager.Instance != null && InGameManager.Instance.CurrentState == GameState.Title;
            bool isStartPressed = keyboard.spaceKey.wasPressedThisFrame
                || keyboard.enterKey.wasPressedThisFrame
                || keyboard.numpadEnterKey.wasPressedThisFrame;
            if (isTitle && isStartPressed)
            {
                _gameFlowUI.OnStartGameClicked();
            }

            // R キーはどの画面でもリトライ（シーンの読み込み中に2回呼ばないようにする）
            if (keyboard.rKey.wasPressedThisFrame && !_isRetryRequested)
            {
                _isRetryRequested = true;
                _gameFlowUI.OnRetryClicked();
            }
        }

        // =====================================================================
        // 表示の更新
        // =====================================================================

        /// <summary>撃破数・迎撃数の表示を更新する。</summary>
        private void RefreshCounts()
        {
            SetText(_defeatedCountText, _defeatedCountTmpText, $"撃破: {_defeatedEnemies} 体");
            SetText(_interceptedCountText, _interceptedCountTmpText, $"迎撃: {_interceptedProjectiles} 発");
        }

        /// <summary>射撃モードに合わせて、タイトルの操作説明を書き換える。</summary>
        private void RefreshControlsGuide()
        {
            if (_controlsGuideText == null && _controlsGuideTmpText == null)
            {
                return;
            }

            // 入力ハンドラーが見つからないときは、初期設定と同じ「共通射撃モード」の説明にする
            LocalCoopInputHandler input = FindFirstObjectByType<LocalCoopInputHandler>();
            bool isSharedFire = input == null || input.IsSharedFireEnabled;
            SetText(_controlsGuideText, _controlsGuideTmpText, isSharedFire ? SharedFireGuide : SeparateFireGuide);
        }

        /// <summary>クリア画面の戦績と、ゲームオーバー画面の敗因を更新する。</summary>
        private void RefreshResultTexts()
        {
            SetText(_clearStatsText, _clearStatsTmpText,
                $"撃破: {_defeatedEnemies} 体   /   迎撃: {_interceptedProjectiles} 発");

            SetText(_gameOverReasonText, _gameOverReasonTmpText, TeamDownReason);
        }

        private void SetBannerVisible(bool isVisible)
        {
            if (_multiCrushBannerRoot != null && _multiCrushBannerRoot.activeSelf != isVisible)
            {
                _multiCrushBannerRoot.SetActive(isVisible);
            }
        }

        /// <summary>Text と TMP_Text の両方に同じ文字を入れる（null の方は何もしない）。</summary>
        private static void SetText(Text text, TMP_Text tmpText, string value)
        {
            if (text != null)
            {
                text.text = value;
            }
            if (tmpText != null)
            {
                tmpText.text = value;
            }
        }
    }
}
