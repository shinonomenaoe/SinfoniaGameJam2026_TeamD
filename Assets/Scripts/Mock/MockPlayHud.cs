using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Enemies;
using GravityGame.Gimmicks;
using GravityGame.Gravity;
using GravityGame.Input;
using GravityGame.Player;
using GravityGame.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace GravityGame.Mock
{
    /// <summary>
    /// テストプレイ用の簡易 HUD。Canvas を使わず OnGUI だけで表示するので、素材がなくても動く。
    /// タイトル → 追跡 → ボス戦 → クリア / ゲームオーバー の画面をまとめて表示する。
    /// 飛行敵の撃墜数と、敵の弾を撃ち落とした数（迎撃）も数えて表示する。
    /// R キーでシーンを最初からやり直せる。
    /// </summary>
    public class MockPlayHud : MonoBehaviour
    {
        // 画面の基準の高さ。これより大きい画面では、文字や枠を拡大して表示する
        private const float ReferenceHeight = 720f;

        // MULTI CRUSH の表示を出しておく秒数
        private const float MultiCrushBannerDuration = 2.0f;

        // 「最後に倒した方法」の表示を出しておく秒数
        private const float LastDefeatMessageDuration = 2.5f;

        // ---- 色 ----
        private static readonly Color Player1Color = new Color(0.3f, 0.9f, 1f);
        private static readonly Color Player2Color = new Color(1f, 0.6f, 0.2f);
        private static readonly Color WarningColor = new Color(1f, 0.35f, 0.1f);
        private static readonly Color BossHpColor = new Color(0.95f, 0.15f, 0.55f);
        private static readonly Color OverlayColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color GameOverTextColor = new Color(1f, 0.35f, 0.35f);
        private static readonly Color CooldownBarColor = new Color(0.7f, 0.5f, 1f);
        private static readonly Color BarBackgroundColor = new Color(0.15f, 0.15f, 0.15f, 0.9f);
        private static readonly Color BannerTextColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color TeamHpBarColor = new Color(0.25f, 0.9f, 0.45f, 1f);
        private static readonly Color InvincibleTextColor = Color.yellow;
        private static readonly Color DownTextColor = Color.gray;

        // チームHPの割合がこれ以下になったら、バーを警告色（WarningColor）にする
        private const float TeamHpLowRatio = 0.34f;

        // ---- 文字の大きさ ----
        private const int LabelFontSize = 16;
        private const int BannerFontSize = 34;
        private const int TitleFontSize = 36;
        private const int ButtonFontSize = 22;


        // 0〜1 の割合を「%」で表示するための倍率
        private const float PercentScale = 100f;

        // 中央パネルの下に、警告やボス HP バーを並べるときの最初の高さと、部品どうしのすき間
        private const float BelowCenterPanelY = 176f;
        private const float StackSpacing = 8f;

        [Header("プレイヤー")]
        [SerializeField] private PlayerController _player1;
        [SerializeField] private PlayerController _player2;

        [Header("ボス")]
        [SerializeField] private BossController _bossController;

        [Header("本番の UI")]
        [Tooltip("HUD のデータ（Model）を読むために使う。")]
        [SerializeField] private HudPresenter _hudPresenter;

        [Tooltip("スタートボタンの処理に使う。")]
        [SerializeField] private GameFlowUI _gameFlowUI;

        [Header("ギミック")]
        [Tooltip("MULTI CRUSH を見張る箱。")]
        [SerializeField] private GravityCrate[] _crates;

        private int _defeatedEnemies;     // 倒した敵の数（置いてあった敵も、後から出てきた敵も、飛行敵も数える）
        private int _interceptedProjectiles; // 撃ち落とした敵の弾の数（迎撃）

        private int _multiCrushCount;     // 最後の MULTI CRUSH で潰した数
        private float _multiCrushTimer;   // MULTI CRUSH の表示の残り時間

        private string _lastDefeatMessage = "";  // 最後に敵を倒したときのメッセージ
        private float _lastDefeatTimer;          // そのメッセージの表示の残り時間

        private bool _isReloading;        // リロード中なら true（2回呼ばないため）

        // OnGUI で使う見た目の設定（最初の OnGUI で作る）
        private GUIStyle _labelStyle;
        private GUIStyle _centerStyle;
        private GUIStyle _bannerStyle;
        private GUIStyle _titleStyle;
        private GUIStyle _buttonStyle;

        private void OnEnable()
        {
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

            // static イベントなので、シーンに最初から居た敵も、後から生まれた敵もまとめて受け取れる
            EnemyController.OnAnyEnemyDefeated += HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated += HandleFlyingEnemyDefeated;
            BossProjectile.OnAnyProjectileDestroyed += HandleProjectileDestroyed;
        }

        private void OnDisable()
        {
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

            EnemyController.OnAnyEnemyDefeated -= HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated -= HandleFlyingEnemyDefeated;
            BossProjectile.OnAnyProjectileDestroyed -= HandleProjectileDestroyed;
        }

        private void Update()
        {
            // 表示の残り時間を減らす（ヒットストップ中も普通の速さで減るように実時間を使う）
            if (_multiCrushTimer > 0f)
            {
                _multiCrushTimer -= Time.unscaledDeltaTime;
            }
            if (_lastDefeatTimer > 0f)
            {
                _lastDefeatTimer -= Time.unscaledDeltaTime;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            // R キーでやり直し
            if (keyboard.rKey.wasPressedThisFrame)
            {
                ReloadScene();
                return;
            }

            // タイトル画面では Space / Enter でスタート
            if (GetGameState() == GameState.Title &&
                (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
            {
                StartGame();
            }
        }

        // =====================================================================
        // イベントを受け取る
        // =====================================================================

        /// <summary>箱が2体以上まとめて潰したとき。</summary>
        private void HandleMultiCrush(int count)
        {
            _multiCrushCount = count;
            _multiCrushTimer = MultiCrushBannerDuration;
        }

        /// <summary>どこかの敵が倒れたとき。</summary>
        private void HandleEnemyDefeated(EnemyController enemy, bool wasCrushed)
        {
            _defeatedEnemies++;

            if (wasCrushed)
            {
                _lastDefeatMessage = "CRUSH! 押し潰した！";
            }
            else
            {
                _lastDefeatMessage = "SHOT! 撃ち倒した！";
            }
            _lastDefeatTimer = LastDefeatMessageDuration;
        }

        /// <summary>どこかの飛行敵が撃ち落とされたとき。</summary>
        private void HandleFlyingEnemyDefeated(FlyingShooterEnemy enemy)
        {
            _defeatedEnemies++;
            _lastDefeatMessage = "AIR SHOT! 飛行敵を撃墜！";
            _lastDefeatTimer = LastDefeatMessageDuration;
        }

        /// <summary>敵の弾を撃ち落としたとき。</summary>
        private void HandleProjectileDestroyed(BossProjectile projectile)
        {
            _interceptedProjectiles++;
            _lastDefeatMessage = "INTERCEPT! 弾を撃ち落とした！";
            _lastDefeatTimer = LastDefeatMessageDuration;
        }

        // =====================================================================
        // ゲームの進行
        // =====================================================================

        /// <summary>追跡パートを始める。</summary>
        private void StartGame()
        {
            if (_gameFlowUI != null)
            {
                _gameFlowUI.OnStartGameClicked();
            }
            else if (InGameManager.Instance != null)
            {
                InGameManager.Instance.StartChase();
            }
        }

        /// <summary>
        /// 今のシーンを読み込み直す。
        /// エディターでは Build Settings にシーンが入っていなくても読み込める方法を使う。
        /// </summary>
        private void ReloadScene()
        {
            if (_isReloading)
            {
                return;
            }
            _isReloading = true;

            // ヒットストップ中にリセットしても、時間が止まったままにならないように戻す
            Time.timeScale = 1f;

#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(
                gameObject.scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(gameObject.scene.name);
#endif
        }

        // =====================================================================
        // 今の状態を読む（HudPresenter の Model を優先し、無ければ直接読む）
        // =====================================================================

        /// <summary>HUD のデータ。HudPresenter が無ければ null。</summary>
        private HudModel GetModel()
        {
            if (_hudPresenter == null)
            {
                return null;
            }
            return _hudPresenter.Model;
        }

        /// <summary>今のゲームのステート。</summary>
        private GameState GetGameState()
        {
            HudModel model = GetModel();
            if (model != null)
            {
                return model.CurrentGameState;
            }
            if (InGameManager.Instance != null)
            {
                return InGameManager.Instance.CurrentState;
            }
            return GameState.Chase;
        }

        /// <summary>チーム共有の今の HP と最大 HP。</summary>
        private void GetTeamHp(out int hp, out int maxHp)
        {
            HudModel model = GetModel();
            if (model != null)
            {
                hp = model.TeamHp;
                maxHp = model.TeamMaxHp;
                return;
            }

            if (InGameManager.Instance != null)
            {
                hp = InGameManager.Instance.TeamCurrentHp;
                maxHp = InGameManager.Instance.TeamMaxHp;
                return;
            }

            hp = 0;
            maxHp = 0;
        }

        /// <summary>重力の状態（向き・クールタイム・反転できるか）。</summary>
        private void GetGravityState(out string directionText, out float cooldown, out bool canFlipUp,
            out bool canFlipDown)
        {
            HudModel model = GetModel();
            if (model != null)
            {
                directionText = model.CurrentGravity == GravityDirection.Down ? "DOWN ▼" : "UP ▲";
                cooldown = model.GravityCooldownNormalized;
                canFlipUp = model.CanFlipUp;
                canFlipDown = model.CanFlipDown;
                return;
            }

            GravityController gravity = GravityController.Instance;
            if (gravity == null)
            {
                directionText = "---";
                cooldown = 0f;
                canFlipUp = false;
                canFlipDown = false;
                return;
            }

            directionText = gravity.CurrentDirection == GravityDirection.Down ? "DOWN ▼" : "UP ▲";
            cooldown = gravity.CooldownNormalized;
            canFlipUp = gravity.CanFlipUp;
            canFlipDown = gravity.CanFlipDown;
        }

        /// <summary>
        /// ボスの HP バーを出すなら true。HP と最大 HP も返す。
        /// 逃走中（Chase）から撃って削れていることが分かるように、逃走中もボス戦中も表示する。
        /// </summary>
        private bool GetBossHpState(out int hp, out int maxHp)
        {
            HudModel model = GetModel();
            bool isBossActive = _bossController != null &&
                (_bossController.CurrentPhase == BossPhase.Chase || _bossController.CurrentPhase == BossPhase.Battle);

            if (model != null)
            {
                hp = model.BossHp;
                maxHp = model.BossMaxHp;
                return model.IsBossHpVisible || isBossActive;
            }

            hp = _bossController != null ? _bossController.CurrentHp : 0;
            maxHp = _bossController != null ? _bossController.MaxHp : 0;
            return isBossActive;
        }

        // =====================================================================
        // 表示（OnGUI）
        // Rect(x, y, 幅, 高さ) の数字は、画面の高さ 720 を基準にした配置（ピクセル）。
        // OnGUI の最初で画面の大きさに合わせて拡大するので、どの解像度でも同じ見た目になる。
        // =====================================================================

        private void OnGUI()
        {
            CreateStylesIfNeeded();

            // 画面の大きさに合わせて全体を拡大する（720p を基準にする）
            float scale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float width = Screen.width / scale;
            float height = ReferenceHeight;

            GameState state = GetGameState();

            if (state == GameState.Title)
            {
                DrawTitleScreen(width, height);
            }
            else
            {
                // プレイ中もクリア・ゲームオーバー中も、後ろに HUD を出しておく
                DrawPlayingHud(width, height, state);

                if (state == GameState.Clear)
                {
                    DrawClearScreen(width, height);
                }
                else if (state == GameState.GameOver)
                {
                    DrawGameOverScreen(width, height);
                }
            }

            // ---- 下：操作説明 ----
            Rect guideRect = new Rect(10f, height - 40f, width - 20f, 30f);
            GUI.Box(guideRect, GUIContent.none);
            // 攻撃の共有 ON なら共通射撃キー、OFF なら 1P・2P 別々の射撃キーを案内する
            string guideText;
            if (IsSharedFireMode())
            {
                guideText = "1P: A/D移動 Space/Wジャンプ Q/E重力↑  |  " +
                    "2P: ←/→移動 Space/↑ジャンプ /・RCtrl重力↓  |  共通射撃(長押しで2人同時に連射): F/Shift/Enter  |  R: リセット";
            }
            else
            {
                guideText = "1P: A/D移動 Space/Wジャンプ F/LShift長押し連射 Q/E重力↑  |  " +
                    "2P: ←/→移動 Space/↑ジャンプ Enter/RShift長押し連射 /・RCtrl重力↓  |  R: リセット";
            }
            GUI.Label(guideRect, guideText, _centerStyle);

            GUI.matrix = Matrix4x4.identity;
        }

        /// <summary>
        /// 1つの共通攻撃キーで 1P と 2P が同時に射撃するモードなら true。
        /// 1P（いなければ 2P）の LocalCoopInputHandler から読む。読めないときは初期設定と同じ true を返す。
        /// </summary>
        private bool IsSharedFireMode()
        {
            PlayerController player = _player1 != null ? _player1 : _player2;
            if (player == null)
            {
                return true;
            }

            LocalCoopInputHandler input = player.GetComponent<LocalCoopInputHandler>();
            if (input == null)
            {
                return true;
            }
            return input.IsSharedFireEnabled;
        }

        /// <summary>タイトル画面。</summary>
        private void DrawTitleScreen(float width, float height)
        {
            DrawOverlay(width, height);

            Rect box = new Rect(width * 0.5f - 320f, height * 0.5f - 160f, 640f, 310f);
            DrawDarkBox(box);

            GUI.Label(new Rect(box.x, box.y + 25f, box.width, 60f), "GRAVITY CHASE - MOCK", _titleStyle);
            GUI.Label(new Rect(box.x, box.y + 95f, box.width, 30f),
                "攻撃ボタン長押しで連射！2人同時ショットで逃げるボスを削れ！", _centerStyle);
            GUI.Label(new Rect(box.x, box.y + 125f, box.width, 30f),
                "空飛ぶ敵を撃ち落とし、光る弾は撃ち返して迎撃しよう", _centerStyle);
            GUI.Label(new Rect(box.x, box.y + 155f, box.width, 30f),
                "重力反転で天井へ逃げて弾幕をかわし、箱で押し潰すのも有効", _centerStyle);

            Rect buttonRect = new Rect(box.x + box.width * 0.5f - 150f, box.y + 215f, 300f, 60f);
            if (GUI.Button(buttonRect, "START  [Space / Enter]", _buttonStyle))
            {
                StartGame();
            }
        }

        /// <summary>プレイ中の HUD（プレイヤー・重力・ボス・メッセージ）。</summary>
        private void DrawPlayingHud(float width, float height, GameState state)
        {
            GetGravityState(out string directionText, out float cooldown, out bool canFlipUp, out bool canFlipDown);

            // ---- 左上：1P ----
            DrawPlayerPanel(new Rect(10f, 10f, 230f, 100f), "1P", _player1, "重力↑ OK", canFlipUp, Player1Color);

            // ---- 右上：2P ----
            DrawPlayerPanel(new Rect(width - 240f, 10f, 230f, 100f), "2P", _player2, "重力↓ OK", canFlipDown,
                Player2Color);

            // ---- 右上（2P の下）：撃破数・迎撃数 ----
            DrawStatsPanel(new Rect(width - 240f, 116f, 230f, 56f));

            // ---- 中央上：チームHP・重力・ステート ----
            DrawCenterPanel(new Rect(width * 0.5f - 170f, 10f, 340f, 156f), directionText, cooldown, state);

            // ここから下は、中央パネルの下に上から順番に積んで並べる（出ていない部品の分は詰める）
            float nextY = BelowCenterPanelY;

            bool isPlaying = state == GameState.Chase || state == GameState.Boss;
            if (isPlaying && GetBossHpState(out int bossHp, out int bossMaxHp))
            {
                Rect bossHpRect = new Rect(width * 0.5f - 260f, nextY, 520f, 52f);
                DrawBossHpBar(bossHpRect, bossHp, bossMaxHp);
                nextY += bossHpRect.height + StackSpacing;
            }

            // ---- MULTI CRUSH の表示（いちばん下に出す） ----
            if (_multiCrushTimer > 0f)
            {
                Rect bannerRect = new Rect(width * 0.5f - 220f, nextY, 440f, 60f);
                GUI.Box(bannerRect, GUIContent.none);
                GUI.Label(bannerRect, $"MULTI CRUSH x{_multiCrushCount}!", _bannerStyle);
            }
        }

        /// <summary>撃破数と迎撃数（敵の弾を撃ち落とした数）の表示。</summary>
        private void DrawStatsPanel(Rect area)
        {
            GUI.Box(area, GUIContent.none);

            float x = area.x + 10f;
            float innerWidth = area.width - 20f;
            GUI.Label(new Rect(x, area.y + 4f, innerWidth, 24f), $"撃破: {_defeatedEnemies} 体", _labelStyle);
            GUI.Label(new Rect(x, area.y + 28f, innerWidth, 24f), $"迎撃: {_interceptedProjectiles} 発", _labelStyle);
        }

        /// <summary>クリア画面。</summary>
        private void DrawClearScreen(float width, float height)
        {
            DrawOverlay(width, height);

            Rect box = new Rect(width * 0.5f - 300f, height * 0.5f - 120f, 600f, 230f);
            DrawDarkBox(box);

            Color oldColor = GUI.color;
            GUI.color = Color.yellow;
            GUI.Label(new Rect(box.x, box.y + 25f, box.width, 60f), "STAGE CLEAR! ボス撃破！", _titleStyle);
            GUI.color = oldColor;

            GUI.Label(new Rect(box.x, box.y + 95f, box.width, 30f),
                $"倒した敵: {_defeatedEnemies} 体   撃ち落とした弾: {_interceptedProjectiles} 発", _centerStyle);

            DrawRetryButton(new Rect(box.x + box.width * 0.5f - 120f, box.y + 145f, 240f, 56f));
        }

        /// <summary>ゲームオーバー画面。</summary>
        private void DrawGameOverScreen(float width, float height)
        {
            DrawOverlay(width, height);

            Rect box = new Rect(width * 0.5f - 300f, height * 0.5f - 120f, 600f, 230f);
            DrawDarkBox(box);

            Color oldColor = GUI.color;
            GUI.color = GameOverTextColor;
            GUI.Label(new Rect(box.x, box.y + 25f, box.width, 60f), "GAME OVER", _titleStyle);
            GUI.color = oldColor;

            const string reason = "???HP 0...";
            GUI.Label(new Rect(box.x, box.y + 95f, box.width, 30f), reason, _centerStyle);

            DrawRetryButton(new Rect(box.x + box.width * 0.5f - 120f, box.y + 145f, 240f, 56f));
        }

        /// <summary>やり直しボタン（R キーと同じ）。</summary>
        private void DrawRetryButton(Rect area)
        {
            if (GUI.Button(area, "[R] Retry", _buttonStyle))
            {
                ReloadScene();
            }
        }

        /// <summary>プレイヤー1人分の表示（状態・溜めバー・重力反転できるか）。HP はチーム共有なので中央に出す。</summary>
        private void DrawPlayerPanel(Rect area, string title, PlayerController player, string flipLabel,
            bool canFlip, Color barColor)
        {
            GUI.Box(area, GUIContent.none);

            float x = area.x + 10f;
            float y = area.y + 6f;
            float innerWidth = area.width - 20f;

            if (player == null)
            {
                GUI.Label(new Rect(x, y, innerWidth, 24f), $"{title}: (未設定)", _labelStyle);
                return;
            }

            // 状態（無敵中は黄色、倒れていたら灰色）
            string statusText = player.IsInvincible ? "無敵中!" : (player.IsAlive ? "ALIVE" : "DOWN...");
            Color statusOldColor = GUI.color;
            if (player.IsInvincible)
            {
                GUI.color = InvincibleTextColor;
            }
            else if (!player.IsAlive)
            {
                GUI.color = DownTextColor;
            }
            GUI.Label(new Rect(x, y, innerWidth, 24f), $"{title}  {statusText}", _labelStyle);
            GUI.color = statusOldColor;

            // 溜めバー（満タンになったら黄色）
            float charge = player.ChargeRatio;
            GUI.Label(new Rect(x, y + 26f, 60f, 22f), "Charge", _labelStyle);
            Color chargeColor = player.IsFullyCharged ? Color.yellow : barColor;
            DrawBar(new Rect(x + 62f, y + 31f, innerWidth - 112f, 14f), charge, chargeColor);
            GUI.Label(new Rect(x + innerWidth - 46f, y + 26f, 50f, 22f), $"{Mathf.RoundToInt(charge * PercentScale)}%",
                _labelStyle);

            // 重力反転できるか
            string flipText = canFlip ? $"● {flipLabel}" : "○ 待機中";
            Color oldColor = GUI.color;
            GUI.color = canFlip ? Color.green : Color.gray;
            GUI.Label(new Rect(x, y + 54f, innerWidth, 24f), flipText, _labelStyle);
            GUI.color = oldColor;
        }

        /// <summary>中央上の表示（チームHP・重力の向き・クールタイム・ステート・最後に倒した方法）。</summary>
        private void DrawCenterPanel(Rect area, string directionText, float cooldown, GameState state)
        {
            GUI.Box(area, GUIContent.none);

            float x = area.x + 10f;
            float y = area.y + 6f;
            float innerWidth = area.width - 20f;

            // チーム共有HP（残り少ないときはバーを警告色にする）
            GetTeamHp(out int teamHp, out int teamMaxHp);
            float teamHpRatio = teamMaxHp > 0 ? (float)teamHp / teamMaxHp : 0f;
            Color teamHpColor = teamHpRatio <= TeamHpLowRatio ? WarningColor : TeamHpBarColor;
            GUI.Label(new Rect(x, y, 140f, 22f), $"TEAM HP {teamHp} / {teamMaxHp}", _labelStyle);
            DrawBar(new Rect(x + 145f, y + 5f, innerWidth - 145f, 14f), teamHpRatio, teamHpColor);

            // ここから下は、チームHPの行（高さ 26）の分だけ下げて並べる
            y += 26f;

            // 重力の向き
            GUI.Label(new Rect(x, y, innerWidth, 24f), $"重力: {directionText}", _centerStyle);

            // クールタイムのバー
            GUI.Label(new Rect(x, y + 26f, 80f, 22f), "Cooldown", _labelStyle);
            DrawBar(new Rect(x + 85f, y + 31f, innerWidth - 85f, 14f), cooldown, CooldownBarColor);

            // ステート（撃破数・迎撃数は右上の統計に出す）
            GUI.Label(new Rect(x, y + 50f, innerWidth, 24f), $"State: {state}", _centerStyle);

            // 最後に倒した方法
            if (_lastDefeatTimer > 0f)
            {
                Color oldColor = GUI.color;
                GUI.color = Color.yellow;
                GUI.Label(new Rect(x, y + 76f, innerWidth, 24f), _lastDefeatMessage, _centerStyle);
                GUI.color = oldColor;
            }
        }

        /// <summary>ボスの HP バー。</summary>
        private void DrawBossHpBar(Rect area, int hp, int maxHp)
        {
            DrawDarkBox(area);

            GUI.Label(new Rect(area.x, area.y + 2f, area.width, 24f), $"BOSS HP: {hp} / {maxHp}", _centerStyle);

            float ratio = maxHp > 0 ? (float)hp / maxHp : 0f;
            DrawBar(new Rect(area.x + 20f, area.y + 28f, area.width - 40f, 16f), ratio, BossHpColor);
        }

        /// <summary>画面全体を半透明の黒でおおう（後ろのゲーム画面を暗くする）。</summary>
        private static void DrawOverlay(float width, float height)
        {
            Color oldColor = GUI.color;
            GUI.color = OverlayColor;
            GUI.DrawTexture(new Rect(0f, 0f, width, height), Texture2D.whiteTexture);
            GUI.color = oldColor;
        }

        /// <summary>濃い色の枠を描く（GUI.Box を2回重ねて濃くする）。</summary>
        private static void DrawDarkBox(Rect area)
        {
            GUI.Box(area, GUIContent.none);
            GUI.Box(area, GUIContent.none);
        }

        /// <summary>0〜1 の割合をバーで描く。</summary>
        private static void DrawBar(Rect area, float ratio, Color fillColor)
        {
            Color oldColor = GUI.color;

            // 背景（暗い灰色）
            GUI.color = BarBackgroundColor;
            GUI.DrawTexture(area, Texture2D.whiteTexture);

            // 中身
            GUI.color = fillColor;
            Rect fillArea = new Rect(area.x, area.y, area.width * Mathf.Clamp01(ratio), area.height);
            GUI.DrawTexture(fillArea, Texture2D.whiteTexture);

            GUI.color = oldColor;
        }

        /// <summary>文字の見た目を作る（GUI.skin は OnGUI の中でしか使えないので、ここで作る）。</summary>
        private void CreateStylesIfNeeded()
        {
            if (_labelStyle != null)
            {
                return;
            }

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.fontSize = LabelFontSize;
            _labelStyle.normal.textColor = Color.white;

            _centerStyle = new GUIStyle(_labelStyle);
            _centerStyle.alignment = TextAnchor.MiddleCenter;

            _bannerStyle = new GUIStyle(_centerStyle);
            _bannerStyle.fontSize = BannerFontSize;
            _bannerStyle.fontStyle = FontStyle.Bold;
            _bannerStyle.normal.textColor = BannerTextColor;

            _titleStyle = new GUIStyle(_centerStyle);
            _titleStyle.fontSize = TitleFontSize;
            _titleStyle.fontStyle = FontStyle.Bold;

            _buttonStyle = new GUIStyle(GUI.skin.button);
            _buttonStyle.fontSize = ButtonFontSize;
            _buttonStyle.fontStyle = FontStyle.Bold;
        }
    }
}
