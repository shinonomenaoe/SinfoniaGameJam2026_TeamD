using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Data;
using GravityGame.Enemies;
using GravityGame.Gimmicks;
using GravityGame.Gravity;
using GravityGame.Input;
using GravityGame.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GravityGame.Editor
{
    /// <summary>
    /// 本番用の設定アセット・プレハブ・マップパーツをまとめて作るエディター拡張。
    /// メニューの「GravityGame → Build All Prefabs &amp; Map Parts」から実行する。
    /// バッチモード（-executeMethod GravityGame.Editor.PrefabCatalogBuilder.BuildAllPrefabs）からも呼べる。
    /// 何度実行しても、同じ場所のアセットを上書きして作り直す。
    /// 見た目は Unity に入っている 2D の図形（Square / Circle）だけを使う。
    /// </summary>
    public static class PrefabCatalogBuilder
    {
        // =====================================================================
        // 保存先
        // =====================================================================

        private const string ConfigFolder = "Assets/ScriptableObjects/Game";
        private const string SharedFolder = ConfigFolder + "/Shared";
        private const string PlayerFolder = "Assets/Prefabs/Player";
        private const string EnemyFolder = "Assets/Prefabs/Enemies";
        private const string GimmickFolder = "Assets/Prefabs/Gimmicks";
        private const string BossFolder = "Assets/Prefabs/Boss";
        private const string BossBulletFolder = BossFolder + "/Bullets";
        private const string MapPartFolder = "Assets/Prefabs/MapParts";

        private const string GravityConfigPath = ConfigFolder + "/GravityConfig.asset";
        private const string PlayerConfigPath = ConfigFolder + "/PlayerConfig.asset";
        private const string EnemyConfigPath = ConfigFolder + "/EnemyConfig.asset";
        private const string GimmickConfigPath = ConfigFolder + "/GimmickConfig.asset";
        private const string BossConfigPath = ConfigFolder + "/BossConfig.asset";
        private const string NoFrictionPath = SharedFolder + "/NoFriction.physicsMaterial2D";

        private const string PlayerBulletPrefabPath = PlayerFolder + "/PlayerBullet.prefab";
        private const string Player1PrefabPath = PlayerFolder + "/Player1.prefab";
        private const string Player2PrefabPath = PlayerFolder + "/Player2.prefab";
        private const string PlayerTetherPrefabPath = PlayerFolder + "/PlayerTether.prefab";

        private const string GroundEnemyPrefabPath = EnemyFolder + "/GroundAlienEnemy.prefab";
        private const string FlyingEnemyPrefabPath = EnemyFolder + "/FlyingShooterAlien.prefab";

        private const string AttractionMinePrefabPath = GimmickFolder + "/GravityAttractionMine.prefab";
        private const string FallingDebrisPrefabPath = GimmickFolder + "/ReleasableFallingDebris.prefab";
        private const string BreakableWallPrefabPath = GimmickFolder + "/BreakableWall.prefab";

        private const string StraightBulletPrefabPath = BossBulletFolder + "/BossBullet_Straight.prefab";
        private const string WaveBulletPrefabPath = BossBulletFolder + "/BossBullet_Wave.prefab";
        private const string LegacyProjectilePrefabPath = BossBulletFolder + "/BossProjectile_Legacy.prefab";
        private const string LaserBeamPrefabPath = BossFolder + "/BossLaserBeam.prefab";
        private const string BossPrefabPath = BossFolder + "/BossAlien.prefab";

        private const string FloorBlock4PrefabPath = MapPartFolder + "/FloorBlock_4x1.prefab";
        private const string FloorBlock8PrefabPath = MapPartFolder + "/FloorBlock_8x1.prefab";
        private const string WallBlockPrefabPath = MapPartFolder + "/WallBlock_1x4.prefab";
        private const string AirGapGatePrefabPath = MapPartFolder + "/AirGapGate.prefab";
        private const string BossCoverBlockPrefabPath = MapPartFolder + "/BossCoverBlock.prefab";
        private const string BossArenaTriggerPrefabPath = MapPartFolder + "/BossArenaTrigger.prefab";

        // 1P・2P のキー割り当てを書いた Input Actions アセット
        private const string InputActionsPath = "Assets/Settings/InputSystem_Actions.inputactions";

        // =====================================================================
        // Unity に入っている 2D 用の図形の画像（MockSceneBuilder と同じもの）
        // =====================================================================

        private const string SquareSpritePath =
            "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Square.png";
        private const string CircleSpritePath =
            "Packages/com.unity.2d.sprite/Editor/ObjectMenuCreation/DefaultAssets/Textures/v2/Circle.png";

        // =====================================================================
        // レイヤー（ProjectSettings を変えずに、Unity に最初からあるレイヤーだけを使う）
        // =====================================================================

        // 地形・敵・ギミック・ボスは Default（0番）
        private const int DefaultLayer = 0;
        private const int DefaultLayerMask = 1 << DefaultLayer;

        // プレイヤーは Ignore Raycast（2番）。理由は MockSceneBuilder の PlayerLayer のコメントと同じ
        private const int PlayerLayer = 2;

        // =====================================================================
        // 設定アセットの値
        // =====================================================================

        // 重力
        private const float FlipCooldown = 0.5f;
        private const float GravityStrength = 12f;
        private const float MaxFallSpeed = 14f;
        private const float FlipImpulse = 2.0f;

        // プレイヤー
        private const float PlayerMoveSpeed = 7.0f;
        private const float PlayerAirControlRate = 0.85f;
        private const float PlayerInvincibleDuration = 1.0f;
        private const float PlayerNormalFireInterval = 0.2f;
        private const float PlayerNormalBulletSpeed = 16.0f;
        private const int PlayerNormalDamage = 1;

        // 雑魚敵（ワンパンで倒せる）
        private const int EnemyMaxHp = 1;
        private const float EnemyMoveSpeed = 2.5f;
        private const int EnemyContactDamage = 1;

        // ギミック
        private const float GimmickGravityMultiplier = 1.25f;
        private const float GimmickCrushMinSpeed = 4.5f;
        private const int GimmickCrushDamage = 999;
        private const int BreakableWallMaxHp = 3;

        // ボス
        private const int BossMaxHp = 60;
        private const float BossChaseMoveSpeed = 4.5f;
        private const float BossLostTimeout = 6.0f;
        private const float BossAttackInterval = 2.2f;

        // 摩擦ゼロの物理マテリアル
        private const float NoFrictionValue = 0f;
        private const float NoBouncinessValue = 0f;

        // =====================================================================
        // プレハブの大きさ・位置
        // =====================================================================

        // プレイヤー
        private static readonly Vector2 PlayerBodySize = new Vector2(0.9f, 1.3f);
        private static readonly Vector2 PlayerMarkerSize = new Vector2(0.3f, 0.22f);
        private static readonly Vector3 PlayerMarkerPosition = new Vector3(0.35f, 0.25f, 0f);
        private static readonly Vector3 PlayerFirePointPosition = new Vector3(0.7f, 0f, 0f);
        private const float PlayerBulletDiameter = 0.35f;

        // 弾の当たり判定の半径（画像の大きさに対する割合。Circle 画像なら 0.4）
        private const float ProjectileColliderRadiusRate = 0.4f;

        // 地上の敵
        private static readonly Vector2 GroundEnemyBodySize = new Vector2(0.9f, 0.9f);
        private static readonly Vector2 GroundEnemyEyeSize = new Vector2(0.25f, 0.2f);
        private static readonly Vector3 GroundEnemyEyePosition = new Vector3(0.3f, 0.2f, 0f);

        // 飛行敵
        private const int FlyingEnemyMaxHp = 1;
        private const float FlyingEnemyBodyRadius = 0.45f;
        private static readonly Vector2 FlyingEnemyBodySize = new Vector2(0.9f, 0.9f);
        private static readonly Vector2 FlyingEnemyRotorSize = new Vector2(1.3f, 0.15f);
        private static readonly Vector3 FlyingEnemyRotorPosition = new Vector3(0f, 0.55f, 0f);
        private static readonly Vector2 FlyingEnemyEyeSize = new Vector2(0.3f, 0.25f);
        private static readonly Vector3 FlyingEnemyEyePosition = new Vector3(0.22f, 0.05f, 0f);
        private static readonly Vector3 FlyingEnemyFirePointPosition = new Vector3(0.65f, 0f, 0f);

        // 吸引型機雷
        private const float MineAttractRadius = 4.0f;
        private const float MineCoreRadius = 0.5f;

        // 落とせる瓦礫
        private static readonly Vector2 FallingDebrisSize = new Vector2(1.2f, 1.2f);
        private const int FallingDebrisUnlockHp = 1;

        // 崩れる壁
        private static readonly Vector2 BreakableWallSize = new Vector2(1f, 3f);

        // ボスの弾
        private const float BossBulletDiameter = 0.5f;

        // ボス
        private static readonly Vector2 BossBodySize = new Vector2(2.2f, 2.2f);
        private static readonly Vector2 BossEyeSize = new Vector2(0.5f, 0.4f);
        private static readonly Vector3 BossEyePosition = new Vector3(0.55f, 0.35f, 0f);
        private static readonly Vector3 BossFirePointPosition = new Vector3(-1.3f, 0f, 0f);
        private static readonly Vector3 BossSpawnPointPosition = new Vector3(-1.8f, -0.8f, 0f);

        // マップパーツ
        private static readonly Vector2 FloorBlock4Size = new Vector2(4f, 1f);
        private static readonly Vector2 FloorBlock8Size = new Vector2(8f, 1f);
        private static readonly Vector2 WallBlockSize = new Vector2(1f, 4f);
        private static readonly Vector2 BossCoverBlockSize = new Vector2(1.2f, 2.6f);
        private static readonly Vector2 ArenaTriggerSize = new Vector2(2f, 10f);

        // 空中抜けゲート：上下のブロックの間に、この高さの通り抜けられる隙間を空ける
        private const float AirGapHeight = 3.4f;
        private static readonly Vector2 AirGapBlockSize = new Vector2(1f, 3f);

        // =====================================================================
        // 色
        // =====================================================================

        private static readonly Color StageColor = new Color(0.22f, 0.26f, 0.33f);
        private static readonly Color Player1Color = Color.cyan;
        private static readonly Color Player2Color = new Color(1f, 0.55f, 0.1f);
        private static readonly Color BulletColor = new Color(1f, 1f, 0.3f);
        private static readonly Color AlienColor = new Color(0.35f, 0.9f, 0.3f);           // エイリアンらしい黄緑
        private static readonly Color AlienEyeColor = new Color(1f, 0.15f, 0.2f);          // 赤い目
        private static readonly Color DroneBodyColor = new Color(0.95f, 0.15f, 0.6f);
        private static readonly Color DroneRotorColor = new Color(1f, 0.6f, 0.15f);
        private static readonly Color DroneEyeColor = new Color(1f, 1f, 0.85f);
        private static readonly Color MineCoreColor = new Color(0.6f, 0.3f, 1f);
        private static readonly Color DebrisColor = new Color(0.55f, 0.45f, 0.95f);
        private static readonly Color WallColor = new Color(0.85f, 0.42f, 0.32f);
        private static readonly Color BossColor = new Color(0.75f, 0.15f, 0.85f);
        private static readonly Color BossEyeColor = new Color(1f, 1f, 0.6f);
        private static readonly Color BossProjectileColor = new Color(1f, 0.3f, 0.75f);
        private static readonly Color StraightBulletColor = new Color(1f, 0.35f, 0.35f);
        private static readonly Color WaveBulletColor = new Color(0.4f, 0.8f, 1f);
        private static readonly Color CoverBlockColor = new Color(0.25f, 0.75f, 0.65f);    // 遮蔽物だと分かる青緑
        private static readonly Color ArenaGuideColor = new Color(1f, 0.3f, 0.8f, 0.35f);  // 半透明のガイド

        // =====================================================================
        // 描画の順番（大きいほど手前）
        // =====================================================================

        private const int StageOrder = 0;
        private const int GimmickOrder = 2;
        private const int EnemyOrder = 3;
        private const int PlayerOrder = 4;
        private const int BossOrder = 4;
        private const int BulletOrder = 6;
        private const int DetailOrderOffset = 1;   // 目などの飾りを本体より 1 つ手前に出す

        // =====================================================================
        // 読み込んだ素材
        // =====================================================================

        private static Sprite s_squareSprite;
        private static Sprite s_circleSprite;
        private static Material s_spriteMaterial;
        private static PhysicsMaterial2D s_noFrictionMaterial;
        private static InputActionAsset s_inputActions;

        // 作ったプレハブの数（最後にログへ出す）
        private static int s_prefabCount;

        /// <summary>設定アセット・プレハブ・マップパーツをすべて作る（すでにあれば上書きする）。</summary>
        [MenuItem("GravityGame/Build All Prefabs & Map Parts")]
        public static void BuildAllPrefabs()
        {
            s_prefabCount = 0;

            CreateFolderIfMissing(SharedFolder);
            CreateFolderIfMissing(PlayerFolder);
            CreateFolderIfMissing(EnemyFolder);
            CreateFolderIfMissing(GimmickFolder);
            CreateFolderIfMissing(BossBulletFolder);
            CreateFolderIfMissing(MapPartFolder);

            LoadVisualAssets();

            // 1. 設定アセット
            BuildGravityConfig();
            PlayerConfig playerConfig = BuildPlayerConfig();
            EnemyConfig enemyConfig = BuildEnemyConfig();
            GimmickConfig gimmickConfig = BuildGimmickConfig();
            BossConfig bossConfig = BuildBossConfig();

            // 2. プレイヤー
            PlayerBullet playerBullet = BuildPlayerBulletPrefab();
            BuildPlayerPrefab("Player1", PlayerId.Player1, Player1Color, playerConfig, playerBullet, Player1PrefabPath);
            BuildPlayerPrefab("Player2", PlayerId.Player2, Player2Color, playerConfig, playerBullet, Player2PrefabPath);
            BuildPlayerTetherPrefab();

            // 5. ボスの弾（飛行敵が使うので、敵より先に作る）
            BossProjectile legacyProjectile = BuildLegacyProjectilePrefab();
            BossBulletBase straightBullet = BuildBossBulletPrefab<StraightBossBullet>("BossBullet_Straight",
                StraightBulletColor, StraightBulletPrefabPath);
            BossBulletBase waveBullet = BuildBossBulletPrefab<WaveBossBullet>("BossBullet_Wave",
                WaveBulletColor, WaveBulletPrefabPath);
            BossLaserBeam laserBeam = BuildLaserBeamPrefab();

            // 3. 敵
            BuildGroundEnemyPrefab(enemyConfig);
            BuildFlyingEnemyPrefab(legacyProjectile);

            // 4. ギミック
            BuildAttractionMinePrefab();
            BuildFallingDebrisPrefab(false);
            BuildFallingDebrisPrefab(true);
            BuildBreakableWallPrefab(gimmickConfig);

            // 5. ボス
            BuildBossPrefab(bossConfig, legacyProjectile, straightBullet, waveBullet, laserBeam);

            // 6. マップパーツ
            BuildBlockPrefab("FloorBlock_4x1", FloorBlock4Size, StageColor, FloorBlock4PrefabPath);
            BuildBlockPrefab("FloorBlock_8x1", FloorBlock8Size, StageColor, FloorBlock8PrefabPath);
            BuildBlockPrefab("WallBlock_1x4", WallBlockSize, StageColor, WallBlockPrefabPath);
            BuildAirGapGatePrefab();
            BuildBlockPrefab("BossCoverBlock", BossCoverBlockSize, CoverBlockColor, BossCoverBlockPrefabPath);
            BuildBossArenaTriggerPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[PrefabCatalogBuilder] プレハブを {s_prefabCount} 個作りました（設定アセット 5 個と物理マテリアルも更新）。");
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

        /// <summary>図形の画像・マテリアル・物理マテリアル・Input Actions を読み込む（無ければ作る）。</summary>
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

            // スプライト用の光の影響を受けないマテリアル（Sprites/Default）
            s_spriteMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            // 摩擦ゼロの物理マテリアル（空中で壁に張り付かないようにする）
            s_noFrictionMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(NoFrictionPath);
            if (s_noFrictionMaterial == null)
            {
                s_noFrictionMaterial = new PhysicsMaterial2D("NoFriction");
                AssetDatabase.CreateAsset(s_noFrictionMaterial, NoFrictionPath);
            }
            s_noFrictionMaterial.friction = NoFrictionValue;
            s_noFrictionMaterial.bounciness = NoBouncinessValue;
            EditorUtility.SetDirty(s_noFrictionMaterial);

            s_inputActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (s_inputActions == null)
            {
                Debug.LogWarning($"[PrefabCatalogBuilder] {InputActionsPath} が見つかりません。" +
                    "Player1 / Player2 の Input Actions は空のままになります。");
            }
        }

        // =====================================================================
        // 1. 設定アセット（指定した項目だけ書き換え、ほかはスクリプトの初期値のまま）
        // =====================================================================

        /// <summary>重力の設定アセットを作る。</summary>
        private static GravityConfig BuildGravityConfig()
        {
            GravityConfig config = LoadOrCreateAsset<GravityConfig>(GravityConfigPath);
            SerializedObject so = new SerializedObject(config);
            SetFloat(so, "_flipCooldown", FlipCooldown);
            SetFloat(so, "_gravityStrength", GravityStrength);
            SetFloat(so, "_maxFallSpeed", MaxFallSpeed);
            SetFloat(so, "_flipImpulse", FlipImpulse);
            ApplyAsset(so);
            return config;
        }

        /// <summary>プレイヤーの設定アセットを作る。</summary>
        private static PlayerConfig BuildPlayerConfig()
        {
            PlayerConfig config = LoadOrCreateAsset<PlayerConfig>(PlayerConfigPath);
            SerializedObject so = new SerializedObject(config);
            SetFloat(so, "_moveSpeed", PlayerMoveSpeed);
            SetFloat(so, "_airControlRate", PlayerAirControlRate);
            SetFloat(so, "_invincibleDuration", PlayerInvincibleDuration);
            SetFloat(so, "_normalFireInterval", PlayerNormalFireInterval);
            SetFloat(so, "_normalBulletSpeed", PlayerNormalBulletSpeed);
            SetInt(so, "_normalDamage", PlayerNormalDamage);
            ApplyAsset(so);
            return config;
        }

        /// <summary>雑魚敵の設定アセットを作る。</summary>
        private static EnemyConfig BuildEnemyConfig()
        {
            EnemyConfig config = LoadOrCreateAsset<EnemyConfig>(EnemyConfigPath);
            SerializedObject so = new SerializedObject(config);
            SetInt(so, "_maxHp", EnemyMaxHp);
            SetFloat(so, "_moveSpeed", EnemyMoveSpeed);
            SetInt(so, "_contactDamage", EnemyContactDamage);
            ApplyAsset(so);
            return config;
        }

        /// <summary>ギミックの設定アセットを作る。</summary>
        private static GimmickConfig BuildGimmickConfig()
        {
            GimmickConfig config = LoadOrCreateAsset<GimmickConfig>(GimmickConfigPath);
            SerializedObject so = new SerializedObject(config);
            SetFloat(so, "_gravityMultiplier", GimmickGravityMultiplier);
            SetFloat(so, "_crushMinSpeed", GimmickCrushMinSpeed);
            SetInt(so, "_crushDamage", GimmickCrushDamage);
            SetInt(so, "_breakableWallMaxHp", BreakableWallMaxHp);
            ApplyAsset(so);
            return config;
        }

        /// <summary>ボスの設定アセットを作る。</summary>
        private static BossConfig BuildBossConfig()
        {
            BossConfig config = LoadOrCreateAsset<BossConfig>(BossConfigPath);
            SerializedObject so = new SerializedObject(config);
            SetInt(so, "_maxHp", BossMaxHp);
            SetFloat(so, "_chaseMoveSpeed", BossChaseMoveSpeed);
            SetFloat(so, "_bossLostTimeout", BossLostTimeout);
            SetFloat(so, "_attackInterval", BossAttackInterval);
            ApplyAsset(so);
            return config;
        }

        /// <summary>設定アセットへの書き込みを反映し、保存対象にする。</summary>
        private static void ApplyAsset(SerializedObject so)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(so.targetObject);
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
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }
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

        /// <summary>空の子オブジェクト（発射位置などの目印）を作る。</summary>
        private static Transform CreatePoint(string name, Transform parent, Vector3 localPosition)
        {
            Transform point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = localPosition;
            return point;
        }

        /// <summary>
        /// 丸い弾の見た目と当たり判定を作る（プレイヤーの弾とボスの弾で共通）。
        /// 重力を受けない Rigidbody2D と、トリガーの CircleCollider2D を付ける。
        /// </summary>
        private static GameObject CreateRoundProjectileObject(string name, Color color, float diameter)
        {
            GameObject go = CreateSpriteObject(name, null, Vector3.zero, new Vector2(diameter, diameter), color,
                s_circleSprite, BulletOrder);

            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            CircleCollider2D circle = go.AddComponent<CircleCollider2D>();
            circle.isTrigger = true;
            circle.radius = ProjectileColliderRadiusRate * GetSpriteSize(s_circleSprite).x;

            return go;
        }

        /// <summary>
        /// 作業用のオブジェクトをプレハブとして保存し（すでにあれば上書き）、作業用のオブジェクトは消す。
        /// 保存したプレハブの T コンポーネントを返す。
        /// </summary>
        private static T SavePrefab<T>(GameObject root, string path) where T : Component
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            s_prefabCount++;
            return prefab != null ? prefab.GetComponent<T>() : null;
        }

        // =====================================================================
        // 2. プレイヤー
        // =====================================================================

        /// <summary>プレイヤーの弾のプレハブを作る。</summary>
        private static PlayerBullet BuildPlayerBulletPrefab()
        {
            GameObject go = CreateRoundProjectileObject("PlayerBullet", BulletColor, PlayerBulletDiameter);

            PlayerBullet bullet = go.AddComponent<PlayerBullet>();
            SerializedObject so = new SerializedObject(bullet);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            return SavePrefab<PlayerBullet>(go, PlayerBulletPrefabPath);
        }

        /// <summary>
        /// プレイヤーのプレハブを作る。
        /// 構成：PlayerN（物理・操作）→ VisualRoot（向きと上下で反転する）→ Body / FacingMarker / FirePoint
        /// </summary>
        private static void BuildPlayerPrefab(string name, PlayerId id, Color color, PlayerConfig config,
            PlayerBullet bulletPrefab, string path)
        {
            GameObject root = new GameObject(name);

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f; // 重力は GravityBody2D がかける
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = PlayerBodySize;
            box.sharedMaterial = s_noFrictionMaterial;

            root.AddComponent<GravityBody2D>();
            LocalCoopInputHandler input = root.AddComponent<LocalCoopInputHandler>();
            PlayerController player = root.AddComponent<PlayerController>();

            // 見た目（PlayerController がこの Scale をひっくり返して、向きと上下を表す）
            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, PlayerBodySize, color, s_squareSprite, PlayerOrder);
            CreateSpriteObject("FacingMarker", visualRoot, PlayerMarkerPosition, PlayerMarkerSize, Color.white,
                s_squareSprite, PlayerOrder + DetailOrderOffset);
            Transform firePoint = CreatePoint("FirePoint", visualRoot, PlayerFirePointPosition);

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

            // プレイヤーは子どもも含めて Ignore Raycast レイヤーにする
            SetLayerRecursively(root, PlayerLayer);

            SavePrefab<PlayerController>(root, path);
        }

        /// <summary>
        /// 2人をつなぐ紐のプレハブを作る。
        /// 2人の参照は空のまま（PlayerTether がシーンから自動で探す）。
        /// </summary>
        private static void BuildPlayerTetherPrefab()
        {
            GameObject go = new GameObject("PlayerTether");
            go.AddComponent<LineRenderer>();
            go.AddComponent<PlayerTether>();
            SavePrefab<PlayerTether>(go, PlayerTetherPrefabPath);
        }

        // =====================================================================
        // 3. 敵
        // =====================================================================

        /// <summary>
        /// 地上を歩くエイリアンのプレハブを作る。
        /// 構成：GroundAlienEnemy（物理・動き）→ VisualRoot → Body / Eye
        /// </summary>
        private static void BuildGroundEnemyPrefab(EnemyConfig enemyConfig)
        {
            GameObject root = new GameObject("GroundAlienEnemy");

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f; // 重力は GravityBody2D がかける
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = GroundEnemyBodySize;

            root.AddComponent<GravityBody2D>();
            EnemyController enemy = root.AddComponent<EnemyController>();

            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, GroundEnemyBodySize, AlienColor, s_squareSprite,
                EnemyOrder);
            CreateSpriteObject("Eye", visualRoot, GroundEnemyEyePosition, GroundEnemyEyeSize, AlienEyeColor,
                s_squareSprite, EnemyOrder + DetailOrderOffset);

            SerializedObject so = new SerializedObject(enemy);
            SetObject(so, "_config", enemyConfig);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            SetObject(so, "_visualRoot", visualRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<EnemyController>(root, GroundEnemyPrefabPath);
        }

        /// <summary>
        /// 空中に浮かんで弾を撃つエイリアンのプレハブを作る。
        /// 構成：FlyingShooterAlien（物理・射撃）→ VisualRoot → Body / Rotor / Eye / FirePoint
        /// </summary>
        private static void BuildFlyingEnemyPrefab(BossProjectile projectilePrefab)
        {
            GameObject root = new GameObject("FlyingShooterAlien");

            // 重力を受けず、自分で上下にふわふわ動く（FlyingShooterEnemy の Awake でも Kinematic にしている）
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            CircleCollider2D circle = root.AddComponent<CircleCollider2D>();
            circle.radius = FlyingEnemyBodyRadius;

            FlyingShooterEnemy enemy = root.AddComponent<FlyingShooterEnemy>();

            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, FlyingEnemyBodySize, DroneBodyColor, s_circleSprite,
                EnemyOrder);
            CreateSpriteObject("Rotor", visualRoot, FlyingEnemyRotorPosition, FlyingEnemyRotorSize, DroneRotorColor,
                s_squareSprite, EnemyOrder + DetailOrderOffset);
            CreateSpriteObject("Eye", visualRoot, FlyingEnemyEyePosition, FlyingEnemyEyeSize, DroneEyeColor,
                s_squareSprite, EnemyOrder + DetailOrderOffset);
            Transform firePoint = CreatePoint("FirePoint", visualRoot, FlyingEnemyFirePointPosition);

            SerializedObject so = new SerializedObject(enemy);
            SetInt(so, "_maxHp", FlyingEnemyMaxHp);
            SetObject(so, "_projectilePrefab", projectilePrefab);
            SetObject(so, "_firePoint", firePoint);
            SetBool(so, "_isTelegraphEnabled", true);
            SetObject(so, "_visualRoot", visualRoot);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<FlyingShooterEnemy>(root, FlyingEnemyPrefabPath);
        }

        // =====================================================================
        // 4. ギミック
        // =====================================================================

        /// <summary>
        /// 吸引型機雷のプレハブを作る。
        /// 見た目は中心のコアの円だけ。吸引範囲のリングは GravityAttractionMine が実行時に自動で作る。
        /// </summary>
        private static void BuildAttractionMinePrefab()
        {
            GameObject root = new GameObject("GravityAttractionMine");
            GravityAttractionMine mine = root.AddComponent<GravityAttractionMine>();

            float coreDiameter = MineCoreRadius * 2f;
            CreateSpriteObject("Core", root.transform, Vector3.zero, new Vector2(coreDiameter, coreDiameter),
                MineCoreColor, s_circleSprite, GimmickOrder);

            SerializedObject so = new SerializedObject(mine);
            SetFloat(so, "_attractRadius", MineAttractRadius);
            SetFloat(so, "_coreRadius", MineCoreRadius);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<GravityAttractionMine>(root, AttractionMinePrefabPath);
        }

        /// <summary>
        /// 撃つと落とせる瓦礫のプレハブを作る。
        /// 落下軌道と着弾地点の予兆ラインは ReleasableFallingDebris が実行時に自動で作る。
        /// </summary>
        private static void BuildFallingDebrisPrefab(bool respawns)
        {
            GameObject root = CreateSpriteObject("ReleasableFallingDebris", null, Vector3.zero, FallingDebrisSize,
                DebrisColor, s_squareSprite, GimmickOrder);

            // 最初は空中に固定（ReleasableFallingDebris の Awake でも Kinematic にしている）
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            root.AddComponent<BoxCollider2D>(); // スプライトの大きさに自動で合う
            ReleasableFallingDebris debris = root.AddComponent<ReleasableFallingDebris>();

            SerializedObject so = new SerializedObject(debris);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            SetInt(so, "_unlockHp", FallingDebrisUnlockHp);
            SetBool(so, "_shouldDropImmediatelyOnRelease", true);
            SetBool(so, "_isPreviewEnabled", true);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            if (respawns)
            {
                root.name = "RespawningFallingWall";
                root.transform.localScale = new Vector3(BreakableWallSize.x, BreakableWallSize.y, 1f);
                root.AddComponent<RespawningFallingWall>();
            }
            SavePrefab<ReleasableFallingDebris>(root, respawns
                ? GimmickFolder + "/RespawningFallingWall.prefab" : FallingDebrisPrefabPath);
        }

        /// <summary>
        /// 崩れる壁のプレハブを作る。
        /// BreakableWall（GravityObjectBase）は Rigidbody2D と GravityBody2D も必要なので一緒に付ける。
        /// </summary>
        private static void BuildBreakableWallPrefab(GimmickConfig gimmickConfig)
        {
            GameObject root = CreateSpriteObject("BreakableWall", null, Vector3.zero, BreakableWallSize, WallColor,
                s_squareSprite, GimmickOrder);

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f; // 重力は GravityBody2D がかける
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            root.AddComponent<BoxCollider2D>(); // スプライトの大きさに自動で合う
            root.AddComponent<GravityBody2D>();
            BreakableWall wall = root.AddComponent<BreakableWall>();

            SerializedObject so = new SerializedObject(wall);
            SetObject(so, "_config", gimmickConfig);
            SetLayerMask(so, "_crushTargetLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<BreakableWall>(root, BreakableWallPrefabPath);
        }

        // =====================================================================
        // 5. ボスと弾
        // =====================================================================

        /// <summary>飛行敵などが使う、昔からあるボス弾（BossProjectile）のプレハブを作る。</summary>
        private static BossProjectile BuildLegacyProjectilePrefab()
        {
            GameObject go = CreateRoundProjectileObject("BossProjectile_Legacy", BossProjectileColor,
                BossBulletDiameter);

            BossProjectile projectile = go.AddComponent<BossProjectile>();
            SerializedObject so = new SerializedObject(projectile);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(go, DefaultLayer);
            return SavePrefab<BossProjectile>(go, LegacyProjectilePrefabPath);
        }

        /// <summary>
        /// ボス戦で撃つ弾のプレハブを作る。
        /// T には StraightBossBullet / WaveBossBullet のどちらかを指定する。
        /// </summary>
        private static BossBulletBase BuildBossBulletPrefab<T>(string name, Color color, string path)
            where T : BossBulletBase
        {
            GameObject go = CreateRoundProjectileObject(name, color, BossBulletDiameter);

            T bullet = go.AddComponent<T>();
            SerializedObject so = new SerializedObject(bullet);
            SetLayerMask(so, "_groundLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(go, DefaultLayer);
            return SavePrefab<T>(go, path);
        }

        /// <summary>
        /// ボスのレーザーのプレハブを作る。
        /// 線の見た目（LineRenderer）は BossLaserBeam が実行時に自動で作る。
        /// _coverLayers に Default を入れて、遮蔽物ブロックでレーザーが止まるようにする。
        /// </summary>
        private static BossLaserBeam BuildLaserBeamPrefab()
        {
            GameObject go = new GameObject("BossLaserBeam");
            BossLaserBeam laser = go.AddComponent<BossLaserBeam>();

            SerializedObject so = new SerializedObject(laser);
            SetLayerMask(so, "_coverLayers", DefaultLayerMask);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(go, DefaultLayer);
            return SavePrefab<BossLaserBeam>(go, LaserBeamPrefabPath);
        }

        /// <summary>
        /// ボスのプレハブを作る。
        /// 構成：BossAlien（物理・動き）→ VisualRoot → Body / Eye、SpawnPoint、FirePoint
        /// 道すじ（ウェイポイント）はステージごとに違うので、シーンに置いてから設定する。
        /// </summary>
        private static void BuildBossPrefab(BossConfig bossConfig, BossProjectile legacyProjectile,
            BossBulletBase straightBullet, BossBulletBase waveBullet, BossLaserBeam laserBeam)
        {
            GameObject root = new GameObject("BossAlien");

            // ボスは自分で決まった道すじを動くので Kinematic（重力や押し合いで動かない）
            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.size = BossBodySize;
            box.isTrigger = true;

            BossController boss = root.AddComponent<BossController>();

            Transform visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(root.transform, false);
            CreateSpriteObject("Body", visualRoot, Vector3.zero, BossBodySize, BossColor, s_squareSprite, BossOrder);
            CreateSpriteObject("Eye", visualRoot, BossEyePosition, BossEyeSize, BossEyeColor, s_squareSprite,
                BossOrder + DetailOrderOffset);

            Transform spawnPoint = CreatePoint("SpawnPoint", root.transform, BossSpawnPointPosition);
            Transform firePoint = CreatePoint("FirePoint", root.transform, BossFirePointPosition);

            SerializedObject so = new SerializedObject(boss);
            SetObject(so, "_config", bossConfig);
            SetObject(so, "_visualRoot", visualRoot);
            SetObject(so, "_spawnPoint", spawnPoint);
            SetObject(so, "_firePoint", firePoint);
            SetObject(so, "_projectilePrefab", legacyProjectile);
            SetObjectArray(so, "_bulletPrefabs", new Object[] { straightBullet, waveBullet });
            SetObject(so, "_laserPrefab", laserBeam);
            SetBool(so, "_shouldResetHpOnBattleStart", true);
            SetBool(so, "_isBattleSpawningEnabled", false);
            SetBool(so, "_shouldMixDestructibleInBattle", false);
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<BossController>(root, BossPrefabPath);
        }

        // =====================================================================
        // 6. マップパーツ
        // =====================================================================

        /// <summary>動かない四角いブロック（床・壁・遮蔽物）のプレハブを作る。</summary>
        private static void BuildBlockPrefab(string name, Vector2 size, Color color, string path)
        {
            GameObject block = CreateBlock(name, null, Vector3.zero, size, color);
            SavePrefab<BoxCollider2D>(block, path);
        }

        /// <summary>動かない四角いブロックを1つ作る（見た目＋BoxCollider2D、Default レイヤー）。</summary>
        private static GameObject CreateBlock(string name, Transform parent, Vector3 localPosition, Vector2 size,
            Color color)
        {
            GameObject block = CreateSpriteObject(name, parent, localPosition, size, color, s_squareSprite,
                StageOrder);
            block.AddComponent<BoxCollider2D>(); // スプライトの大きさに自動で合う
            block.layer = DefaultLayer;
            return block;
        }

        /// <summary>
        /// 空中抜けゲートのプレハブを作る。
        /// 上ブロックと下ブロックの間に AirGapHeight の隙間があり、重力反転などで空中を抜けて通る。
        /// 原点（ルートの位置）が隙間のちょうど真ん中になる。
        /// </summary>
        private static void BuildAirGapGatePrefab()
        {
            GameObject root = new GameObject("AirGapGate");

            float blockOffsetY = (AirGapHeight + AirGapBlockSize.y) * 0.5f;
            CreateBlock("TopBlock", root.transform, new Vector3(0f, blockOffsetY, 0f), AirGapBlockSize, StageColor);
            CreateBlock("BottomBlock", root.transform, new Vector3(0f, -blockOffsetY, 0f), AirGapBlockSize,
                StageColor);

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<Transform>(root, AirGapGatePrefabPath);
        }

        /// <summary>
        /// ボス部屋の入口に置くトリガーのプレハブを作る。
        /// プレイヤーが入るとボス戦が始まる。ボスの参照は空のまま（BossArenaTrigger がシーンから自動で探す）。
        /// </summary>
        private static void BuildBossArenaTriggerPrefab()
        {
            GameObject root = new GameObject("BossArenaTrigger");

            BoxCollider2D box = root.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = ArenaTriggerSize;
            root.AddComponent<BossArenaTrigger>();

            // 範囲が分かる半透明のガイド（当たり判定なし）
            CreateSpriteObject("Guide", root.transform, Vector3.zero, ArenaTriggerSize, ArenaGuideColor,
                s_squareSprite, StageOrder);

            SetLayerRecursively(root, DefaultLayer);
            SavePrefab<BossArenaTrigger>(root, BossArenaTriggerPrefabPath);
        }

        // =====================================================================
        // [SerializeField] への書き込み
        // =====================================================================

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
                string message = $"[PrefabCatalogBuilder] {targetName} に [SerializeField] \"{propertyName}\" が見つかりません。" +
                    "スクリプトのフィールド名が変わっていないか確認してください。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

            if (property.propertyType != expectedType)
            {
                string message = $"[PrefabCatalogBuilder] {targetName}.{propertyName} の型が {property.propertyType} です" +
                    $"（{expectedType} のつもりで値を入れようとしました）。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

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

        /// <summary>参照（コンポーネント・アセット）の [SerializeField] に値を入れる。</summary>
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
                string message = $"[PrefabCatalogBuilder] {so.targetObject.GetType().Name}.{propertyName} は配列ではありません。";
                Debug.LogError(message);
                throw new System.InvalidOperationException(message);
            }

            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }
    }
}
