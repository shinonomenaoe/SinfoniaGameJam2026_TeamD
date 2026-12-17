using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityGame.Editor
{
    /// <summary>
    /// 大塚用：4フェーズのステージを、今開いているシーンに自動で並べるメニュー。
    /// （Tools → Otsuka → 4フェーズのステージを組み立てる）
    ///
    /// 【ステージ構成】大破した宇宙船内部で、逃げるボスを追いかける横スクロール。
    ///   Phase 1 導入・操作習得（20%） … 広くシンプル。雑魚と瓦礫で、射撃と重力反転を覚える。
    ///   Phase 2 ギミック・戦闘（30%） … 床と天井の両方に障害物・敵。反転と射撃を組み合わせて進む。
    ///   Phase 3 ボスの猛攻    （30%） … 雑魚とギミックが増える。避けながら追い詰める。
    ///   Phase 4 ボス決戦      （20%） … 固定画面のボス部屋。遮蔽物と瓦礫を使って戦う。
    ///
    /// 【ステージの長さ】X = -20 〜 120 の 140 メートル
    ///   Phase 1：-20 〜 8 / Phase 2：8 〜 50 / Phase 3：50 〜 92 / Phase 4（ボス部屋）：92 〜 120
    ///   長さに合わせて、床・天井・右の壁・カメラの範囲・ボス部屋・ボスの逃げるルートも動かす。
    ///
    /// 【高さの目安】床の上面 Y = -5.5 / 天井の下面 Y = 5.5 / プレイヤーのスタート X = -15
    ///   地上敵は Y = -5、天井に付ける瓦礫は Y = 4.8、床から立つ壁は Y = -3.5、天井から下がる壁は Y = 3.5
    ///
    /// 配置を変えたいときは、下の BuildPhase1〜4 の数字を書き換えてもう一度メニューを実行する。
    /// もう一度実行すると、前に組み立てたステージは消して作り直す（Scene で手で動かした分も戻る）。
    /// </summary>
    public static class OtsukaStageBuilder
    {
        // ------------------------------------------------------------
        // ステージの長さ（X 座標）
        // ------------------------------------------------------------
        private const float StageLeftX = -21f;     // ステージの左端（左の壁の外側）
        private const float StageRightX = 121f;    // ステージの右端（右の壁の外側）
        private const float RightWallX = 120.5f;   // 右の壁の位置
        private const float ArenaStartX = 92f;     // ボス部屋の入り口
        private const float ArenaCenterX = 106f;   // ボス部屋の真ん中（固定カメラの中心）

        // カメラが動ける範囲の高さ（今のシーンと同じ）
        private const float CameraBoundsHalfHeight = 7.8f;

        // ボスが逃げるときに通る地点（左から順番。最後はボス部屋の中）
        private static readonly Vector2[] ChaseWaypointPositions =
        {
            new Vector2(-5.5f, 1.8f),
            new Vector2(14f, 2.5f),
            new Vector2(36f, 1.0f),
            new Vector2(58f, 2.5f),
            new Vector2(80f, 1.2f),
            new Vector2(111f, 1.8f),
        };

        // ボス戦でボスが動き回る地点（ボス部屋の中）
        private static readonly Vector2[] BattleWaypointPositions =
        {
            new Vector2(114f, 2.8f),
            new Vector2(114f, -1.2f),
            new Vector2(107f, 2.8f),
            new Vector2(107f, -1.2f),
        };

        // ------------------------------------------------------------
        // 置く部品と高さ
        // ------------------------------------------------------------

        // 組み立てた部品をまとめる親オブジェクトの名前
        private const string RootName = "OtsukaStage";

        // 共有の組み立て（StagePalette.BuildCourse）で作られるグループの名前。あれば消す
        private static readonly string[] OldCourseGroupNames = { "01 Intro", "02 Flight", "03 Pursuit", "04 Arena" };

        // 使う部品（共有のプレハブ。中身は変えずに、置くだけ）
        private const string GroundEnemy = "Assets/Prefabs/Enemies/GroundAlienEnemy.prefab";
        private const string FlyingEnemy = "Assets/Prefabs/Enemies/FlyingShooterAlien.prefab";
        private const string Debris = "Assets/Prefabs/Gimmicks/ReleasableFallingDebris.prefab";
        private const string Gate = "Assets/Prefabs/MapParts/AirGapGate.prefab";
        private const string Cover = "Assets/Prefabs/MapParts/BossCoverBlock.prefab";
        private const string Wall = "Assets/Prefabs/MapParts/WallBlock_1x4.prefab";

        // よく使う高さ（Y 座標）
        private const float OnFloor = -5f;        // 地上敵を床に立たせる高さ
        private const float DebrisOnCeiling = 4.8f;
        private const float DebrisOnFloor = -4.8f;
        private const float WallFromFloor = -3.5f;
        private const float WallFromCeiling = 3.5f;
        private const float CoverOnFloor = -4.2f;
        private const float CoverOnCeiling = 4.2f;
        private const float Middle = 0f;

        // 今組み立て中のグループ（Add で置いた部品はここに入る）
        private static Transform s_currentGroup;

        [MenuItem("Tools/Otsuka/4フェーズのステージを組み立てる")]
        private static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("ステージの組み立て", "再生を止めてから実行してください。", "OK");
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            bool shouldBuild = EditorUtility.DisplayDialog("ステージの組み立て",
                $"今開いているシーン「{scene.name}」を、4フェーズのステージ（X -20 〜 120）にします。\n\n" +
                "・前のコース（01 Intro 〜 04 Arena）と、前に組み立てたステージは消します\n" +
                "・床・天井・右の壁・カメラの範囲・ボス部屋・ボスのルートを、新しい長さに合わせて動かします\n\n" +
                "組み立てたあとは Ctrl+S で保存してください（Ctrl+Z で取り消せます）。",
                "組み立てる", "やめる");
            if (!shouldBuild)
            {
                return;
            }

            RemoveOldStage();
            ResizeStage();

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Build Otsuka Stage");

            BuildPhase1(root.transform);
            BuildPhase2(root.transform);
            BuildPhase3(root.transform);
            BuildPhase4(root.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[OtsukaStageBuilder] 「{scene.name}」に4フェーズのステージを組み立てました。Ctrl+S で保存してください。");
        }

        /// <summary>前に組み立てたステージと、共有の組み立てで作られたグループを消す。</summary>
        private static void RemoveOldStage()
        {
            DestroyIfFound(RootName);
            foreach (string groupName in OldCourseGroupNames)
            {
                DestroyIfFound(groupName);
            }
        }

        // ------------------------------------------------------------
        // ステージの長さに合わせて、シーンにある物を動かす
        // ------------------------------------------------------------
        private static void ResizeStage()
        {
            // 床と天井：左端から右端まで届くように、真ん中に置いて横に伸ばす
            float stageWidth = StageRightX - StageLeftX;
            float stageCenterX = (StageLeftX + StageRightX) / 2f;
            SetPositionX("Floor", stageCenterX);
            SetScaleX("Floor", stageWidth);
            SetPositionX("Ceiling", stageCenterX);
            SetScaleX("Ceiling", stageWidth);

            // 右の壁とボス部屋の入り口の目印
            SetPositionX("RightWall", RightWallX);
            SetPositionX("BossArena_EntranceMarker", ArenaStartX);

            // ボス部屋：入ったらボス戦が始まる範囲と、固定カメラの中心
            SetPositionX("BossArenaTrigger", ArenaCenterX);
            SetArenaCameraCenter();

            // カメラが動ける範囲
            SetCameraBounds();

            // ボスのルート
            SetWaypoints("ChaseWaypoints", ChaseWaypointPositions);
            SetWaypoints("BattleWaypoints", BattleWaypointPositions);
        }

        /// <summary>ボス部屋の固定カメラの中心（MockBossArenaBridge の Arena Center）を変える。</summary>
        private static void SetArenaCameraCenter()
        {
            GameObject trigger = FindOrWarn("BossArenaTrigger");
            if (trigger == null)
            {
                return;
            }

            Component bridge = trigger.GetComponent("MockBossArenaBridge");
            if (bridge == null)
            {
                Debug.LogWarning("[OtsukaStageBuilder] BossArenaTrigger に MockBossArenaBridge がありません。ボス部屋のカメラは動かしませんでした。");
                return;
            }

            SerializedObject so = new SerializedObject(bridge);
            SerializedProperty center = so.FindProperty("_arenaCenter");
            center.vector2Value = new Vector2(ArenaCenterX, center.vector2Value.y);
            so.ApplyModifiedProperties();
        }

        /// <summary>カメラが動ける範囲（CameraBounds の四角形）を、ステージの長さに合わせる。</summary>
        private static void SetCameraBounds()
        {
            GameObject bounds = FindOrWarn("CameraBounds");
            if (bounds == null)
            {
                return;
            }

            PolygonCollider2D polygon = bounds.GetComponent<PolygonCollider2D>();
            if (polygon == null)
            {
                return;
            }

            Undo.RecordObject(polygon, "Resize Camera Bounds");
            polygon.pathCount = 1;
            polygon.SetPath(0, new[]
            {
                new Vector2(StageLeftX, -CameraBoundsHalfHeight),
                new Vector2(StageRightX, -CameraBoundsHalfHeight),
                new Vector2(StageRightX, CameraBoundsHalfHeight),
                new Vector2(StageLeftX, CameraBoundsHalfHeight),
            });
        }

        /// <summary>
        /// 地点のグループ（ChaseWaypoints など）の子を、上から順に指定した位置へ動かす。
        /// 子の数が足りないときは、ある分だけ動かす。
        /// </summary>
        private static void SetWaypoints(string groupName, Vector2[] positions)
        {
            GameObject group = FindOrWarn(groupName);
            if (group == null)
            {
                return;
            }

            int count = Mathf.Min(group.transform.childCount, positions.Length);
            for (int i = 0; i < count; i++)
            {
                Transform point = group.transform.GetChild(i);
                Undo.RecordObject(point, "Move Waypoint");
                point.position = new Vector3(positions[i].x, positions[i].y, 0f);
            }

            if (group.transform.childCount != positions.Length)
            {
                Debug.LogWarning($"[OtsukaStageBuilder] {groupName} の地点の数（{group.transform.childCount}）が想定（{positions.Length}）と違います。ある分だけ動かしました。");
            }
        }

        // ------------------------------------------------------------
        // Phase 1｜導入・操作習得（X -20 〜 8）
        // 広くシンプル。まず雑魚を撃つ → 床の壁で重力反転を覚える → 瓦礫で3体まとめて倒す。
        // ------------------------------------------------------------
        private static void BuildPhase1(Transform root)
        {
            StartGroup(root, "Phase1_Intro");

            // 射撃の練習：床に雑魚が2体
            Add(GroundEnemy, -9f, OnFloor);
            Add(GroundEnemy, -7f, OnFloor);

            // 重力反転の練習：床から立つ壁。天井へ反転しないと進めない
            Add(Wall, -3f, WallFromFloor);

            // 瓦礫の練習：床の雑魚3体の真上（天井）に瓦礫。撃って反転すると落ちてまとめて倒せる
            Add(GroundEnemy, 1f, OnFloor);
            Add(GroundEnemy, 2f, OnFloor);
            Add(GroundEnemy, 3f, OnFloor);
            Add(Debris, 2f, DebrisOnCeiling);

            // 最初の飛行敵（真ん中の高さなので、床からも天井からも狙える）
            Add(FlyingEnemy, 6f, Middle);
        }

        // ------------------------------------------------------------
        // Phase 2｜ギミック・戦闘（X 8 〜 50）
        // 床と天井に交互に障害物。反転しながら、飛行敵・空中ゲートを抜ける。
        // ------------------------------------------------------------
        private static void BuildPhase2(Transform root)
        {
            StartGroup(root, "Phase2_Gimmick");

            // 天井から下がる壁 → 床へ戻る
            Add(Wall, 11f, WallFromCeiling);
            Add(GroundEnemy, 13f, OnFloor);
            Add(GroundEnemy, 14f, OnFloor);
            Add(FlyingEnemy, 16f, 1f);

            // 床の壁 → 天井へ。天井の瓦礫を撃って、床の雑魚の上に落とす
            Add(Wall, 19f, WallFromFloor);
            Add(GroundEnemy, 21f, OnFloor);
            Add(GroundEnemy, 22f, OnFloor);
            Add(GroundEnemy, 23f, OnFloor);
            Add(Debris, 22f, DebrisOnCeiling);

            // 空中ゲート：反転の途中で真ん中の隙間を抜ける
            Add(Gate, 26f, Middle);

            // 床の遮蔽物と、下からの飛行敵
            Add(Cover, 29f, CoverOnFloor);
            Add(FlyingEnemy, 31f, -2f);

            // 天井の壁 → 床の雑魚 → 上の飛行敵
            Add(Wall, 34f, WallFromCeiling);
            Add(GroundEnemy, 36f, OnFloor);
            Add(GroundEnemy, 37f, OnFloor);
            Add(FlyingEnemy, 39f, 3f);

            // 2つ目の空中ゲート → 床の壁
            Add(Gate, 42f, Middle);
            Add(Wall, 45f, WallFromFloor);

            // 床側の瓦礫：重力が上のとき、天井に集まった雑魚へ落ちる
            Add(Debris, 47f, DebrisOnFloor);
            Add(FlyingEnemy, 49f, Middle);
        }

        // ------------------------------------------------------------
        // Phase 3｜ボスの猛攻（X 50 〜 92）
        // 敵とギミックの密度を上げて、テンポよく撃ちながら進む。
        // ------------------------------------------------------------
        private static void BuildPhase3(Transform root)
        {
            StartGroup(root, "Phase3_Rush");

            // 雑魚の群れ＋真上の瓦礫
            Add(GroundEnemy, 52f, OnFloor);
            Add(GroundEnemy, 53f, OnFloor);
            Add(GroundEnemy, 54f, OnFloor);
            Add(Debris, 53f, DebrisOnCeiling);

            // 上下から撃ってくる飛行敵
            Add(FlyingEnemy, 56f, 3f);
            Add(FlyingEnemy, 58f, -3f);

            // 天井の壁 → 雑魚 → 空中ゲート
            Add(Wall, 61f, WallFromCeiling);
            Add(GroundEnemy, 63f, OnFloor);
            Add(GroundEnemy, 64f, OnFloor);
            Add(Gate, 67f, Middle);

            // 飛行敵の挟み撃ち
            Add(FlyingEnemy, 70f, 2f);
            Add(FlyingEnemy, 71f, -2f);

            // 床の壁 → 雑魚の群れ＋瓦礫
            Add(Wall, 74f, WallFromFloor);
            Add(GroundEnemy, 76f, OnFloor);
            Add(GroundEnemy, 77f, OnFloor);
            Add(GroundEnemy, 78f, OnFloor);
            Add(Debris, 77f, DebrisOnCeiling);

            // 天井の遮蔽物 → 飛行敵 → 最後の空中ゲート → ボス部屋の前の群れ
            Add(Cover, 81f, CoverOnCeiling);
            Add(FlyingEnemy, 83f, Middle);
            Add(Gate, 86f, Middle);
            Add(GroundEnemy, 88f, OnFloor);
            Add(GroundEnemy, 89f, OnFloor);
            Add(FlyingEnemy, 90f, 2f);
        }

        // ------------------------------------------------------------
        // Phase 4｜ボス決戦（ボス部屋 X 92 〜 120）
        // 床と天井に交互に遮蔽物。瓦礫を落としてボスにぶつけたり、雑魚を一掃したりできる。
        // ------------------------------------------------------------
        private static void BuildPhase4(Transform root)
        {
            StartGroup(root, "Phase4_Arena");

            Add(Cover, 98f, CoverOnFloor);
            Add(Cover, 102f, CoverOnCeiling);
            Add(Cover, 110f, CoverOnFloor);
            Add(Cover, 114f, CoverOnCeiling);

            Add(Debris, 100f, DebrisOnCeiling);
            Add(Debris, 112f, DebrisOnFloor);
        }

        // ------------------------------------------------------------
        // 小さな関数
        // ------------------------------------------------------------

        /// <summary>フェーズのグループ（空のオブジェクト）を作り、これから置く部品の入れ先にする。</summary>
        private static void StartGroup(Transform root, string groupName)
        {
            s_currentGroup = new GameObject(groupName).transform;
            s_currentGroup.SetParent(root, false);
        }

        /// <summary>プレハブを (x, y) に置く。プレハブとのつながりは残したまま置く。</summary>
        private static void Add(string prefabPath, float x, float y)
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (asset == null)
            {
                Debug.LogWarning($"[OtsukaStageBuilder] プレハブが見つかりません: {prefabPath}");
                return;
            }

            GameObject part = (GameObject)PrefabUtility.InstantiatePrefab(asset, s_currentGroup.gameObject.scene);
            part.transform.SetParent(s_currentGroup, false);
            part.transform.position = new Vector3(x, y, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
        }

        /// <summary>名前でオブジェクトを探す。見つからなければ警告を出して null を返す。</summary>
        private static GameObject FindOrWarn(string objectName)
        {
            GameObject found = GameObject.Find(objectName);
            if (found == null)
            {
                Debug.LogWarning($"[OtsukaStageBuilder] シーンに「{objectName}」が見つかりません。動かさずに進めます。");
            }
            return found;
        }

        /// <summary>名前でオブジェクトを探し、あれば消す（Ctrl+Z で戻せる）。</summary>
        private static void DestroyIfFound(string objectName)
        {
            GameObject found = GameObject.Find(objectName);
            if (found != null)
            {
                Undo.DestroyObjectImmediate(found);
            }
        }

        /// <summary>オブジェクトの X 座標だけを変える。</summary>
        private static void SetPositionX(string objectName, float x)
        {
            GameObject target = FindOrWarn(objectName);
            if (target == null)
            {
                return;
            }

            Undo.RecordObject(target.transform, "Move Stage Object");
            Vector3 position = target.transform.position;
            target.transform.position = new Vector3(x, position.y, position.z);
        }

        /// <summary>オブジェクトの横の大きさ（Scale の X）だけを変える。</summary>
        private static void SetScaleX(string objectName, float scaleX)
        {
            GameObject target = FindOrWarn(objectName);
            if (target == null)
            {
                return;
            }

            Undo.RecordObject(target.transform, "Resize Stage Object");
            Vector3 scale = target.transform.localScale;
            target.transform.localScale = new Vector3(scaleX, scale.y, scale.z);
        }
    }
}
