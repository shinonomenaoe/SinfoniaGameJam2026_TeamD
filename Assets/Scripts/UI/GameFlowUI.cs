using GravityGame.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityGame.UI
{
    /// <summary>
    /// タイトル・プレイ中 HUD・クリア・ゲームオーバー・エンドロールの画面（パネル）を切り替える。
    /// ボタンの OnClick から呼べる公開メソッドも用意している。
    /// </summary>
    public class GameFlowUI : MonoBehaviour
    {
        [Header("パネル（どれも任意）")]
        [Tooltip("タイトル画面。")]
        [SerializeField] private GameObject titlePanel;

        [Tooltip("プレイ中の HUD（追跡パート・ボス戦）。")]
        [SerializeField] private GameObject hudPanel;

        [Tooltip("クリア画面。")]
        [SerializeField] private GameObject clearPanel;

        [Tooltip("ゲームオーバー画面。")]
        [SerializeField] private GameObject gameOverPanel;

        [Tooltip("エンドロール（クレジット）画面。")]
        [SerializeField] private GameObject creditsPanel;

        [Header("シーン")]
        [Tooltip("リトライで読み込むシーン名。空なら今のシーンを読み込み直す。")]
        [SerializeField] private string retrySceneName = "";

        [Tooltip("タイトルへ戻るときに読み込むシーン名。空ならシーンを変えずにタイトルステートに戻す。")]
        [SerializeField] private string titleSceneName = "";

        private InGameManager subscribedManager;
        private bool isCreditsOpen;

        private void Start()
        {
            subscribedManager = InGameManager.Instance;
            if (subscribedManager != null)
            {
                subscribedManager.OnStateChanged += HandleStateChanged;
                ShowPanelForState(subscribedManager.CurrentState);
            }
            else
            {
                Debug.LogWarning($"{name}: InGameManager が見つかりません。プレイ中の HUD を表示します。");
                ShowPanelForState(GameState.Chase);
            }
        }

        private void OnDestroy()
        {
            if (subscribedManager != null)
            {
                subscribedManager.OnStateChanged -= HandleStateChanged;
            }
            subscribedManager = null;
        }

        private void HandleStateChanged(GameState previousState, GameState nextState)
        {
            isCreditsOpen = false;
            ShowPanelForState(nextState);
        }

        /// <summary>
        /// ステートに合ったパネルだけを表示する。
        /// </summary>
        private void ShowPanelForState(GameState state)
        {
            bool isPlaying = state == GameState.Chase || state == GameState.Boss;

            SetPanelActive(titlePanel, state == GameState.Title);
            SetPanelActive(hudPanel, isPlaying);
            SetPanelActive(clearPanel, state == GameState.Clear && !isCreditsOpen);
            SetPanelActive(gameOverPanel, state == GameState.GameOver);
            SetPanelActive(creditsPanel, isCreditsOpen);
        }

        // =====================================================================
        // ボタン用の公開メソッド
        // =====================================================================

        /// <summary>「スタート」ボタン：追跡パートを始める。</summary>
        public void OnStartGameClicked()
        {
            if (InGameManager.Instance != null)
            {
                InGameManager.Instance.StartChase();
            }
        }

        /// <summary>「リトライ」ボタン：シーンを読み込み直す。</summary>
        public void OnRetryClicked()
        {
            Time.timeScale = 1f; // ヒットストップ中などで止まったままにならないように戻す

            if (!string.IsNullOrEmpty(retrySceneName))
            {
                SceneManager.LoadScene(retrySceneName);
                return;
            }

            Scene current = SceneManager.GetActiveScene();
            if (current.buildIndex >= 0)
            {
                SceneManager.LoadScene(current.buildIndex);
            }
            else
            {
                Debug.LogWarning($"{name}: 今のシーン「{current.name}」が Build Settings に入っていないため、読み込み直せません。");
            }
        }

        /// <summary>「タイトルへ」ボタン：タイトルシーンへ移動、またはタイトルステートに戻す。</summary>
        public void OnReturnToTitleClicked()
        {
            Time.timeScale = 1f;

            if (!string.IsNullOrEmpty(titleSceneName))
            {
                SceneManager.LoadScene(titleSceneName);
                return;
            }

            isCreditsOpen = false;
            if (InGameManager.Instance != null)
            {
                InGameManager.Instance.ChangeState(GameState.Title);
            }
        }

        /// <summary>「エンドロール」ボタン：クリア画面からエンドロールを表示する。</summary>
        public void OnShowCreditsClicked()
        {
            isCreditsOpen = true;
            SetPanelActive(clearPanel, false);
            SetPanelActive(creditsPanel, true);
        }

        /// <summary>「閉じる」ボタン：エンドロールを閉じて元の画面に戻す。</summary>
        public void OnCloseCreditsClicked()
        {
            isCreditsOpen = false;

            GameState state = GameState.Clear;
            if (InGameManager.Instance != null)
            {
                state = InGameManager.Instance.CurrentState;
            }
            ShowPanelForState(state);
        }

        /// <summary>「ゲーム終了」ボタン：アプリを終了する（エディタではログだけ出す）。</summary>
        public void OnQuitGameClicked()
        {
#if UNITY_EDITOR
            Debug.Log("ゲーム終了ボタンが押されました（エディタでは終了しません）。");
#else
            Application.Quit();
#endif
        }

        /// <summary>パネルの表示を切り替える（null なら何もしない）。</summary>
        private static void SetPanelActive(GameObject panel, bool active)
        {
            if (panel != null && panel.activeSelf != active)
            {
                panel.SetActive(active);
            }
        }
    }
}
