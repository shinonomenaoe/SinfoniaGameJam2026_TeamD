using System.Collections.Generic;
using GravityGame.Boss;
using GravityGame.CameraControl;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Enemies;
using GravityGame.Feedback;
using GravityGame.Gimmicks;
using GravityGame.Gravity;
using GravityGame.Input;
using GravityGame.Mock;
using GravityGame.Player;
using GravityGame.UI;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GravityGame.Editor
{
    /// <summary>
    /// テストプレイ用のシーン（MockPlayScene）を自動で組み立てるエディター拡張。
    /// メニューの「GravityGame → Build Mock Play Scene」から実行する。
    /// 何度実行しても、同じ内容のシーンを作り直す（シーンは上書きされる）。
    ///
    /// 流れ：タイトル → 追跡（逃げるボスを追う）→ ボス戦（ボス部屋）→ クリア / ゲームオーバー
    /// </summary>
    public static class MockSceneBuilder
    {
        // ---- 保存先 ----
        private const string ConfigFolder = "Assets/ScriptableObjects/Mock";
        private const string PrefabFolder = "Assets/Prefabs/Mock";
        private const string SceneFolder = "Assets/Scenes";

        private const string GravityConfigPath = ConfigFolder + "/MockGravityConfig.asset";
        private const string PlayerConfigPath = ConfigFolder + "/MockPlayerConfig.asset";
        private const string GimmickConfigPath = ConfigFolder + "/MockGimmickConfig.asset";
        private const string EnemyConfigPath = ConfigFolder + "/MockEnemyConfig.asset";
        private const string BossConfigPath = ConfigFolder + "/MockBossConfig.asset";

        private const string BulletPrefabPath = PrefabFolder + "/PlayerBulletMock.prefab";
        private const string EnemyPrefabPath = PrefabFolder + "/EnemyMock.prefab";
        private const string DebrisPrefabPath = PrefabFolder + "/GravityDebrisMock.prefab";
        private const string BossProjectilePrefabPath = PrefabFolder + "/BossProjectileMock.prefab";
        private const string DestructibleMissilePrefabPath = PrefabFolder + "/DestructibleMissileMock.prefab";
        private const string FlyingEnemyPrefabPath = PrefabFolder + "/FlyingShooterEnemyMock.prefab";
        private const string AuraMaterialPath = PrefabFolder + "/MockAuraParticle.mat";
        private const string NoFrictionPath = PrefabFolder + "/MockNoFriction.physicsMaterial2D";

        private const string ScenePath = SceneFolder + "/MockPlayScene.unity";

        // 本番でもそのまま使える uGUI の HUD（Canvas）のプレハブ
        private const string UiPrefabFolder = "Assets/Prefabs/UI";
        private const string GameHudCanvasPrefabPath = UiPrefabFolder + "/GameHudCanvas.prefab";

        // 1P・2P のキー割り当てを書いた Input Actions アセット
        private const string InputActionsPath = "Assets/Settings/InputSystem_Actions.inputactions";

        // ---- Unity に入っている 2D 用の図形の画像 ----
        private const string SquareSpritePath =
            "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
        private const string CircleSpritePath =
            "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Circle.png";

        // ---- レイヤー（ProjectSettings を変えずに、Unity に最初からあるレイヤーだけを使う） ----
        // 地形・ギミック・敵・ボスは Default（0番）。
        private const int DefaultLayerMask = 1 << 0;

        // プレイヤーは Ignore Raycast（2番）。
        // ・ギミックの押し潰し（_crushTargetLayers = Default）でプレイヤーが一撃で倒れない
        // ・プレイヤーの接地判定（_groundLayers = Default）で、もう1人を地面と間違えない
        // ・PlayerBullet は「撃った人と同じレイヤー（Default 以外）」を無視するので、味方に当たらない
        private const int PlayerLayer = 2;

        // ---- 色 ----
        private static readonly Color StageColor = new Color(0.22f, 0.26f, 0.33f);
        private static readonly Color BackgroundColor = new Color(0.07f, 0.09f, 0.15f);
        private static readonly Color Player1Color = Color.cyan;
        private static readonly Color Player2Color = new Color(1f, 0.55f, 0.1f);
        private static readonly Color EnemyColor = new Color(0.95f, 0.2f, 0.25f);
        private static readonly Color DebrisColor = new Color(0.55f, 0.45f, 0.95f);
        private static readonly Color BulletColor = new Color(1f, 1f, 0.3f);
        private static readonly Color AuraColor = new Color(0.5f, 0.9f, 1f, 0.8f);
        private static readonly Color BossColor = new Color(0.75f, 0.15f, 0.85f);
        private static readonly Color BossEyeColor = new Color(1f, 1f, 0.6f);
        private static readonly Color BossProjectileColor = new Color(1f, 0.3f, 0.75f);
        private static readonly Color ArenaMarkerColor = new Color(1f, 0.3f, 0.8f, 0.35f);
        // 撃ち落とせるミサイル：外側はオレンジ、中心は明るい黄色（赤紫のボス弾と見分けやすくする）
        private static readonly Color MissileOuterColor = new Color(1f, 0.55f, 0.05f);
        private static readonly Color MissileCoreColor = new Color(1f, 0.95f, 0.35f);
        // 飛行敵（ドローン）：マゼンタの胴体に、オレンジのプロペラ
        private static readonly Color DroneBodyColor = new Color(0.95f, 0.15f, 0.6f);
        private static readonly Color DroneRotorColor = new Color(1f, 0.6f, 0.15f);
        private static readonly Color DroneEyeColor = new Color(1f, 1f, 0.85f);

        // ---- 描画の順番（大きいほど手前） ----
        private const int StageOrder = 0;
        private const int AuraOrder = 1;
        private const int GimmickOrder = 2;
        private const int EnemyOrder = 3;
        private const int PlayerOrder = 4;
        private const int BossOrder = 4;
        private const int BulletOrder = 6;

        // ---- 撃ち落とせるミサイル ----
        private const float MissileDiameter = 0.75f;      // 通常のボス弾（0.5）よりひと回り大きくする
        private const float MissileCoreScale = 0.5f;      // 中心の黄色い丸の大きさ（外側の丸に対する割合）
        private const int MissileMaxHp = 1;               // プレイヤーの通常弾 1 発で撃ち落とせる

        // ---- 飛行敵（ドローン） ----
        private const int FlyingEnemyMaxHp = 3;
        private const float FlyingEnemyFireInterval = 2.0f;
        private const float FlyingEnemyHoverAmplitude = 0.5f; // 天井や床にぶつからないよう、ふわふわの幅は控えめにする
        private const float FlyingEnemyBodyRadius = 0.45f;

        // ---- ボス（逃走中の反撃） ----
        private const float BossChaseAttackInterval = 2.2f;

        // ---- uGUI の HUD ----
        private const float UiReferenceWidth = 1920f;     // この画面サイズを基準に配置する
        private const float UiReferenceHeight = 1080f;
        private const int HudSortingOrder = 10;           // ほかの Canvas より手前に出す
        private const int PreviewHealthIconCount = 6;     // エディタで見えるように最初から並べておく HP アイコンの数

        // UI の色（#RRGGBB はデザインの色指定と同じ値）
        private static readonly Color UiPanelColor = new Color(0.05f, 0.08f, 0.18f, 0.72f);       // 半透明ダークネイビー
        private static readonly Color UiWindowColor = new Color(0.06f, 0.09f, 0.2f, 0.95f);       // タイトルやリザルトの窓
        private static readonly Color UiInnerPanelColor = new Color(0f, 0f, 0f, 0.4f);            // 窓の中の暗い枠
        private static readonly Color UiDimColor = new Color(0f, 0f, 0f, 0.62f);                  // 画面全体を暗くする幕
        private static readonly Color UiGaugeBackgroundColor = new Color(0.1f, 0.1f, 0.15f, 0.9f); // ゲージの空の部分
        private static readonly Color HealthIconColor = new Color32(0x4C, 0xEB, 0x73, 0xFF);      // #4CEB73 鮮やかな緑
        private static readonly Color GravityIconColor = Color.cyan;
        private static readonly Color FlipIndicatorColor = new Color(0.3f, 1f, 0.4f, 1f);         // 反転できる色（HudPresenter と同じ）
        private static readonly Color GravityCooldownColor = new Color32(0xA8, 0x78, 0xFF, 0xFF); // #A878FF 紫
        private static readonly Color BossHpFrameColor = new Color(0.08f, 0.04f, 0.1f, 0.85f);
        private static readonly Color BossHpFillColor = new Color32(0xF2, 0x26, 0x8C, 0xFF);      // #F2268C マゼンタ
        private static readonly Color WarningBackgroundColor = new Color(0.35f, 0.02f, 0.02f, 0.75f); // 赤黒
        private static readonly Color WarningTextColor = new Color32(0xFF, 0x66, 0x22, 0xFF);     // #FF6622 警告オレンジ
        private static readonly Color WarningGaugeColor = new Color32(0xFF, 0x59, 0x1A, 0xFF);    // #FF591A 警告オレンジ
        private static readonly Color StatsInterceptedColor = new Color(0.6f, 0.95f, 1f);          // ライトシアン
        private static readonly Color BannerTextColor = new Color32(0xFF, 0xD9, 0x33, 0xFF);      // #FFD933 黄色
        private static readonly Color ConceptTextColor = new Color(0.7f, 0.9f, 1f);                // 薄い水色
        private static readonly Color StartButtonColor = new Color(0.2f, 0.85f, 0.95f);            // シアン系
        private static readonly Color RetryButtonColor = new Color(0.95f, 0.75f, 0.2f);
        private static readonly Color ButtonLabelColor = new Color(0.05f, 0.05f, 0.1f);            // ボタンの文字（濃い色）
        private static readonly Color GameOverTitleColor = new Color32(0xFF, 0x55, 0x55, 0xFF);   // #FF5555 赤
        private static readonly Color TextOutlineColor = new Color(0f, 0f, 0f, 0.8f);

        // UI のアンカー（親のどこを基準に置くか）
        private static readonly Vector2 AnchorTopLeft = new Vector2(0f, 1f);
        private static readonly Vector2 AnchorTopCenter = new Vector2(0.5f, 1f);
        private static readonly Vector2 AnchorTopRight = new Vector2(1f, 1f);
        private static readonly Vector2 AnchorCenter = new Vector2(0.5f, 0.5f);
        private static readonly Vector2 AnchorBottomCenter = new Vector2(0.5f, 0f);

        // 組み立て中に使う素材（BuildMockPlayScene の最初で読み込む）
        private static Sprite s_squareSprite;
        private static Sprite s_circleSprite;
        private static Material s_spriteMaterial;
        private static Material s_auraMaterial;
        private static PhysicsMaterial2D s_noFrictionMaterial;
        private static GimmickConfig s_gimmickConfig;
        private static InputActionAsset s_inputActions;
        private static Sprite s_uiSprite;      // UI の四角い枠（Unity 標準の UISprite）
        private static Font s_uiFont;          // UI の文字のフォント（Unity 標準）

        // 設定アセットに値を入れた項目の名前（入れ忘れのチェックに使う）
        private static readonly HashSet<string> s_writtenPropertyNames = new HashSet<string>();

        [MenuItem("GravityGame/Build Mock Play Scene")]
        public static void BuildMockPlayScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("プレイ中はシーンを作れません。プレイを止めてからもう一度実行してください。");
                return;
            }

            // 今開いているシーンに未保存の変更があれば、保存するか聞く（キャンセルなら中止）
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Debug.Log("Mock シーンの作成をキャンセルしました。");
                return;
            }

            // ---- 1. 新しい空のシーン ----
            // 先にシーンを作る。NewScene は使っていないアセットをメモリから外すので、
            // 後から作ると、下で読み込んだ設定やプレハブへの参照が切れてしまう。
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---- 2. フォルダ ----
            CreateFolderIfMissing(ConfigFolder);
            CreateFolderIfMissing(PrefabFolder);
            CreateFolderIfMissing(SceneFolder);
            CreateFolderIfMissing(UiPrefabFolder);

            // ---- 3. 調整値（ScriptableObject） ----
            // 毎回すべての項目にテスト用の値を入れ直す（項目名が変わっても、古い値や初期値が残らないようにする）
            GravityConfig gravityConfig = BuildGravityConfig();
            PlayerConfig playerConfig = BuildPlayerConfig();
            s_gimmickConfig = BuildGimmickConfig();
            EnemyConfig enemyConfig = BuildEnemyConfig();
            BossConfig bossConfig = BuildBossConfig();

            // ---- 4. 見た目の素材 ----
            LoadVisualAssets();

            // ---- 5. プレハブ（弾・敵・瓦礫・ボスの弾・撃ち落とせるミサイル・飛行敵） ----
            PlayerBullet bulletPrefab = BuildBulletPrefab();
            EnemyController enemyPrefab = BuildEnemyPrefab(enemyConfig);
            GravityDebris debrisPrefab = BuildDebrisPrefab();
            BossProjectile bossProjectilePrefab = BuildBossProjectilePrefab();
            BossProjectile missilePrefab = BuildDestructibleMissilePrefab();
            BuildFlyingEnemyPrefab(missilePrefab);

            // ---- 6. ステージ ----
            BuildStage();

            // ---- 7. プレイヤー ----
            PlayerController player1 = BuildPlayer("Player1", PlayerId.Player1, new Vector3(-15f, -4.3f, 0f),
                Player1Color, playerConfig, bulletPrefab);
            PlayerController player2 = BuildPlayer("Player2", PlayerId.Player2, new Vector3(-12.5f, -4.3f, 0f),
                Player2Color, playerConfig, bulletPrefab);

            // 2人をつなぐ紐（離れすぎると引き戻す。壁は貫通する）
            BuildPlayerTether(player1, player2);

            StagePalette.BuildCourse();

            // ---- 9. ボス ----
            BossController boss = BuildBoss(bossConfig, enemyPrefab, debrisPrefab, bossProjectilePrefab,
                missilePrefab, out SpriteRenderer bossBodyRenderer);

            // ---- 10. カメラ ----
            CoopCameraController coopCamera = BuildCamera(player1, player2);

            // ---- 11. ボス部屋の入口 ----
            BuildBossArenaTrigger(boss, coopCamera, bossBodyRenderer);

            // ---- 12. マネージャーと HUD ----
            GravityCrate[] crates = System.Array.Empty<GravityCrate>();
            BuildManagers(gravityConfig, boss, crates);

            // ---- 13. 保存 ----
            AssetDatabase.SaveAssets();
            bool isSaved = EditorSceneManager.SaveScene(scene, ScenePath);

            Debug.Log(
                "[MockSceneBuilder] Mock シーンを作りました。\n" +
                $"  シーン: {ScenePath}（保存{(isSaved ? "成功" : "失敗")}）\n" +
                $"  設定: {ConfigFolder} に Gravity / Player / Gimmick / Enemy / Boss の5つ\n" +
                $"  プレハブ: {BulletPrefabPath}, {EnemyPrefabPath}, {DebrisPrefabPath}, {BossProjectilePrefabPath},\n" +
                $"            {DestructibleMissilePrefabPath}, {FlyingEnemyPrefabPath}\n" +
                $"  HUD: {GameHudCanvasPrefabPath}（イラストはプレハブの Image の Source Image で差し替え）\n" +
                "  Players 2 / Boss 1 / Course 01-04\n" +
                "  ▶ Play → Space / Enter でスタート。R キーでリセット。");
        }

        // =====================================================================
        // 準備
        // =====================================================================

        /// <summary>フォルダが無ければ、親フォルダから順番に作る。</summary>
        private static void CreateFolderIfMissing(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(folderPath).Replace('\\', '/');
            string folderName = System.IO.Path.GetFileName(folderPath);
            CreateFolderIfMissing(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        /// <summary>アセットを読み込む。無ければ新しく作る。</summary>
        private static T LoadOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        /// <summary>重力の設定を作り、テスト用の値をすべての項目に入れる。</summary>
        private static GravityConfig BuildGravityConfig()
        {
            GravityConfig config = LoadOrCreateAsset<GravityConfig>(GravityConfigPath);
            SerializedObject so = BeginConfig(config);
            SetFloat(so, "_gravityStrength", 12f);
            SetFloat(so, "_maxFallSpeed", 14f);
            SetFloat(so, "_flipCooldown", 1.0f);
            SetFloat(so, "_flipImpulse", 2.0f);
            EndConfig(so);
            return config;
        }

        /// <summary>プレイヤーの設定を作り、テスト用の値をすべての項目に入れる。</summary>
        private static PlayerConfig BuildPlayerConfig()
        {
            PlayerConfig config = LoadOrCreateAsset<PlayerConfig>(PlayerConfigPath);
            SerializedObject so = BeginConfig(config);
            SetFloat(so, "_moveSpeed", 7.0f);
            SetFloat(so, "_airControlRate", 0.85f);
            SetFloat(so, "_jumpForce", 9.5f);
            SetFloat(so, "_groundCheckDistance", 0.15f);
            SetInt(so, "_maxHp", 5);
            SetFloat(so, "_invincibleDuration", 1.0f);
            // 長押しのオート連射を気持ちよくするため、間隔を短く・弾を速くする
            SetFloat(so, "_normalFireInterval", 0.14f);
            SetFloat(so, "_normalBulletSpeed", 18.0f);
            SetInt(so, "_normalDamage", 1);
            SetFloat(so, "_chargeRequiredTime", 0.8f);
            SetFloat(so, "_chargeBulletSpeed", 20.0f);
            SetInt(so, "_chargeDamage", 4);
            SetFloat(so, "_chargeBulletScale", 1.8f);
            EndConfig(so);
            return config;
        }

        /// <summary>ギミックの設定を作り、テスト用の値をすべての項目に入れる。</summary>
        private static GimmickConfig BuildGimmickConfig()
        {
            GimmickConfig config = LoadOrCreateAsset<GimmickConfig>(GimmickConfigPath);
            SerializedObject so = BeginConfig(config);
            SetFloat(so, "_gravityMultiplier", 1.25f);
            // 短い距離の落下でも押し潰せるように、本番の初期値（4.5）より少しだけゆるくする
            SetFloat(so, "_crushMinSpeed", 3.5f);
            SetInt(so, "_crushDamage", 999);
            SetFloat(so, "_crushKnockback", 8.0f);
            SetInt(so, "_breakableWallMaxHp", 3);
            SetFloat(so, "_debrisLifeTime", 12.0f);
            EndConfig(so);
            return config;
        }

        /// <summary>敵の設定を作り、テスト用の値をすべての項目に入れる。</summary>
        private static EnemyConfig BuildEnemyConfig()
        {
            EnemyConfig config = LoadOrCreateAsset<EnemyConfig>(EnemyConfigPath);
            SerializedObject so = BeginConfig(config);
            SetInt(so, "_maxHp", 3);
            SetFloat(so, "_moveSpeed", 2.0f);
            SetFloat(so, "_gravityMultiplier", 1.0f);
            SetFloat(so, "_patrolDistance", 3.0f);
            SetFloat(so, "_wallCheckDistance", 0.6f);
            SetInt(so, "_contactDamage", 1);
            SetFloat(so, "_contactKnockback", 6.0f);
            SetFloat(so, "_crushFlySpeed", 14.0f);
            SetFloat(so, "_crushSpinSpeed", 720.0f);
            SetFloat(so, "_crushDestroyDelay", 0.6f);
            EndConfig(so);
            return config;
        }

        /// <summary>ボスの設定を作り、テスト用の値をすべての項目に入れる。</summary>
        private static BossConfig BuildBossConfig()
        {
            BossConfig config = LoadOrCreateAsset<BossConfig>(BossConfigPath);
            SerializedObject so = BeginConfig(config);
            // 連射が速くなったので、逃走中から撃ち続けてボス戦でちょうどトドメを刺せる量にする
            SetInt(so, "_maxHp", 70);
            SetFloat(so, "_chaseMoveSpeed", 5.5f);
            SetFloat(so, "_bossLostTimeout", 8.0f);
            SetFloat(so, "_spawnInterval", 4.5f);
            SetFloat(so, "_attackInterval", 2.2f);
            EndConfig(so);
            return config;
        }

        /// <summary>図形の画像・マテリアルなど、見た目に使う素材を読み込む（無ければ作る）。</summary>
        private static void LoadVisualAssets()
        {
            // 2D Sprite パッケージの図形を使う。入っていなければ、Unity 内蔵の UI 用画像で代用する
            s_squareSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SquareSpritePath);
            if (s_squareSprite == null)
            {
                s_squareSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            }

            s_circleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CircleSpritePath);
            if (s_circleSprite == null)
            {
                s_circleSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            }
            if (s_circleSprite == null)
            {
                s_circleSprite = s_squareSprite;
            }

            // スプライト用の光の影響を受けないマテリアル（ライトが無くてもはっきり見える）
            s_spriteMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            // 重力オーラのパーティクル用マテリアル
            s_auraMaterial = AssetDatabase.LoadAssetAtPath<Material>(AuraMaterialPath);
            if (s_auraMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    s_auraMaterial = new Material(shader);
                    if (s_circleSprite != null)
                    {
                        s_auraMaterial.mainTexture = s_circleSprite.texture; // 丸い粒にする
                    }
                    AssetDatabase.CreateAsset(s_auraMaterial, AuraMaterialPath);
                }
                else
                {
                    s_auraMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Particle.mat");
                }
            }

            // プレイヤー用の摩擦ゼロの物理マテリアル（空中で壁に張り付かないようにする）
            s_noFrictionMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionPath);
            if (s_noFrictionMaterial == null)
            {
                s_noFrictionMaterial = new PhysicsMaterial2D("MockNoFriction");
                s_noFrictionMaterial.friction = 0f;
                s_noFrictionMaterial.bounciness = 0f;
                AssetDatabase.CreateAsset(s_noFrictionMaterial, NoFrictionPath);
            }

            // 1P・2P の入力に使う Input Actions アセット
            s_inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);

            // uGUI 用の Unity 標準の素材（無ければ 2D の図形で代用する）
            s_uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            if (s_uiSprite == null)
            {
                s_uiSprite = s_squareSprite;
            }

            s_uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (s_uiFont == null)
            {
                s_uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
        }

        // =====================================================================
        // 見た目の部品
        // =====================================================================

        /// <summary>
        /// スプライトを表示するオブジェクトを作る。
        /// 画像の元の大きさに関係なく、ワールドでちょうど size の大きさになるよう Scale を合わせる。
        /// </summary>
        private static GameObject CreateSpriteObject(string name, Transform parent, Vector3 localPosition,
            Vector2 size, Color color, Sprite sprite, int sortingOrder)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;

            SpriteRenderer spriteRenderer = go.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = sprite;
            spriteRenderer.color = color;
            spriteRenderer.sortingOrder = sortingOrder;
            if (s_spriteMaterial != null)
            {
                spriteRenderer.sharedMaterial = s_spriteMaterial;
            }

            Vector2 spriteSize = GetSpriteSize(sprite);
            go.transform.localScale = new Vector3(size.x / spriteSize.x, size.y / spriteSize.y, 1f);
            return go;
        }

        /// <summary>スプライトの元の大きさ（ワールド単位）。読めなければ 1x1。</summary>
        private static Vector2 GetSpriteSize(Sprite sprite)
        {
            if (sprite == null || sprite.bounds.size.x <= 0f || sprite.bounds.size.y <= 0f)
            {
                return Vector2.one;
            }
            return sprite.bounds.size;
        }

        /// <summary>オブジェクトと、その子どもすべてのレイヤーを変える。</summary>
        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        // =====================================================================
        // プレハブ
        // =====================================================================

        /// <summary>
        /// 丸い弾の見た目と当たり判定を作る（プレイヤーの弾とボスの弾で共通）。
        /// 当たり判定はトリガーにする。
        /// </summary>
        private static GameObject CreateRoundProjectileObject(string name, Color color, float diameter)
        {
            GameObject go = new GameObject(name);

            SpriteRenderer spriteRenderer = go.AddComponent<SpriteRenderer>();
            spriteRenderer.sprite = s_circleSprite;
            spriteRenderer.color = color;
            spriteRenderer.sortingOrder = BulletOrder;
            if (s_spriteMaterial != null)
            {
                spriteRenderer.sharedMaterial = s_spriteMaterial;
            }

            // 見た目の直径が diameter になるように Scale を決める
            Vector2 spriteSize = GetSpriteSize(s_circleSprite);
            float scale = diameter / spriteSize.x;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            // 半径は「画像の大きさ × 0.4」（Circle 画像なら 0.4）
            CircleCollider2D circle = go.AddComponent<CircleCollider2D>();
            circle.isTrigger = true;
            circle.radius = 0.4f * spriteSize.x;

            return go;
        }

        /// <summary>プレイヤーの弾のプレハブを作る（すでにあれば上書きする）。</summary>
        private static PlayerBullet BuildBulletPrefab()
        {
            GameObject go = CreateRoundProjectileObject("PlayerBulletMock", BulletColor, 0.35f);

            PlayerBullet bullet = go.AddComponent<PlayerBullet>();
            SerializedObject so = new SerializedObject(bullet);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, BulletPrefabPath);
            Object.DestroyImmediate(go);
            return prefab.GetComponent<PlayerBullet>();
        }

        /// <summary>ボスの弾のプレハブを作る（すでにあれば上書きする）。</summary>
        private static BossProjectile BuildBossProjectilePrefab()
        {
            GameObject go = CreateRoundProjectileObject("BossProjectileMock", BossProjectileColor, 0.5f);

            BossProjectile projectile = go.AddComponent<BossProjectile>();
            SerializedObject so = new SerializedObject(projectile);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, BossProjectilePrefabPath);
            Object.DestroyImmediate(go);
            return prefab.GetComponent<BossProjectile>();
        }

        /// <summary>
        /// プレイヤーの弾で撃ち落とせるミサイルのプレハブを作る（すでにあれば上書きする）。
        /// 赤紫のボス弾と見分けられるよう、オレンジの丸の中に黄色い丸を重ねた、やや大きめの見た目にする。
        /// </summary>
        private static BossProjectile BuildDestructibleMissilePrefab()
        {
            GameObject go = CreateRoundProjectileObject("DestructibleMissileMock", MissileOuterColor, MissileDiameter);

            // 中心の黄色い丸（親の Scale を引き継ぐので、割合だけ指定すればよい）
            GameObject core = new GameObject("Core");
            core.transform.SetParent(go.transform, false);
            core.transform.localScale = new Vector3(MissileCoreScale, MissileCoreScale, 1f);
            SpriteRenderer coreRenderer = core.AddComponent<SpriteRenderer>();
            coreRenderer.sprite = s_circleSprite;
            coreRenderer.color = MissileCoreColor;
            coreRenderer.sortingOrder = BulletOrder + 1;
            if (s_spriteMaterial != null)
            {
                coreRenderer.sharedMaterial = s_spriteMaterial;
            }

            BossProjectile projectile = go.AddComponent<BossProjectile>();
            SerializedObject so = new SerializedObject(projectile);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            SetBool(so, "_isDestructible", true);
            SetInt(so, "_maxHp", MissileMaxHp);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, DestructibleMissilePrefabPath);
            Object.DestroyImmediate(go);
            return prefab.GetComponent<BossProjectile>();
        }

        /// <summary>
        /// 空中に浮かんで弾を撃つ飛行敵（ドローン）のプレハブを作る（すでにあれば上書きする）。
        /// 構成：FlyingShooterEnemyMock（物理・射撃）→ VisualRoot（プレイヤーの方向で左右反転）
        ///       → Body / Rotor / Eye / FirePoint
        /// </summary>
        private static FlyingShooterEnemy BuildFlyingEnemyPrefab(BossProjectile missilePrefab)
        {
            GameObject root = new GameObject("FlyingShooterEnemyMock");

            // 重力を受けず、自分で上下にふわふわ動く（FlyingShooterEnemy の Awake でも Kinematic にしている）
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            CircleCollider2D circle = root.AddComponent<CircleCollider2D>();
            circle.radius = FlyingEnemyBodyRadius;

            FlyingShooterEnemy enemy = root.AddComponent<FlyingShooterEnemy>();

            // 見た目（丸い胴体＋上にプロペラ＋前を向いた目）
            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, new Vector2(0.9f, 0.9f), DroneBodyColor,
                s_circleSprite, EnemyOrder);
            CreateSpriteObject("Rotor", visualRoot, new Vector3(0f, 0.55f, 0f), new Vector2(1.3f, 0.15f),
                DroneRotorColor, s_squareSprite, EnemyOrder + 1);
            CreateSpriteObject("Eye", visualRoot, new Vector3(0.22f, 0.05f, 0f), new Vector2(0.3f, 0.25f),
                DroneEyeColor, s_squareSprite, EnemyOrder + 1);

            // 弾が出る位置（体の当たり判定の外。VisualRoot の子なので、向きに合わせて左右が入れ替わる）
            Transform firePoint = new GameObject("FirePoint").transform;
            firePoint.SetParent(visualRoot, false);
            firePoint.localPosition = new Vector3(0.65f, 0f, 0f);

            SerializedObject so = new SerializedObject(enemy);
            SetInt(so, "_maxHp", FlyingEnemyMaxHp);
            SetFloat(so, "_hoverAmplitude", FlyingEnemyHoverAmplitude);
            SetFloat(so, "_fireInterval", FlyingEnemyFireInterval);
            SetObject(so, "_projectilePrefab", missilePrefab);
            SetObject(so, "_firePoint", firePoint);
            SetBool(so, "_shouldShootDestructible", true);
            SetObject(so, "_visualRoot", visualRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, FlyingEnemyPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<FlyingShooterEnemy>();
        }

        /// <summary>
        /// 雑魚敵のプレハブを作る（すでにあれば上書きする）。
        /// 構成：EnemyMock（物理・動き）→ VisualRoot（向きと上下で反転する）→ Body / FacingMarker
        /// </summary>
        private static EnemyController BuildEnemyPrefab(EnemyConfig enemyConfig)
        {
            GameObject root = new GameObject("EnemyMock");

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f; // 重力は GravityBody2D がかける
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.9f, 0.9f);

            root.AddComponent<GravityBody2D>();
            EnemyController enemy = root.AddComponent<EnemyController>();

            // 見た目（EnemyController がこの Scale をひっくり返して、向きと上下を表す）
            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, new Vector2(0.9f, 0.9f), EnemyColor, s_squareSprite,
                EnemyOrder);
            CreateSpriteObject("FacingMarker", visualRoot, new Vector3(0.3f, 0.2f, 0f), new Vector2(0.25f, 0.2f),
                Color.white, s_squareSprite, EnemyOrder + 1);

            SerializedObject so = new SerializedObject(enemy);
            SetObject(so, "_config", enemyConfig);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            SetObject(so, "_visualRoot", visualRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, EnemyPrefabPath);
            Object.DestroyImmediate(root);
            return prefab.GetComponent<EnemyController>();
        }

        /// <summary>ボスが降らせる瓦礫のプレハブを作る（すでにあれば上書きする）。</summary>
        private static GravityDebris BuildDebrisPrefab()
        {
            GravityDebris debris = BuildGimmick<GravityDebris>("GravityDebrisMock", null, Vector3.zero,
                new Vector2(1.2f, 1.2f), DebrisColor, 1.2f);

            // ボスがたくさん出すので、時間がたったら消えるようにする
            SerializedObject so = new SerializedObject(debris);
            SetBool(so, "_shouldUseLifeTime", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(debris.gameObject, DebrisPrefabPath);
            Object.DestroyImmediate(debris.gameObject);
            return prefab.GetComponent<GravityDebris>();
        }

        // =====================================================================
        // ステージ
        // =====================================================================

        /// <summary>
        /// 床・天井・壁・足場を作る。
        /// 1本のつながったステージ：X = -20 〜 +72（追跡エリア -20 〜 +42、ボス部屋 +44 〜 +72）。
        /// </summary>
        private static void BuildStage()
        {
            Transform stage = new GameObject("Stage").transform;

            // 外枠（床の上面 Y = -5.5、天井の下面 Y = +5.5）
            CreateBlock("Floor", stage, new Vector3(26f, -6f, 0f), new Vector2(96f, 1f));
            CreateBlock("Ceiling", stage, new Vector3(26f, 6f, 0f), new Vector2(96f, 1f));
            CreateBlock("LeftWall", stage, new Vector3(-20.5f, 0f, 0f), new Vector2(1f, 13f));
            CreateBlock("RightWall", stage, new Vector3(72.5f, 0f, 0f), new Vector2(1f, 13f));
            // ボス部屋の入口の目印（当たり判定なし。見た目だけの半透明の線）
            CreateSpriteObject("BossArena_EntranceMarker", stage, new Vector3(44f, 0f, 0f), new Vector2(0.25f, 11f),
                ArenaMarkerColor, s_squareSprite, StageOrder);
        }

        /// <summary>動かない地形のブロックを1つ作る。</summary>
        private static void CreateBlock(string name, Transform parent, Vector3 position, Vector2 size)
        {
            GameObject block = CreateSpriteObject(name, parent, position, size, StageColor, s_squareSprite, StageOrder);
            block.AddComponent<BoxCollider2D>(); // スプライトの大きさに自動で合う
        }

        // =====================================================================
        // プレイヤー・敵・ギミック
        // =====================================================================

        /// <summary>
        /// プレイヤーを1人作る。
        /// 構成：Player（物理・操作）→ VisualRoot（向きと上下で反転する）→ Body / FacingMarker / FirePoint
        /// </summary>
        private static PlayerController BuildPlayer(string name, PlayerId id, Vector3 position, Color color,
            PlayerConfig config, PlayerBullet bulletPrefab)
        {
            GameObject root = new GameObject(name);
            root.transform.position = position;

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f; // 重力は GravityBody2D がかける
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = new Vector2(0.9f, 1.3f);
            box.sharedMaterial = s_noFrictionMaterial;

            root.AddComponent<GravityBody2D>();
            LocalCoopInputHandler input = root.AddComponent<LocalCoopInputHandler>();
            PlayerController player = root.AddComponent<PlayerController>();

            // 見た目（PlayerController がこの Scale をひっくり返して、向きと上下を表す）
            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);

            CreateSpriteObject("Body", visualRoot, Vector3.zero, new Vector2(0.9f, 1.3f), color, s_squareSprite,
                PlayerOrder);
            // 顔の向きが分かる白い目印（右上に付ける。左を向くと左上、天井に立つと下側に来る）
            CreateSpriteObject("FacingMarker", visualRoot, new Vector3(0.35f, 0.25f, 0f), new Vector2(0.3f, 0.22f),
                Color.white, s_squareSprite, PlayerOrder + 1);

            Transform firePoint = new GameObject("FirePoint").transform;
            firePoint.SetParent(visualRoot, false);
            firePoint.localPosition = new Vector3(0.7f, 0f, 0f);

            // private な [SerializeField] は SerializedObject を通して設定する
            SerializedObject inputSo = new SerializedObject(input);
            SetEnum(inputSo, "_playerId", (int)id);
            SetObject(inputSo, "_inputActions", s_inputActions);
            inputSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject playerSo = new SerializedObject(player);
            SetEnum(playerSo, "_playerId", (int)id);
            SetObject(playerSo, "_config", config);
            SetObject(playerSo, "_visualRoot", visualRoot);
            SetObject(playerSo, "_firePoint", firePoint);
            SetObject(playerSo, "_bulletPrefab", bulletPrefab);
            SetLayerMask(playerSo, "_groundLayers", DefaultLayerMask);
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            // プレイヤーは子どもも含めて Ignore Raycast レイヤーにする（理由は PlayerLayer のコメント参照）
            SetLayerRecursively(root, PlayerLayer);

            return player;
        }

        /// <summary>
        /// 2人のプレイヤーをつなぐ紐（PlayerTether）を作る。
        /// 距離や見た目は PlayerTether の初期値をそのまま使い、2人の参照だけを入れる。
        /// </summary>
        private static PlayerTether BuildPlayerTether(PlayerController player1, PlayerController player2)
        {
            GameObject tetherGo = new GameObject("PlayerTether");
            tetherGo.AddComponent<LineRenderer>();
            PlayerTether tether = tetherGo.AddComponent<PlayerTether>();

            SerializedObject so = new SerializedObject(tether);
            SetObject(so, "_player1", player1);
            SetObject(so, "_player2", player2);
            so.ApplyModifiedPropertiesWithoutUndo();

            return tether;
        }

        /// <summary>
        /// 重力で動くギミック（箱・瓦礫・崩れる壁）を1つ作る。
        /// T には GravityCrate / GravityDebris / BreakableWall のどれかを指定する。
        /// </summary>
        private static T BuildGimmick<T>(string name, Transform parent, Vector3 position, Vector2 size, Color color,
            float mass) where T : GravityObjectBase
        {
            GameObject go = CreateSpriteObject(name, parent, position, size, color, s_squareSprite, GimmickOrder);

            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.mass = mass;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            go.AddComponent<BoxCollider2D>();
            go.AddComponent<GravityBody2D>();
            T gimmick = go.AddComponent<T>();

            ParticleSystem aura = CreateGravityAura(go.transform);

            SerializedObject so = new SerializedObject(gimmick);
            SetObject(so, "_config", s_gimmickConfig);
            SetLayerMask(so, "_crushTargetLayers", DefaultLayerMask);
            SetObject(so, "_gravityAuraParticle", aura);
            so.ApplyModifiedPropertiesWithoutUndo();

            return gimmick;
        }

        /// <summary>
        /// 「重力で動かせる物」だと分かるように、周りにキラキラした粒を出すパーティクルを作る。
        /// </summary>
        private static ParticleSystem CreateGravityAura(Transform parent)
        {
            GameObject go = new GameObject("GravityAura");
            go.transform.SetParent(parent, false);

            ParticleSystem particle = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = particle.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = 0.9f;
            main.startSpeed = 0.5f;
            main.startSize = 0.15f;
            main.startColor = AuraColor;
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // 親の Scale は「出てくる範囲」だけに使い、粒の大きさは変えない
            main.scalingMode = ParticleSystemScalingMode.Shape;

            ParticleSystem.EmissionModule emission = particle.emission;
            emission.rateOverTime = 15f;

            // 物の形（四角）より少し大きい範囲から、いろいろな向きに出す
            ParticleSystem.ShapeModule shape = particle.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.2f, 1.2f, 0f);
            shape.randomDirectionAmount = 1f;

            // だんだん透明にして消す
            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = particle.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = s_auraMaterial;
            particleRenderer.sortingOrder = AuraOrder; // 物の後ろに出して、ふちが光って見えるようにする

            return particle;
        }

        // =====================================================================
        // ボス
        // =====================================================================

        /// <summary>
        /// ボスを作る。
        /// 構成：Boss（物理・動き）→ VisualRoot（進む向きで左右反転）→ Body / Eye、SpawnPoint、FirePoint
        /// 逃げる道すじ（ChaseWaypoints）とボス戦の巡回地点（BattleWaypoints）も作る。
        /// </summary>
        private static BossController BuildBoss(BossConfig bossConfig, EnemyController enemyPrefab,
            GravityDebris debrisPrefab, BossProjectile projectilePrefab, BossProjectile destructibleProjectilePrefab,
            out SpriteRenderer bodyRenderer)
        {
            GameObject root = new GameObject("Boss");
            root.transform.position = new Vector3(-5.5f, 1.8f, 0f);

            // ボスは自分で決まった道すじを動くので Kinematic（重力や押し合いで動かない）
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = new Vector2(2.2f, 2.2f);
            box.isTrigger = false;

            BossController boss = root.AddComponent<BossController>();

            // 見た目
            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            GameObject body = CreateSpriteObject("Body", visualRoot, Vector3.zero, new Vector2(2.2f, 2.2f), BossColor,
                s_squareSprite, BossOrder);
            CreateSpriteObject("Eye", visualRoot, new Vector3(0.55f, 0.35f, 0f), new Vector2(0.5f, 0.4f),
                BossEyeColor, s_squareSprite, BossOrder + 1);
            bodyRenderer = body.GetComponent<SpriteRenderer>();

            // 敵や瓦礫を出す位置（ボスの当たり判定の外にして、出てすぐ重ならないようにする）
            Transform spawnPoint = new GameObject("SpawnPoint").transform;
            spawnPoint.SetParent(root.transform, false);
            spawnPoint.localPosition = new Vector3(-1.8f, -0.8f, 0f);

            // 弾が出る位置
            Transform firePoint = new GameObject("FirePoint").transform;
            firePoint.SetParent(root.transform, false);
            firePoint.localPosition = new Vector3(-1.3f, 0f, 0f);

            // 道すじ（ボスの子どもにすると一緒に動いてしまうので、別のオブジェクトにまとめる）
            Transform waypointRoot = new GameObject("BossWaypoints").transform;
            Transform[] chaseWaypoints = CreateWaypoints("ChaseWaypoints", waypointRoot, new[]
            {
                new Vector2(-5.5f, 1.8f),
                new Vector2(5f, 2.5f),
                new Vector2(16f, 1.0f),
                new Vector2(28f, 2.5f),
                new Vector2(40f, 1.2f),
                new Vector2(63f, 1.8f),
            });
            Transform[] battleWaypoints = CreateWaypoints("BattleWaypoints", waypointRoot, new[]
            {
                new Vector2(66f, 2.8f),
                new Vector2(66f, -1.2f),
                new Vector2(59f, 2.8f),
                new Vector2(59f, -1.2f),
            });

            SerializedObject so = new SerializedObject(boss);
            SetObject(so, "_config", bossConfig);
            SetObject(so, "_visualRoot", visualRoot);
            SetBool(so, "_canTakeDamageInChase", true);
            SetInt(so, "_crushDamage", 6);
            SetObjectArray(so, "_chaseWaypoints", chaseWaypoints);
            // 最後の地点ではボス戦に入らず、プレイヤーがボス部屋に入るのを待つ（BossArenaTrigger で始める）
            SetBool(so, "_shouldAutoEnterBattleAtLastWaypoint", false);
            SetObject(so, "_enemyPrefab", enemyPrefab);
            SetObject(so, "_debrisPrefab", debrisPrefab);
            SetObject(so, "_spawnPoint", spawnPoint);
            SetInt(so, "_maxSpawnedEnemies", 3);
            SetObjectArray(so, "_battleWaypoints", battleWaypoints);
            SetFloat(so, "_battleMoveSpeed", 3.2f);
            SetObject(so, "_projectilePrefab", projectilePrefab);
            SetObject(so, "_firePoint", firePoint);
            SetFloat(so, "_projectileSpeed", 8.5f);
            SetInt(so, "_projectileDamage", 1);
            // 逃走中も、撃ち落とせるミサイルで反撃してくる（撃ち合いを追跡パートから楽しめるようにする）
            SetBool(so, "_canShootInChase", true);
            SetFloat(so, "_chaseAttackInterval", BossChaseAttackInterval);
            SetBool(so, "_shouldShootDestructibleInChase", true);
            SetObject(so, "_destructibleProjectilePrefab", destructibleProjectilePrefab);
            // ボス戦では、通常弾と撃ち落とせるミサイルを混ぜて撃つ
            SetBool(so, "_shouldMixDestructibleInBattle", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            return boss;
        }

        /// <summary>地点（空の Transform）を順番に作って、配列で返す。</summary>
        private static Transform[] CreateWaypoints(string groupName, Transform parent, Vector2[] positions)
        {
            Transform group = new GameObject(groupName).transform;
            group.SetParent(parent, false);

            Transform[] waypoints = new Transform[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                Transform point = new GameObject($"{groupName}_{i}").transform;
                point.SetParent(group, false);
                point.position = new Vector3(positions[i].x, positions[i].y, 0f);
                waypoints[i] = point;
            }
            return waypoints;
        }

        /// <summary>
        /// ボス部屋の入口のトリガーを作る。プレイヤーが入るとボス戦が始まり、カメラがボス部屋に固定される。
        /// </summary>
        private static void BuildBossArenaTrigger(BossController boss, CoopCameraController coopCamera,
            SpriteRenderer bossBodyRenderer)
        {
            GameObject go = new GameObject("BossArenaTrigger");
            go.transform.position = new Vector3(58f, 0f, 0f);

            // トリガーはプレイヤーと同じ Ignore Raycast レイヤーにする。
            // Default のままだと、弾（_groundLayers = Default）がボス部屋に入った瞬間に「地形」とみなして消えてしまうため。
            go.layer = PlayerLayer;

            // X = +44 〜 +72 のボス部屋全体をおおう
            BoxCollider2D area = go.AddComponent<BoxCollider2D>();
            area.size = new Vector2(28f, 11f);
            area.isTrigger = true;

            BossArenaTrigger trigger = go.AddComponent<BossArenaTrigger>();
            SerializedObject triggerSo = new SerializedObject(trigger);
            SetObject(triggerSo, "_bossController", boss);
            SetBool(triggerSo, "_shouldRequireBothPlayers", false);
            triggerSo.ApplyModifiedPropertiesWithoutUndo();

            MockBossArenaBridge bridge = go.AddComponent<MockBossArenaBridge>();
            SerializedObject bridgeSo = new SerializedObject(bridge);
            SetObject(bridgeSo, "_bossArenaTrigger", trigger);
            SetObject(bridgeSo, "_bossController", boss);
            SetObject(bridgeSo, "_coopCamera", coopCamera);
            SetVector2(bridgeSo, "_arenaCenter", new Vector2(58f, 0f));
            SetFloat(bridgeSo, "_arenaOrthoSize", 7.8f);
            SetObject(bridgeSo, "_bossSpriteRenderer", bossBodyRenderer);
            bridgeSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // カメラ
        // =====================================================================

        /// <summary>
        /// カメラを作る（Cinemachine 3）。
        /// Main Camera（Brain）← CoopCinemachineCamera（TargetGroup を追いかける）← CoopTargetGroup（2人）
        /// ズームとボス部屋での固定は CoopCameraController が行う。
        /// </summary>
        private static CoopCameraController BuildCamera(PlayerController player1, PlayerController player2)
        {
            const float startOrthoSize = 7.2f;

            // ---- Main Camera ----
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.position = new Vector3(-10f, 0f, -10f);

            Camera mainCamera = cameraObject.AddComponent<Camera>();
            mainCamera.orthographic = true;
            mainCamera.orthographicSize = startOrthoSize;
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = BackgroundColor;

            cameraObject.AddComponent<AudioListener>();
            cameraObject.AddComponent<CinemachineBrain>();

            // ---- 2人をまとめるターゲットグループ（中身は CoopCameraController が入れる） ----
            GameObject groupObject = new GameObject("CoopTargetGroup");
            CinemachineTargetGroup targetGroup = groupObject.AddComponent<CinemachineTargetGroup>();

            // ---- Cinemachine カメラ ----
            GameObject vcamObject = new GameObject("CoopCinemachineCamera");
            vcamObject.transform.position = new Vector3(-10f, 0f, -10f);

            CinemachineCamera cinemachineCamera = vcamObject.AddComponent<CinemachineCamera>();
            cinemachineCamera.Follow = targetGroup.transform;
            LensSettings lens = cinemachineCamera.Lens;
            lens.ModeOverride = LensSettings.OverrideModes.Orthographic;
            lens.OrthographicSize = startOrthoSize;
            cinemachineCamera.Lens = lens;

            CinemachinePositionComposer composer = vcamObject.AddComponent<CinemachinePositionComposer>();
            composer.CameraDistance = 10f;
            composer.Damping = new Vector3(0.25f, 0.25f, 0f);

            // 画面揺れ（Impulse）を受け取る。AddComponent では Reset の初期値が入らないことがあるので、明示的に設定する
            CinemachineImpulseListener listener = vcamObject.AddComponent<CinemachineImpulseListener>();
            listener.ApplyAfter = CinemachineCore.Stage.Noise;
            listener.ChannelMask = 1;
            listener.Gain = 1f;
            listener.Use2DDistance = true;
            listener.UseCameraSpace = true;
            listener.ReactionSettings = new CinemachineImpulseListener.ImpulseReaction
            {
                AmplitudeGain = 1f,
                FrequencyGain = 1f,
                Duration = 1f,
            };

            // ---- カメラが動ける範囲（床の下の何もない所や、天井の外を映さないようにする） ----
            GameObject boundsObject = new GameObject("CameraBounds");
            // 弾が「地形」とみなして消えないように、プレイヤーと同じ Ignore Raycast レイヤーにする
            boundsObject.layer = PlayerLayer;

            // ステージ全体（X = -21 〜 +73、Y = -7.8 〜 +7.8）をおおう四角形
            PolygonCollider2D boundsCollider = boundsObject.AddComponent<PolygonCollider2D>();
            boundsCollider.isTrigger = true;
            boundsCollider.points = new Vector2[]
            {
                new Vector2(-21f, -7.8f),
                new Vector2(73f, -7.8f),
                new Vector2(73f, 7.8f),
                new Vector2(-21f, 7.8f),
            };

            // Cinemachine カメラを、上の四角形の中に閉じこめる
            CinemachineConfiner2D confiner = vcamObject.AddComponent<CinemachineConfiner2D>();
            confiner.BoundingShape2D = boundsCollider;
            confiner.Damping = 0.2f;
            // 形を変えたので、次のフレームで範囲を計算し直させる
            confiner.InvalidateBoundingShapeCache();

            // ---- 2人用カメラの制御 ----
            CoopCameraController coopCamera = cameraObject.AddComponent<CoopCameraController>();
            SerializedObject so = new SerializedObject(coopCamera);
            SetObject(so, "_targetGroup", targetGroup);
            SetObject(so, "_cinemachineCamera", cinemachineCamera);
            SetObject(so, "_fallbackCamera", mainCamera);
            SetObjectArray(so, "_players", new Object[] { player1, player2 });
            SetFloat(so, "_paddingX", 4.5f);
            SetFloat(so, "_paddingY", 2.5f);
            SetFloat(so, "_minOrthoSize", 7.2f);
            SetFloat(so, "_maxOrthoSize", 9.5f);
            SetFloat(so, "_zoomSmoothTime", 0.35f);
            so.ApplyModifiedPropertiesWithoutUndo();

            return coopCamera;
        }

        // =====================================================================
        // マネージャーと UI
        // =====================================================================

        /// <summary>
        /// ゲーム進行・重力・演出をまとめたオブジェクトと、HUD（uGUI の Canvas）を作る。
        /// </summary>
        private static void BuildManagers(GravityConfig gravityConfig, BossController boss, GravityCrate[] crates)
        {
            GameObject go = new GameObject("Managers");

            // ---- ゲームの進行（タイトルから始める） ----
            InGameManager gameManager = go.AddComponent<InGameManager>();
            SerializedObject managerSo = new SerializedObject(gameManager);
            SetEnum(managerSo, "_initialState", (int)GameState.Title);
            SetInt(managerSo, "_teamMaxHp", 6); // 2人で共有する HP（InGameManager の初期値と同じ値を明示する）
            managerSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- 重力 ----
            GravityController gravityController = go.AddComponent<GravityController>();
            SerializedObject gravitySo = new SerializedObject(gravityController);
            SetObject(gravitySo, "_config", gravityConfig);
            gravitySo.ApplyModifiedPropertiesWithoutUndo();

            // ---- 演出（ヒットストップ・画面揺れ） ----
            go.AddComponent<HitStopManager>();

            // 画面揺れの発生元。初期値の形（Custom・空のカーブ）では揺れないので、Bump の形にしておく
            CinemachineImpulseSource impulseSource = go.AddComponent<CinemachineImpulseSource>();
            impulseSource.ImpulseDefinition = new CinemachineImpulseDefinition
            {
                ImpulseChannel = 1,
                ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump,
                CustomImpulseShape = new AnimationCurve(),
                ImpulseDuration = 0.2f,
                ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform,
                DissipationDistance = 100f,
                DissipationRate = 0.25f,
                PropagationSpeed = 343f,
            };
            // 2D なので、縦と少し横に揺らす（GenerateImpulseWithForce はこの向き × 強さで揺らす）
            impulseSource.DefaultVelocity = new Vector3(0.4f, -1f, 0f);

            GameFeedbackHub feedbackHub = go.AddComponent<GameFeedbackHub>();
            SerializedObject feedbackSo = new SerializedObject(feedbackHub);
            SetObject(feedbackSo, "_impulseSource", impulseSource);
            feedbackSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- ボタンをマウスで押せるようにする（Input System 用の EventSystem） ----
            BuildEventSystem();

            // ---- HUD（uGUI の Canvas）：プレハブを作って保存し、シーンに置く ----
            GameObject hudPrefab = BuildGameHudCanvasPrefab();
            GameObject hudInstance = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab);

            // シーンにしか無いもの（ボス・箱）は、プレハブ本体ではなくシーンに置いた方にだけ設定する。
            // こうするとプレハブはシーンに依存せず、本番のシーンにもそのまま置ける（未設定なら自動で探す）。
            HudPresenter hudPresenter = hudInstance.GetComponent<HudPresenter>();
            SerializedObject presenterSo = new SerializedObject(hudPresenter);
            SetObject(presenterSo, "_bossController", boss);
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            BattleStatsUI battleStatsUI = hudInstance.GetComponent<BattleStatsUI>();
            SerializedObject statsSo = new SerializedObject(battleStatsUI);
            SetObjectArray(statsSo, "_crates", crates);
            statsSo.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// uGUI のボタンをマウスで押せるようにする EventSystem を作る。
        /// 旧 Input Manager ではなく Input System を使うので、InputSystemUIInputModule を付ける。
        /// </summary>
        private static void BuildEventSystem()
        {
            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            InputSystemUIInputModule inputModule = go.AddComponent<InputSystemUIInputModule>();
            inputModule.AssignDefaultActions(); // マウスクリック・決定キーなどの標準の操作を割り当てる
        }

        // =====================================================================
        // HUD（uGUI の Canvas プレハブ）
        // =====================================================================

        /// <summary>
        /// HUD・タイトル・クリア・ゲームオーバーの画面をまとめた Canvas を組み立てて、プレハブとして保存する。
        /// イラストを差し替えたいときは、プレハブを開いて各 Image の「Source Image」に画像を入れるだけでよい。
        /// </summary>
        /// <returns>保存したプレハブ（アセット）。</returns>
        private static GameObject BuildGameHudCanvasPrefab()
        {
            // ---- ルート：Canvas ----
            GameObject canvasRoot = new GameObject("GameHudCanvas", typeof(RectTransform));
            canvasRoot.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = HudSortingOrder;

            // 画面の大きさが変わっても、1920×1080 のときと同じ見た目になるよう拡大縮小する
            CanvasScaler scaler = canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UiReferenceWidth, UiReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasRoot.AddComponent<GraphicRaycaster>(); // ボタンのクリックを受け取る

            HudPresenter hudPresenter = canvasRoot.AddComponent<HudPresenter>();
            GameFlowUI gameFlowUI = canvasRoot.AddComponent<GameFlowUI>();
            BattleStatsUI battleStatsUI = canvasRoot.AddComponent<BattleStatsUI>();

            Transform root = canvasRoot.transform;

            // ---- 各画面（パネル）を作る ----
            HudParts hud = BuildHudPanel(root);
            TitleParts title = BuildTitlePanel(root, gameFlowUI);
            ResultParts clear = BuildClearPanel(root, gameFlowUI);
            ResultParts gameOver = BuildGameOverPanel(root, gameFlowUI);

            // ---- HudPresenter：HP・重力・ボスの表示 ----
            SerializedObject presenterSo = new SerializedObject(hudPresenter);
            SetObject(presenterSo, "_teamHealthIcons", hud.TeamHealthIcons);
            SetObject(presenterSo, "_gravityCooldownSlider", hud.GravityCooldownSlider);
            SetObject(presenterSo, "_gravityDirectionLegacyText", hud.GravityDirectionLabel);
            SetObject(presenterSo, "_gravityDirectionIcon", hud.GravityDirectionIcon);
            SetObject(presenterSo, "_flipUpIndicator", hud.FlipUpIndicator);
            SetObject(presenterSo, "_flipDownIndicator", hud.FlipDownIndicator);
            SetObject(presenterSo, "_bossHpRoot", hud.BossHpBarRoot);
            SetObject(presenterSo, "_bossHpSlider", hud.BossHpSlider);
            SetObject(presenterSo, "_bossHpLegacyText", hud.BossHpLabel);
            SetBool(presenterSo, "_shouldShowBossHpInChase", true);
            SetObject(presenterSo, "_bossLostWarningPanel", hud.BossLostWarningPanel);
            SetObject(presenterSo, "_bossLostSlider", hud.BossLostSlider);
            presenterSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- GameFlowUI：ステートに合わせて画面を切り替える ----
            SerializedObject flowSo = new SerializedObject(gameFlowUI);
            SetObject(flowSo, "_titlePanel", title.Panel);
            SetObject(flowSo, "_hudPanel", hud.Panel);
            SetObject(flowSo, "_clearPanel", clear.Panel);
            SetObject(flowSo, "_gameOverPanel", gameOver.Panel);
            flowSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- BattleStatsUI：撃破・迎撃の数、MULTI CRUSH、操作説明、リザルトの文字 ----
            SerializedObject statsSo = new SerializedObject(battleStatsUI);
            SetObject(statsSo, "_gameFlowUI", gameFlowUI);
            SetObject(statsSo, "_statsRoot", hud.StatsPanel);
            SetBool(statsSo, "_isStatsVisible", true);
            SetObject(statsSo, "_defeatedCountText", hud.DefeatedCountText);
            SetObject(statsSo, "_interceptedCountText", hud.InterceptedCountText);
            SetObject(statsSo, "_multiCrushBannerRoot", hud.MultiCrushBanner);
            SetObject(statsSo, "_multiCrushBannerText", hud.MultiCrushBannerText);
            SetObject(statsSo, "_controlsGuideText", title.ControlsGuideText);
            SetObject(statsSo, "_clearStatsText", clear.DetailText);
            SetObject(statsSo, "_gameOverReasonText", gameOver.DetailText);
            SetBool(statsSo, "_shouldEnableKeyboardShortcuts", true);
            statsSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- プレハブとして保存し、組み立てに使ったものは消す ----
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(canvasRoot, GameHudCanvasPrefabPath);
            Object.DestroyImmediate(canvasRoot);
            return prefab;
        }

        // ---- パネルを作った結果をまとめて返すための入れ物 ----

        /// <summary>プレイ中の HUD パネルの部品。</summary>
        private class HudParts
        {
            public GameObject Panel;
            public HealthIconView TeamHealthIcons;
            public Image GravityDirectionIcon;
            public Text GravityDirectionLabel;
            public Image FlipUpIndicator;
            public Image FlipDownIndicator;
            public Slider GravityCooldownSlider;
            public GameObject BossHpBarRoot;
            public Slider BossHpSlider;
            public Text BossHpLabel;
            public GameObject BossLostWarningPanel;
            public Slider BossLostSlider;
            public GameObject StatsPanel;
            public Text DefeatedCountText;
            public Text InterceptedCountText;
            public GameObject MultiCrushBanner;
            public Text MultiCrushBannerText;
        }

        /// <summary>タイトルパネルの部品。</summary>
        private class TitleParts
        {
            public GameObject Panel;
            public Text ControlsGuideText;
        }

        /// <summary>クリア・ゲームオーバーパネルの部品。</summary>
        private class ResultParts
        {
            public GameObject Panel;
            public Text DetailText; // クリア：撃破・迎撃の数 / ゲームオーバー：理由
        }

        /// <summary>
        /// プレイ中の HUD。画面の中央は広く空けて、情報は上の端にまとめる。
        /// 左上：チーム HP と重力 / 上中央：ボス / 右上：撃破・迎撃の数 / 中央やや上：MULTI CRUSH
        /// </summary>
        private static HudParts BuildHudPanel(Transform canvasRoot)
        {
            HudParts parts = new HudParts();

            RectTransform panel = CreateUiObject("HudPanel", canvasRoot);
            StretchToParent(panel, 0f);
            parts.Panel = panel.gameObject;

            // ================= 左上：プレイヤーの状態 =================
            RectTransform playerStatus = CreateUiObject("TopLeft_PlayerStatus", panel);
            SetRect(playerStatus, AnchorTopLeft, new Vector2(28f, -24f), new Vector2(420f, 128f));
            StretchToParent(CreateImage("PanelBackground", playerStatus, UiPanelColor).rectTransform, 0f);

            // ---- 上段：チーム HP のアイコン ----
            RectTransform healthRow = CreateUiObject("TeamHealthRow", playerStatus);
            SetRect(healthRow, AnchorTopLeft, new Vector2(16f, -12f), new Vector2(388f, 50f));
            AddHorizontalLayout(healthRow.gameObject, 10f);

            // ひな形（HP が増えたとき、これを複製してアイコンを足す）。ひな形そのものは表示しない
            Image healthIconTemplate = CreateImage("HealthIconTemplate", healthRow, HealthIconColor);
            healthIconTemplate.rectTransform.sizeDelta = new Vector2(44f, 44f);
            healthIconTemplate.gameObject.SetActive(false);

            // エディタでも見た目を確認できるように、最初から 6 個並べておく
            for (int i = 1; i <= PreviewHealthIconCount; i++)
            {
                Image icon = CreateImage("HealthIcon_" + i.ToString("00"), healthRow, HealthIconColor);
                icon.rectTransform.sizeDelta = new Vector2(44f, 44f);
            }

            HealthIconView healthIconView = healthRow.gameObject.AddComponent<HealthIconView>();
            SerializedObject healthSo = new SerializedObject(healthIconView);
            SetObject(healthSo, "_iconContainer", healthRow);
            SetObject(healthSo, "_iconTemplate", healthIconTemplate);
            healthSo.ApplyModifiedPropertiesWithoutUndo();
            parts.TeamHealthIcons = healthIconView;

            // ---- 下段：重力の向き・反転できるか・クールタイム ----
            RectTransform gravityRow = CreateUiObject("GravityStatusRow", playerStatus);
            SetRect(gravityRow, AnchorTopLeft, new Vector2(16f, -72f), new Vector2(388f, 44f));
            AddHorizontalLayout(gravityRow.gameObject, 6f);

            parts.GravityDirectionIcon = CreateImage("GravityDirectionIcon", gravityRow, GravityIconColor);
            parts.GravityDirectionIcon.rectTransform.sizeDelta = new Vector2(30f, 30f);

            parts.GravityDirectionLabel = CreateText("GravityDirectionLabel", gravityRow, "GRAVITY ↓", 20,
                Color.white, FontStyle.Bold, TextAnchor.MiddleLeft);
            parts.GravityDirectionLabel.rectTransform.sizeDelta = new Vector2(120f, 30f);
            parts.GravityDirectionLabel.horizontalOverflow = HorizontalWrapMode.Overflow;

            parts.FlipUpIndicator = CreateFlipIndicator("FlipUpIndicator", gravityRow, "↑");
            parts.FlipDownIndicator = CreateFlipIndicator("FlipDownIndicator", gravityRow, "↓");

            parts.GravityCooldownSlider = CreateGauge("GravityCooldownBar", gravityRow, GravityCooldownColor);
            parts.GravityCooldownSlider.GetComponent<RectTransform>().sizeDelta = new Vector2(122f, 16f);

            // ================= 上中央：ボス =================
            RectTransform bossArea = CreateUiObject("TopCenter_BossArea", panel);
            SetRect(bossArea, AnchorTopCenter, new Vector2(0f, -24f), new Vector2(640f, 122f));

            // ---- 上段：ボスの HP バー ----
            RectTransform bossHpRoot = CreateUiObject("BossHpBarRoot", bossArea);
            SetRect(bossHpRoot, AnchorTopCenter, Vector2.zero, new Vector2(640f, 46f));
            parts.BossHpBarRoot = bossHpRoot.gameObject;

            StretchToParent(CreateImage("BossHpFrame", bossHpRoot, BossHpFrameColor).rectTransform, 0f);

            parts.BossHpSlider = CreateGauge("BossHpSlider", bossHpRoot, BossHpFillColor);
            StretchToParent(parts.BossHpSlider.GetComponent<RectTransform>(), 4f);

            parts.BossHpLabel = CreateText("BossHpLabel", bossHpRoot, "BOSS  70 / 70", 22,
                Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchToParent(parts.BossHpLabel.rectTransform, 0f);
            AddOutline(parts.BossHpLabel.gameObject);

            // ---- 下段：ボスを見失いそうなときの警告（ふだんは隠す） ----
            RectTransform warningPanel = CreateUiObject("BossLostWarningPanel", bossArea);
            SetRect(warningPanel, AnchorTopCenter, new Vector2(0f, -54f), new Vector2(640f, 64f));
            parts.BossLostWarningPanel = warningPanel.gameObject;

            StretchToParent(CreateImage("WarningBackground", warningPanel, WarningBackgroundColor).rectTransform, 0f);

            Text warningLabel = CreateText("WarningLabel", warningPanel, "⚠ ボスを見失いそう！急いで追え！", 21,
                WarningTextColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            SetRect(warningLabel.rectTransform, AnchorTopCenter, new Vector2(0f, -4f), new Vector2(620f, 32f));
            AddOutline(warningLabel.gameObject);

            parts.BossLostSlider = CreateGauge("BossLostSlider", warningPanel, WarningGaugeColor);
            SetRect(parts.BossLostSlider.GetComponent<RectTransform>(), AnchorBottomCenter,
                new Vector2(0f, 8f), new Vector2(600f, 16f));

            warningPanel.gameObject.SetActive(false);

            // ================= 右上：撃破・迎撃の数（小さめ） =================
            RectTransform statsPanel = CreateUiObject("TopRight_StatsPanel", panel);
            SetRect(statsPanel, AnchorTopRight, new Vector2(-28f, -24f), new Vector2(182f, 68f));
            parts.StatsPanel = statsPanel.gameObject;

            StretchToParent(CreateImage("StatsBackground", statsPanel, UiPanelColor).rectTransform, 0f);

            parts.DefeatedCountText = CreateText("DefeatedCountText", statsPanel, "撃破: 0 体", 18,
                Color.white, FontStyle.Normal, TextAnchor.MiddleLeft);
            SetRect(parts.DefeatedCountText.rectTransform, AnchorTopCenter, new Vector2(0f, -6f), new Vector2(158f, 28f));

            parts.InterceptedCountText = CreateText("InterceptedCountText", statsPanel, "迎撃: 0 発", 18,
                StatsInterceptedColor, FontStyle.Normal, TextAnchor.MiddleLeft);
            SetRect(parts.InterceptedCountText.rectTransform, AnchorTopCenter, new Vector2(0f, -34f), new Vector2(158f, 28f));

            // ================= 中央やや上：MULTI CRUSH のバナー（ふだんは隠す） =================
            RectTransform banner = CreateUiObject("Center_MultiCrushBanner", panel);
            SetRect(banner, AnchorTopCenter, new Vector2(0f, -170f), new Vector2(520f, 72f));
            parts.MultiCrushBanner = banner.gameObject;

            StretchToParent(CreateImage("BannerBackground", banner, UiInnerPanelColor).rectTransform, 0f);

            parts.MultiCrushBannerText = CreateText("BannerText", banner, "MULTI CRUSH x2!", 36,
                BannerTextColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchToParent(parts.MultiCrushBannerText.rectTransform, 0f);
            AddOutline(parts.MultiCrushBannerText.gameObject);

            banner.gameObject.SetActive(false);

            return parts;
        }

        /// <summary>タイトル画面。ロゴ・ゲームの説明・操作説明・スタートボタン。</summary>
        private static TitleParts BuildTitlePanel(Transform canvasRoot, GameFlowUI gameFlowUI)
        {
            TitleParts parts = new TitleParts();

            RectTransform panel = CreateUiObject("TitlePanel", canvasRoot);
            StretchToParent(panel, 0f);
            parts.Panel = panel.gameObject;

            StretchToParent(CreateImage("DimOverlay", panel, UiDimColor).rectTransform, 0f);

            RectTransform window = CreateUiObject("TitleWindow", panel);
            SetRect(window, AnchorCenter, Vector2.zero, new Vector2(960f, 520f));
            StretchToParent(CreateImage("WindowBackground", window, UiWindowColor).rectTransform, 0f);

            // ロゴのイラスト用（最初はオフ）。Source Image にロゴを入れてオンにし、TitleText をオフにすると差し替えられる
            Image logoImage = CreateImage("TitleLogoImage", window, Color.white);
            logoImage.type = Image.Type.Simple;
            logoImage.preserveAspect = true;
            SetRect(logoImage.rectTransform, AnchorTopCenter, new Vector2(0f, -20f), new Vector2(560f, 110f));
            logoImage.gameObject.SetActive(false);

            Text titleText = CreateText("TitleText", window, "GRAVITY CHASE", 54,
                Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);
            SetRect(titleText.rectTransform, AnchorTopCenter, new Vector2(0f, -36f), new Vector2(900f, 72f));
            AddOutline(titleText.gameObject);

            Text conceptText = CreateText("ConceptText", window,
                "攻撃長押しで2人同時連射！逃げるボスを撃ちまくれ！\n空飛ぶ敵や光る弾を撃ち落とし、重力反転で弾幕をかわそう", 24,
                ConceptTextColor, FontStyle.Normal, TextAnchor.MiddleCenter);
            SetRect(conceptText.rectTransform, AnchorTopCenter, new Vector2(0f, -118f), new Vector2(900f, 80f));

            // 操作説明（文字はプレイ開始時に BattleStatsUI が入れる）
            RectTransform guidePanel = CreateUiObject("ControlsGuidePanel", window);
            SetRect(guidePanel, AnchorTopCenter, new Vector2(0f, -210f), new Vector2(880f, 170f));
            StretchToParent(CreateImage("GuideBackground", guidePanel, UiInnerPanelColor).rectTransform, 0f);

            parts.ControlsGuideText = CreateText("ControlsGuideText", guidePanel, "（操作説明）", 20,
                Color.white, FontStyle.Normal, TextAnchor.MiddleCenter);
            parts.ControlsGuideText.horizontalOverflow = HorizontalWrapMode.Wrap;
            StretchToParent(parts.ControlsGuideText.rectTransform, 16f);

            Button startButton = CreateButton("StartButton", window, "START  [Space / Enter]", StartButtonColor);
            SetRect(startButton.GetComponent<RectTransform>(), AnchorBottomCenter, new Vector2(0f, 28f), new Vector2(380f, 72f));
            // プレハブに保存される形でボタンとメソッドをつなぐ（Inspector の On Click() に表示される）
            UnityEventTools.AddPersistentListener(startButton.onClick, gameFlowUI.OnStartGameClicked);

            return parts;
        }

        /// <summary>クリア画面（ふだんは隠す）。</summary>
        private static ResultParts BuildClearPanel(Transform canvasRoot, GameFlowUI gameFlowUI)
        {
            return BuildResultPanel(canvasRoot, gameFlowUI, "ClearPanel", "ClearWindow",
                "ClearTitleText", "STAGE CLEAR! ボス撃破！", 46, BannerTextColor,
                "ClearStatsText", "撃破: 0 体   /   迎撃: 0 発");
        }

        /// <summary>ゲームオーバー画面（ふだんは隠す）。</summary>
        private static ResultParts BuildGameOverPanel(Transform canvasRoot, GameFlowUI gameFlowUI)
        {
            return BuildResultPanel(canvasRoot, gameFlowUI, "GameOverPanel", "GameOverWindow",
                "GameOverTitleText", "GAME OVER", 52, GameOverTitleColor,
                "GameOverReasonText", "チームHP 0...");
        }

        /// <summary>
        /// クリア・ゲームオーバー共通の形の画面を作る（暗い幕＋中央の窓＋見出し＋説明＋リトライボタン）。
        /// </summary>
        private static ResultParts BuildResultPanel(Transform canvasRoot, GameFlowUI gameFlowUI,
            string panelName, string windowName, string titleName, string titleContent, int titleFontSize,
            Color titleColor, string detailName, string detailContent)
        {
            ResultParts parts = new ResultParts();

            RectTransform panel = CreateUiObject(panelName, canvasRoot);
            StretchToParent(panel, 0f);
            parts.Panel = panel.gameObject;

            StretchToParent(CreateImage("DimOverlay", panel, UiDimColor).rectTransform, 0f);

            RectTransform window = CreateUiObject(windowName, panel);
            SetRect(window, AnchorCenter, Vector2.zero, new Vector2(740f, 360f));
            StretchToParent(CreateImage("WindowBackground", window, UiWindowColor).rectTransform, 0f);

            Text titleText = CreateText(titleName, window, titleContent, titleFontSize,
                titleColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            SetRect(titleText.rectTransform, AnchorTopCenter, new Vector2(0f, -36f), new Vector2(700f, 72f));
            AddOutline(titleText.gameObject);

            parts.DetailText = CreateText(detailName, window, detailContent, 26,
                Color.white, FontStyle.Normal, TextAnchor.MiddleCenter);
            SetRect(parts.DetailText.rectTransform, AnchorTopCenter, new Vector2(0f, -124f), new Vector2(700f, 80f));

            Button retryButton = CreateButton("RetryButton", window, "RETRY  [R]", RetryButtonColor);
            SetRect(retryButton.GetComponent<RectTransform>(), AnchorBottomCenter, new Vector2(0f, 36f), new Vector2(320f, 68f));
            UnityEventTools.AddPersistentListener(retryButton.onClick, gameFlowUI.OnRetryClicked);

            panel.gameObject.SetActive(false);
            return parts;
        }

        // =====================================================================
        // uGUI の部品を作る小さな関数
        // =====================================================================

        /// <summary>UI 用の空のオブジェクト（RectTransform 付き）を作る。</summary>
        private static RectTransform CreateUiObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>
        /// 親の anchor の位置を基準に、位置と大きさを決める。
        /// pivot も anchor と同じにするので、「左上から右へ 28・下へ 24」のように端からの距離で置ける。
        /// </summary>
        private static void SetRect(RectTransform rect, Vector2 anchor, Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
        }

        /// <summary>親いっぱいに広げる（padding の分だけ内側に寄せる）。</summary>
        private static void StretchToParent(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        /// <summary>Unity 標準の UI 画像（UISprite）を使った Image を作る。枠が伸びても角が崩れない Sliced にする。</summary>
        private static Image CreateImage(string name, Transform parent, Color color)
        {
            Image image = CreateUiObject(name, parent).gameObject.AddComponent<Image>();
            image.sprite = s_uiSprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false; // ボタン以外はクリックを受け取らない
            return image;
        }

        /// <summary>Unity 標準フォントの Text を作る。</summary>
        private static Text CreateText(string name, Transform parent, string content, int fontSize,
            Color color, FontStyle fontStyle, TextAnchor alignment)
        {
            Text text = CreateUiObject(name, parent).gameObject.AddComponent<Text>();
            text.font = s_uiFont;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.alignment = alignment;
            text.verticalOverflow = VerticalWrapMode.Overflow; // 枠の高さで文字が切れないようにする
            text.raycastTarget = false;
            return text;
        }

        /// <summary>文字のまわりに黒い縁取りと影を付けて、背景の上でも読みやすくする。</summary>
        private static void AddOutline(GameObject target)
        {
            Outline outline = target.AddComponent<Outline>();
            outline.effectColor = TextOutlineColor;
            outline.effectDistance = new Vector2(2f, -2f);

            Shadow shadow = target.AddComponent<Shadow>();
            shadow.effectColor = TextOutlineColor;
            shadow.effectDistance = new Vector2(2f, -3f);
        }

        /// <summary>子を左から横に並べる HorizontalLayoutGroup を付ける（子の大きさはそれぞれの sizeDelta のまま）。</summary>
        private static HorizontalLayoutGroup AddHorizontalLayout(GameObject target, float spacing)
        {
            HorizontalLayoutGroup layout = target.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return layout;
        }

        /// <summary>
        /// 表示専用のゲージ（Slider）を作る。Background（空の部分）→ Fill Area → Fill（たまった部分）の形。
        /// プレイヤーが触って動かせないよう interactable はオフにする。
        /// </summary>
        private static Slider CreateGauge(string name, Transform parent, Color fillColor)
        {
            RectTransform root = CreateUiObject(name, parent);

            StretchToParent(CreateImage("Background", root, UiGaugeBackgroundColor).rectTransform, 0f);

            RectTransform fillArea = CreateUiObject("Fill Area", root);
            StretchToParent(fillArea, 0f);

            Image fill = CreateImage("Fill", fillArea, fillColor);
            StretchToParent(fill.rectTransform, 0f);

            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 1f;
            slider.interactable = false;
            slider.transition = Selectable.Transition.None;
            return slider;
        }

        /// <summary>重力を反転できるかを色で表すマーク（Image＋矢印の文字）を作る。</summary>
        private static Image CreateFlipIndicator(string name, Transform parent, string arrow)
        {
            Image indicator = CreateImage(name, parent, FlipIndicatorColor);
            indicator.rectTransform.sizeDelta = new Vector2(44f, 28f);

            Text arrowText = CreateText("Arrow", indicator.transform, arrow, 18,
                Color.black, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchToParent(arrowText.rectTransform, 0f);
            return indicator;
        }

        /// <summary>Image＋子の Text でできたボタンを作る。</summary>
        private static Button CreateButton(string name, Transform parent, string label, Color buttonColor)
        {
            Image image = CreateImage(name, parent, buttonColor);
            image.raycastTarget = true; // ボタンはクリックを受け取る

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            Text labelText = CreateText("Label", image.transform, label, 26,
                ButtonLabelColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchToParent(labelText.rectTransform, 0f);
            return button;
        }

        // =====================================================================
        // SerializedObject の小さな便利関数
        // =====================================================================

        // 下の Set〇〇 関数は、値を入れるだけで Apply はしない（呼び出し側で ApplyModifiedPropertiesWithoutUndo を呼ぶ）。
        // 項目が見つからない・型が違うときは、黙って無視せずにエラーを出して組み立てを止める。

        /// <summary>
        /// [SerializeField] の項目を名前で探す。
        /// 見つからない、または型が違うときは、エラーを出して例外で止める（名前の変更に気づけるようにする）。
        /// </summary>
        private static SerializedProperty FindPropertyOrThrow(SerializedObject so, string propertyName,
            SerializedPropertyType expectedType)
        {
            string targetName = so.targetObject.GetType().Name;

            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
            {
                string message = $"[MockSceneBuilder] {targetName} に [SerializeField] \"{propertyName}\" が見つかりません。" +
                    "本番スクリプトのフィールド名が変わっていないか確認してください。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

            if (property.propertyType != expectedType)
            {
                string message = $"[MockSceneBuilder] {targetName}.{propertyName} の型が {property.propertyType} です" +
                    $"（{expectedType} のつもりで値を入れようとしました）。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

            s_writtenPropertyNames.Add(propertyName);
            return property;
        }

        /// <summary>int の [SerializeField] に値を入れる。</summary>
        private static void SetInt(SerializedObject so, string propertyName, int value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Integer).intValue = value;
        }

        /// <summary>float の [SerializeField] に値を入れる。</summary>
        private static void SetFloat(SerializedObject so, string propertyName, float value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Float).floatValue = value;
        }

        /// <summary>bool の [SerializeField] に値を入れる。</summary>
        private static void SetBool(SerializedObject so, string propertyName, bool value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Boolean).boolValue = value;
        }

        /// <summary>enum の [SerializeField] に値を入れる（enum の数値をそのまま入れる）。</summary>
        private static void SetEnum(SerializedObject so, string propertyName, int value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Enum).intValue = value;
        }

        /// <summary>LayerMask の [SerializeField] に値を入れる。</summary>
        private static void SetLayerMask(SerializedObject so, string propertyName, int mask)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.LayerMask).intValue = mask;
        }

        /// <summary>Vector2 の [SerializeField] に値を入れる。</summary>
        private static void SetVector2(SerializedObject so, string propertyName, Vector2 value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Vector2).vector2Value = value;
        }

        /// <summary>参照（GameObject・コンポーネント・アセット）の [SerializeField] に値を入れる。</summary>
        private static void SetObject(SerializedObject so, string propertyName, Object value)
        {
            FindPropertyOrThrow(so, propertyName, SerializedPropertyType.ObjectReference).objectReferenceValue = value;
        }

        /// <summary>配列（List も可）の [SerializeField] に、まとめて参照を入れる。</summary>
        private static void SetObjectArray(SerializedObject so, string propertyName, Object[] values)
        {
            SerializedProperty array = FindPropertyOrThrow(so, propertyName, SerializedPropertyType.Generic);
            if (!array.isArray)
            {
                string message = $"[MockSceneBuilder] {so.targetObject.GetType().Name}.{propertyName} は配列ではありません。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        // =====================================================================
        // 設定アセット（ScriptableObject）の書き込みと、入れ忘れのチェック
        // =====================================================================

        /// <summary>設定アセットへの書き込みを始める（どの項目に値を入れたかの記録をリセットする）。</summary>
        private static SerializedObject BeginConfig(ScriptableObject config)
        {
            s_writtenPropertyNames.Clear();
            return new SerializedObject(config);
        }

        /// <summary>
        /// 設定アセットへの書き込みを終える。
        /// Inspector に出る項目のうち、1つでも値を入れ忘れていたらエラーを出して止める。
        /// </summary>
        private static void EndConfig(SerializedObject so)
        {
            SerializedProperty property = so.GetIterator();
            bool hasNext = property.NextVisible(true); // 最初の1つ目（m_Script）に進む
            while (hasNext)
            {
                bool isScriptField = property.name == "m_Script";
                if (!isScriptField && !s_writtenPropertyNames.Contains(property.name))
                {
                    string message = $"[MockSceneBuilder] {so.targetObject.name} の \"{property.name}\" に値を入れ忘れています。" +
                        "MockSceneBuilder の Build〇〇Config に追加してください。";
                    Debug.LogError(message);
                    throw new System.InvalidOperationException(message);
                }
                hasNext = property.NextVisible(false); // 子の項目には入らず、次の項目へ進む
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(so.targetObject);
        }
    }
}
