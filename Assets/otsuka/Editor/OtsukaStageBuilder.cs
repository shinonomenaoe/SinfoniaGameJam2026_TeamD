using System.Collections.Generic;
using GravityGame.Boss;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityGame.Editor
{
    /// <summary>
    /// 大塚用：4フェーズのステージを、今開いているシーンに自動で組み立てるメニュー。
    /// （Tools → Otsuka → 4フェーズのステージを組み立てる）
    ///
    /// 【ステージ構成】大破した宇宙船内部で、逃げるボスを追いかける。プレイ時間の目安は約6分。
    ///   Phase 1 導入・操作習得 … 1階だけで広くシンプル。最後に初めて上の階へ上がる。
    ///   Phase 2 ギミック・戦闘 … 上下の移動が入る。空中ゲートが出てくる。
    ///   Phase 3 ボスの猛攻     … 上下の移動が多く、ジグザグ・3段の通路・中段の足場も重なる。
    ///   Phase 4 ボス決戦       … 固定画面のボス部屋。復活落下壁はここだけに置く。
    ///
    /// 【上下の移動のしくみ】
    /// ステージは高さ 12 メートルの「階」が縦に重なっていて、階と階は床と天井を共有している。
    ///   上がる（GoUp）  … 天井に穴があいている。下の階で重力を上に反転すると、穴を通って上の階の天井に着く。
    ///   下がる（GoDown）… 床に穴があいている。重力が下なら、そのまま穴に落ちて下の階の床に着く。
    /// 床・天井・壁はこのメニューが作る（シーンにもとからある Floor / Ceiling / LeftWall / RightWall は非表示にする）。
    ///
    /// 【しくみ】
    /// 「区画」（雑魚の群れ・床の壁・空中ゲート・上がる・下がる…）を左から順に並べる。
    /// 区画を置くたびに置き場所（s_cursorX）が右へ、階（s_floorIndex）が上下に動く。
    /// 最後に、通った道すじに合わせて地形・カメラの範囲・ボス部屋・ボスのルートを作る。
    ///
    /// 【調整のしかた】
    /// BuildPhase1〜3 の区画の並びを書き換えて、もう一度メニューを実行する。
    /// もう一度実行すると、前に組み立てたステージは消して作り直す（Scene で手で動かした分も戻る）。
    /// </summary>
    public static class OtsukaStageBuilder
    {
        // ------------------------------------------------------------
        // ステージの形
        // ------------------------------------------------------------
        private const float CourseStartX = -20f;      // コースの左端（いちばん左の壁のすぐ右）
        private const float FloorHeight = 12f;        // 1階ぶんの高さ（床の上面から天井の下面までは 11）
        private const float SlabOffsetY = 6f;         // 階の真ん中から、床・天井の板の真ん中までの距離
        private const float WallHeight = 13f;         // 階の左右の壁の高さ（床と天井の板まで届く）
        private const float ShaftWidth = 4f;          // 上下に移動する穴の幅
        private const float ArenaWidth = 28f;         // ボス部屋の幅（BossArenaTrigger の範囲と同じ）
        private const float CameraBoundsHalfHeight = 7.8f; // カメラが動ける範囲の、階の真ん中からの高さ

        // ボスが逃げ始める位置（今のシーンのボスの位置）
        private static readonly Vector2 BossStart = new Vector2(-5.5f, 1.8f);

        // ボスが逃げるとき、階の真ん中より少し上を飛ぶ
        private const float BossChaseHeight = 2f;

        // ボス戦でボスが動き回る地点（ボス部屋の左端からの距離, 階の真ん中からの高さ）
        private static readonly Vector2[] BattleWaypointOffsets =
        {
            new Vector2(22f, 2.8f),
            new Vector2(22f, -1.2f),
            new Vector2(15f, 2.8f),
            new Vector2(15f, -1.2f),
        };

        // もとからある地形（このメニューが代わりに作るので非表示にする）
        private static readonly string[] OriginalTerrainNames = { "Floor", "Ceiling", "LeftWall", "RightWall" };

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
        private const string RespawnWall = "Assets/Prefabs/Gimmicks/RespawningFallingWall.prefab";
        private const string GatePrefab = "Assets/Prefabs/MapParts/AirGapGate.prefab";
        private const string Cover = "Assets/Prefabs/MapParts/BossCoverBlock.prefab";
        private const string Wall = "Assets/Prefabs/MapParts/WallBlock_1x4.prefab";
        private const string Floor4 = "Assets/Prefabs/MapParts/FloorBlock_4x1.prefab";
        private const string Floor8 = "Assets/Prefabs/MapParts/FloorBlock_8x1.prefab";

        // よく使う高さ（階の真ん中からの Y。実際の Y は「階の高さ ＋ これ」）
        private const float OnFloor = -5f;            // 地上敵を床に立たせる高さ
        private const float DebrisOnCeiling = 4.8f;   // 瓦礫（1.2 角）を天井に付ける高さ
        private const float DebrisOnFloor = -4.8f;
        private const float RespawnWallOnCeiling = 4f; // 復活落下壁（高さ 3）を天井に付ける高さ
        private const float WallFromFloor = -3.5f;     // 壁（高さ 4）を床から立てる高さ
        private const float WallFromCeiling = 3.5f;
        private const float CoverOnFloor = -4.2f;      // 遮蔽物（高さ 2.6）を床に置く高さ
        private const float CoverOnCeiling = 4.2f;
        private const float CorridorUpperY = 2.5f;     // 3段の通路の、上と下の仕切りの高さ
        private const float CorridorLowerY = -2.5f;
        private const float Middle = 0f;

        // 区画の中で、最初の部品を置くまでの余白
        private const float SectionMargin = 2f;

        /// <summary>
        /// 1つの階を左から右へ通る「区間」。上下に移動するたびに、新しい区間が始まる。
        /// 地形とカメラの範囲は、この区間の並びから作る。
        /// </summary>
        private class Segment
        {
            public int FloorIndex;          // 何階か（0 がスタートの階。上が +、下が -）
            public float StartX;            // 区間の左端
            public float EndX;              // 区間の右端
            public bool HasFloorHoleAtStart;   // 下の階から上がってきた（床の左端に穴）
            public bool HasCeilingHoleAtStart; // 上の階から下りてきた（天井の左端に穴）
            public bool HasFloorHoleAtEnd;     // 下の階へ下りていく（床の右端に穴）
            public bool HasCeilingHoleAtEnd;   // 上の階へ上がっていく（天井の右端に穴）

            public float CenterY => FloorIndex * FloorHeight;
        }

        // 組み立て中の状態
        private static Transform s_currentGroup;   // 今置いている部品の入れ先（フェーズのグループ）
        private static float s_cursorX;            // 次の区画を置き始める X
        private static int s_floorIndex;           // 今いる階
        private static Segment s_currentSegment;   // 今の区間
        private static readonly List<Segment> s_segments = new List<Segment>();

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
                $"今開いているシーン「{scene.name}」を、上下にも移動する4フェーズのステージ（約6分）にします。\n\n" +
                "・前のコース（01 Intro 〜 04 Arena）と、前に組み立てたステージは消します\n" +
                "・もとの Floor / Ceiling / LeftWall / RightWall は非表示にして、地形をこのメニューで作ります\n" +
                "・カメラの範囲・ボス部屋・ボスのルートも、新しい道すじに合わせて作り直します\n\n" +
                "組み立てたあとは Ctrl+S で保存してください（Ctrl+Z で取り消せます）。",
                "組み立てる", "やめる");
            if (!shouldBuild)
            {
                return;
            }

            RemoveOldStage();
            HideOriginalTerrain(scene);

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Build Otsuka Stage");

            // 1階（0 階）の左端から始める
            s_segments.Clear();
            s_cursorX = CourseStartX;
            s_floorIndex = 0;
            s_currentSegment = new Segment { FloorIndex = 0, StartX = CourseStartX };

            BuildPhase1(root.transform);
            BuildPhase2(root.transform);
            BuildPhase3(root.transform);

            // コースの終わりがボス部屋の入り口。ボス部屋は最後の階の続き
            float arenaStartX = s_cursorX;
            float arenaY = s_floorIndex * FloorHeight;
            BuildPhase4(root.transform, arenaStartX);

            s_currentSegment.EndX = arenaStartX + ArenaWidth;
            s_segments.Add(s_currentSegment);

            BuildTerrain(root.transform);
            SetCameraBounds();
            SetBossArena(arenaStartX, arenaY);
            SetChaseRoute(arenaStartX, arenaY);

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[OtsukaStageBuilder] 「{scene.name}」に組み立てました。区間 {s_segments.Count} 個、" +
                      $"ボス部屋は X {arenaStartX:0}〜{arenaStartX + ArenaWidth:0}・高さ {arenaY:0}。Ctrl+S で保存してください。");
        }

        // ============================================================
        // Phase 1｜導入・操作習得（1階だけ。最後に初めて上がる）
        // ============================================================
        private static void BuildPhase1(Transform root)
        {
            StartGroup(root, "Phase1_Intro");

            Open(12f);               // スタート地点（プレイヤーは X -15 あたり）
            Enemies(2);              // 射撃を覚える
            Open(6f);
            FloorWall();             // 重力反転で天井へ
            Open(6f);
            DebrisCombo();           // 瓦礫を撃って落とし、3体まとめて倒す
            Open(6f);
            CeilingWall();           // 反転して床へ戻る
            Open(6f);
            Flyer(Middle);           // 初めての飛行敵
            Open(6f);
            Enemies(3);
            Open(6f);
            GoUp();                  // 初めての「上がる」：天井の穴へ重力を上に反転
            Open(6f);
            Enemies(2);
            Flyer(1f);
            Open(6f);
        }

        // ============================================================
        // Phase 2｜ギミック・戦闘（上がる・下がるが入ってくる）
        // ============================================================
        private static void BuildPhase2(Transform root)
        {
            StartGroup(root, "Phase2_Gimmick");

            Gate();                  // 初めての空中ゲート
            Open(4f);
            Enemies(2);
            CeilingWall();
            DebrisCombo();
            GoDown();                // 初めての「下がる」：床の穴に落ちる
            Open(4f);
            CoverOnFloorSection();
            Flyer(3f);
            Gate();
            Open(4f);
            DebrisCombo();
            GoUp();
            FlyerPair();
            Zigzag(2, 9f);           // 床・天井の壁が交互に2枚（間隔は広め）
            GoUp();                  // 2階ぶん上がる
            Enemies(3);
            Gate();
            CoverOnCeilingSection();
            DebrisCombo();
            Open(4f);
            FloorWall();
            Flyer(Middle);
            DebrisCombo();
            Open(6f);
        }

        // ============================================================
        // Phase 3｜ボスの猛攻（上下の移動が多く、休む区間がほぼ無い）
        // ============================================================
        private static void BuildPhase3(Transform root)
        {
            StartGroup(root, "Phase3_Rush");

            Zigzag(3, 7f);           // 交互の壁が3枚。間隔が狭い
            FlyerPair();
            GoDown();
            DebrisCombo();
            Gate();
            Gate();                  // 空中ゲートの連続
            Corridor(16f);           // 上・中・下の3段に分かれた通路
            GoDown();
            FlyerPair();
            DebrisCombo();
            Zigzag(4, 6f);           // さらに狭いジグザグが4枚
            GoUp();
            MidPlatform();           // 中段の足場（反転の途中で引っかかる）
            FlyerPair();
            Gate();
            Enemies(4);
            GoUp();
            CoverOnFloorSection();
            CoverOnCeilingSection();
            Corridor(16f);
            GoDown();
            Zigzag(2, 6f);
            DebrisCombo();
            Gate();
            FlyerPair();
            Enemies(3);
            Open(6f);                // ボス部屋の前で、ひと息つく
        }

        // ============================================================
        // Phase 4｜ボス決戦（ボス部屋：入り口から 28 メートル）
        // ============================================================
        private static void BuildPhase4(Transform root, float arenaStartX)
        {
            StartGroup(root, "Phase4_Arena");
            float a = arenaStartX;

            Add(Cover, a + 6f, CoverOnFloor);
            Add(Cover, a + 10f, CoverOnCeiling);
            Add(Cover, a + 18f, CoverOnFloor);
            Add(Cover, a + 22f, CoverOnCeiling);

            Add(Debris, a + 8f, DebrisOnCeiling);
            AddUpwardDebris(a + 20f);   // 床の瓦礫。重力が上のときに撃つと、天井側のボスへ落ちていく

            // ボスが動き回る2つの列（a+15 と a+22）の間の天井
            Add(RespawnWall, a + 18.5f, RespawnWallOnCeiling);
        }

        // ============================================================
        // 上下の移動
        // ============================================================

        /// <summary>
        /// 上の階へ上がる。今の階の天井の右端に穴をあけて、そこから上の階が始まる。
        /// 下の階で重力を上に反転すると、穴を通って上の階の天井に着く。
        /// </summary>
        private static void GoUp()
        {
            ChangeFloor(+1);
        }

        /// <summary>
        /// 下の階へ下りる。今の階の床の右端に穴をあけて、そこから下の階が始まる。
        /// 重力が下なら、歩いて穴に落ちれば下の階の床に着く。
        /// </summary>
        private static void GoDown()
        {
            ChangeFloor(-1);
        }

        /// <summary>今の区間を穴のところで終わらせて、上か下の階で新しい区間を始める。</summary>
        private static void ChangeFloor(int direction)
        {
            float holeStartX = s_cursorX + SectionMargin;
            float holeEndX = holeStartX + ShaftWidth;
            bool isUp = direction > 0;

            // 今の区間は穴の右端で終わり。上がるなら天井に、下がるなら床に穴
            s_currentSegment.EndX = holeEndX;
            s_currentSegment.HasCeilingHoleAtEnd = isUp;
            s_currentSegment.HasFloorHoleAtEnd = !isUp;
            s_segments.Add(s_currentSegment);

            // 新しい区間は穴の左端から始まる。上がってきたなら床に、下りてきたなら天井に穴
            s_floorIndex += direction;
            s_currentSegment = new Segment
            {
                FloorIndex = s_floorIndex,
                StartX = holeStartX,
                HasFloorHoleAtStart = isUp,
                HasCeilingHoleAtStart = !isUp,
            };

            // 穴の上（または下）には部品を置かない
            s_cursorX = holeEndX + SectionMargin;
        }

        // ============================================================
        // 区画（左から順に置いていく部品のまとまり）
        // どの区画も、今の s_cursorX から置き始めて、使った幅だけ s_cursorX を進める。
        // ============================================================

        /// <summary>何も置かない区間（休憩・助走）。</summary>
        private static void Open(float length)
        {
            s_cursorX += length;
        }

        /// <summary>床に雑魚を count 体、1.5 メートルおきに並べる。</summary>
        private static void Enemies(int count)
        {
            const float spacing = 1.5f;
            for (int i = 0; i < count; i++)
            {
                Add(GroundEnemy, s_cursorX + SectionMargin + i * spacing, OnFloor);
            }
            s_cursorX += SectionMargin * 2f + count * spacing;
        }

        /// <summary>床から立つ壁。天井へ反転しないと進めない。</summary>
        private static void FloorWall()
        {
            Add(Wall, s_cursorX + 3f, WallFromFloor);
            s_cursorX += 6f;
        }

        /// <summary>天井から下がる壁。床へ反転しないと進めない。</summary>
        private static void CeilingWall()
        {
            Add(Wall, s_cursorX + 3f, WallFromCeiling);
            s_cursorX += 6f;
        }

        /// <summary>
        /// 床に置く瓦礫（下から上へ落ちる）。
        /// ふつうの瓦礫は「Drop Toward Floor」がオンで、重力に関係なく必ず下へ落ちる。
        /// ここではそれをオフにして置くので、撃ったときの重力の向きへ落ちる。
        /// （重力が上なら天井へ。重力が下のときに撃つと、すぐ床にぶつかって消える）
        /// </summary>
        private static void AddUpwardDebris(float x)
        {
            GameObject debris = Add(Debris, x, DebrisOnFloor);
            if (debris == null)
            {
                return;
            }

            Component falling = debris.GetComponent("ReleasableFallingDebris");
            if (falling == null)
            {
                return;
            }

            SerializedObject so = new SerializedObject(falling);
            so.FindProperty("_dropTowardFloor").boolValue = false;
            so.ApplyModifiedProperties();
        }

        /// <summary>床の雑魚3体と、その真上の天井の瓦礫。撃って落とすとまとめて倒せる。</summary>
        private static void DebrisCombo()
        {
            float center = s_cursorX + 3.5f;
            Add(GroundEnemy, center - 1f, OnFloor);
            Add(GroundEnemy, center, OnFloor);
            Add(GroundEnemy, center + 1f, OnFloor);
            Add(Debris, center, DebrisOnCeiling);
            s_cursorX += 7f;
        }
        /// <summary>飛行敵を1体、指定した高さに置く。</summary>
        private static void Flyer(float y)
        {
            Add(FlyingEnemy, s_cursorX + 2.5f, y);
            s_cursorX += 5f;
        }

        /// <summary>飛行敵を上と下に1体ずつ。</summary>
        private static void FlyerPair()
        {
            Add(FlyingEnemy, s_cursorX + 2f, 3f);
            Add(FlyingEnemy, s_cursorX + 4f, -3f);
            s_cursorX += 6f;
        }

        /// <summary>空中ゲート。反転の途中で、真ん中の隙間を抜ける。</summary>
        private static void Gate()
        {
            Add(GatePrefab, s_cursorX + 3.5f, Middle);
            s_cursorX += 7f;
        }

        /// <summary>床の遮蔽物。弾を防げる。床を歩いているときは反転してよける。</summary>
        private static void CoverOnFloorSection()
        {
            Add(Cover, s_cursorX + 2.5f, CoverOnFloor);
            s_cursorX += 5f;
        }

        /// <summary>天井の遮蔽物。</summary>
        private static void CoverOnCeilingSection()
        {
            Add(Cover, s_cursorX + 2.5f, CoverOnCeiling);
            s_cursorX += 5f;
        }

        /// <summary>
        /// 床と天井の壁を交互に count 枚、gap メートルおきに並べる（床から始める）。
        /// gap を小さくするほど、反転を素早く繰り返す必要があって難しくなる。
        /// </summary>
        private static void Zigzag(int count, float gap)
        {
            for (int i = 0; i < count; i++)
            {
                bool isFloorSide = i % 2 == 0;
                Add(Wall, s_cursorX + SectionMargin + i * gap, isFloorSide ? WallFromFloor : WallFromCeiling);
            }
            s_cursorX += SectionMargin + (count - 1) * gap + 4f;
        }

        /// <summary>
        /// 上・中・下の3段に分かれた通路（宇宙船の通路）。length メートル分、8 メートルの床を上下に並べる。
        /// 下の段には雑魚、真ん中には飛行敵を置く。
        /// </summary>
        private static void Corridor(float length)
        {
            const float blockWidth = 8f;
            float start = s_cursorX + SectionMargin;
            int blockCount = Mathf.Max(1, Mathf.RoundToInt(length / blockWidth));

            for (int i = 0; i < blockCount; i++)
            {
                float centerX = start + blockWidth / 2f + i * blockWidth;
                Add(Floor8, centerX, CorridorUpperY);
                Add(Floor8, centerX, CorridorLowerY);
            }

            float corridorCenter = start + blockCount * blockWidth / 2f;
            Add(GroundEnemy, corridorCenter - 2f, OnFloor);
            Add(GroundEnemy, corridorCenter + 2f, OnFloor);
            Add(FlyingEnemy, corridorCenter, Middle);

            s_cursorX = start + blockCount * blockWidth + SectionMargin;
        }

        /// <summary>中段に浮いた足場（4 メートル）。反転の途中で上か下に乗る。</summary>
        private static void MidPlatform()
        {
            Add(Floor4, s_cursorX + 3.5f, Middle);
            s_cursorX += 7f;
        }

        // ============================================================
        // 地形（床・天井・壁）を区間の並びから作る
        // ============================================================
        private static void BuildTerrain(Transform root)
        {
            StartGroup(root, "Terrain");

            foreach (Segment segment in s_segments)
            {
                float y = segment.CenterY;

                // 床：上がってきた区間は左端に、下りていく区間は右端に穴
                float floorStart = segment.StartX + (segment.HasFloorHoleAtStart ? ShaftWidth : 0f);
                float floorEnd = segment.EndX - (segment.HasFloorHoleAtEnd ? ShaftWidth : 0f);
                AddSlab(floorStart, floorEnd, y - SlabOffsetY);

                // 天井：下りてきた区間は左端に、上がっていく区間は右端に穴
                float ceilingStart = segment.StartX + (segment.HasCeilingHoleAtStart ? ShaftWidth : 0f);
                float ceilingEnd = segment.EndX - (segment.HasCeilingHoleAtEnd ? ShaftWidth : 0f);
                AddSlab(ceilingStart, ceilingEnd, y + SlabOffsetY);

                // 区間の左右の壁（穴の外側をふさぐ）
                AddWallColumn(segment.StartX - 0.5f, y);
                AddWallColumn(segment.EndX + 0.5f, y);
            }
        }

        /// <summary>startX 〜 endX に、厚さ 1 の床（天井）の板を置く。8 メートルの床を横に伸ばして使う。</summary>
        private static void AddSlab(float startX, float endX, float y)
        {
            float width = endX - startX;
            if (width <= 0f)
            {
                return;
            }

            GameObject slab = Add(Floor8, (startX + endX) / 2f, 0f);
            if (slab == null)
            {
                return;
            }

            // Add は階の高さを足すので、地形は Y を直接入れ直す
            slab.transform.position = new Vector3((startX + endX) / 2f, y, 0f);
            Vector3 scale = slab.transform.localScale;
            slab.transform.localScale = new Vector3(width, scale.y, scale.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(slab.transform);
        }

        /// <summary>階の高さいっぱいの壁を x に置く。壁（高さ 4）を縦に伸ばして使う。</summary>
        private static void AddWallColumn(float x, float floorCenterY)
        {
            GameObject wall = Add(Wall, x, 0f);
            if (wall == null)
            {
                return;
            }

            wall.transform.position = new Vector3(x, floorCenterY, 0f);
            Vector3 scale = wall.transform.localScale;
            wall.transform.localScale = new Vector3(scale.x, WallHeight, scale.z);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wall.transform);
        }

        // ============================================================
        // カメラ・ボス部屋・ボスのルート
        // ============================================================

        /// <summary>
        /// カメラが動ける範囲（CameraBounds）を、区間の並びに合わせた階段の形にする。
        /// 上の縁を左から右へ、下の縁を右から左へたどって、1つの多角形を作る。
        /// </summary>
        private static void SetCameraBounds()
        {
            GameObject bounds = FindInScene("CameraBounds");
            if (bounds == null)
            {
                return;
            }

            PolygonCollider2D polygon = bounds.GetComponent<PolygonCollider2D>();
            if (polygon == null)
            {
                return;
            }

            float h = CameraBoundsHalfHeight;
            var points = new List<Vector2>();
            int last = s_segments.Count - 1;

            // 上の縁（左 → 右）。上がるところは新しい区間の左端で、下がるところは今の区間の右端で段になる
            points.Add(new Vector2(s_segments[0].StartX - 1f, s_segments[0].CenterY + h));
            for (int i = 0; i < last; i++)
            {
                Segment now = s_segments[i];
                Segment next = s_segments[i + 1];
                float stepX = next.FloorIndex > now.FloorIndex ? next.StartX : now.EndX;
                points.Add(new Vector2(stepX, now.CenterY + h));
                points.Add(new Vector2(stepX, next.CenterY + h));
            }
            points.Add(new Vector2(s_segments[last].EndX + 1f, s_segments[last].CenterY + h));

            // 下の縁（右 → 左）。上がるところは今の区間の右端で、下がるところは新しい区間の左端で段になる
            points.Add(new Vector2(s_segments[last].EndX + 1f, s_segments[last].CenterY - h));
            for (int i = last - 1; i >= 0; i--)
            {
                Segment now = s_segments[i];
                Segment next = s_segments[i + 1];
                float stepX = next.FloorIndex > now.FloorIndex ? now.EndX : next.StartX;
                points.Add(new Vector2(stepX, next.CenterY - h));
                points.Add(new Vector2(stepX, now.CenterY - h));
            }
            points.Add(new Vector2(s_segments[0].StartX - 1f, s_segments[0].CenterY - h));

            Undo.RecordObject(polygon, "Resize Camera Bounds");
            polygon.pathCount = 1;
            polygon.SetPath(0, points.ToArray());
        }

        /// <summary>ボス部屋の入り口の目印・ボス戦が始まる範囲・固定カメラの中心・ボス戦の巡回地点を動かす。</summary>
        private static void SetBossArena(float arenaStartX, float arenaY)
        {
            float arenaCenterX = arenaStartX + ArenaWidth / 2f;

            SetPosition("BossArena_EntranceMarker", new Vector2(arenaStartX, arenaY));
            SetPosition("BossArenaTrigger", new Vector2(arenaCenterX, arenaY));

            GameObject trigger = FindInScene("BossArenaTrigger");
            Component bridge = trigger != null ? trigger.GetComponent("MockBossArenaBridge") : null;
            if (bridge != null)
            {
                SerializedObject so = new SerializedObject(bridge);
                so.FindProperty("_arenaCenter").vector2Value = new Vector2(arenaCenterX, arenaY);
                so.ApplyModifiedProperties();
            }
            else
            {
                Debug.LogWarning("[OtsukaStageBuilder] BossArenaTrigger の MockBossArenaBridge が見つかりません。ボス部屋のカメラは動かしませんでした。");
            }

            GameObject battleGroup = FindInScene("BattleWaypoints");
            if (battleGroup == null)
            {
                return;
            }
            int count = Mathf.Min(battleGroup.transform.childCount, BattleWaypointOffsets.Length);
            for (int i = 0; i < count; i++)
            {
                Transform point = battleGroup.transform.GetChild(i);
                Undo.RecordObject(point, "Move Waypoint");
                point.position = new Vector3(arenaStartX + BattleWaypointOffsets[i].x, arenaY + BattleWaypointOffsets[i].y, 0f);
            }
        }

        /// <summary>
        /// ボスが逃げるルートを、区間の並びに合わせて作り直す。
        /// 各区間の真ん中と、上下に移動する穴の真上（真下）を通って、最後はボス部屋に入る。
        /// </summary>
        private static void SetChaseRoute(float arenaStartX, float arenaY)
        {
            BossController boss = Object.FindFirstObjectByType<BossController>();
            GameObject group = FindInScene("ChaseWaypoints");
            if (boss == null || group == null)
            {
                Debug.LogWarning("[OtsukaStageBuilder] Boss か ChaseWaypoints が見つからないので、ボスのルートは作り直しませんでした。");
                return;
            }

            // 道すじの地点を集める
            var positions = new List<Vector2> { BossStart };
            for (int i = 0; i < s_segments.Count; i++)
            {
                Segment segment = s_segments[i];
                bool isArenaSegment = i == s_segments.Count - 1;
                float segmentEndX = isArenaSegment ? arenaStartX : segment.EndX;
                float middleX = (segment.StartX + segmentEndX) / 2f;
                if (middleX > positions[positions.Count - 1].x)
                {
                    positions.Add(new Vector2(middleX, segment.CenterY + BossChaseHeight));
                }

                // 次の階へ移る穴の真ん中（今の階の高さ → 次の階の高さ）
                if (!isArenaSegment)
                {
                    Segment next = s_segments[i + 1];
                    float holeCenterX = segment.EndX - ShaftWidth / 2f;
                    positions.Add(new Vector2(holeCenterX, segment.CenterY + BossChaseHeight));
                    positions.Add(new Vector2(holeCenterX, next.CenterY + BossChaseHeight));
                }
            }
            positions.Add(new Vector2(arenaStartX + BattleWaypointOffsets[0].x - 3f, arenaY + BossChaseHeight));

            // 前の地点を消して、新しく作る
            for (int i = group.transform.childCount - 1; i >= 0; i--)
            {
                Undo.DestroyObjectImmediate(group.transform.GetChild(i).gameObject);
            }

            var waypoints = new Transform[positions.Count];
            for (int i = 0; i < positions.Count; i++)
            {
                GameObject point = new GameObject($"ChaseWaypoints_{i}");
                Undo.RegisterCreatedObjectUndo(point, "Create Waypoint");
                point.transform.SetParent(group.transform, false);
                point.transform.position = new Vector3(positions[i].x, positions[i].y, 0f);
                waypoints[i] = point.transform;
            }

            // ボスに新しいルートを渡す
            SerializedObject so = new SerializedObject(boss);
            SerializedProperty array = so.FindProperty("_chaseWaypoints");
            array.arraySize = waypoints.Length;
            for (int i = 0; i < waypoints.Length; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = waypoints[i];
            }
            so.ApplyModifiedProperties();
        }

        // ============================================================
        // 小さな関数
        // ============================================================

        /// <summary>前に組み立てたステージと、共有の組み立てで作られたグループを消す。</summary>
        private static void RemoveOldStage()
        {
            DestroyIfFound(RootName);
            foreach (string groupName in OldCourseGroupNames)
            {
                DestroyIfFound(groupName);
            }
        }

        /// <summary>もとからある床・天井・左右の壁を非表示にする（消さないので、戻したいときはチェックを入れ直す）。</summary>
        private static void HideOriginalTerrain(Scene scene)
        {
            foreach (string objectName in OriginalTerrainNames)
            {
                GameObject target = FindInScene(objectName);
                if (target != null && target.activeSelf)
                {
                    Undo.RecordObject(target, "Hide Original Terrain");
                    target.SetActive(false);
                }
            }
        }

        /// <summary>フェーズのグループ（空のオブジェクト）を作り、これから置く部品の入れ先にする。</summary>
        private static void StartGroup(Transform root, string groupName)
        {
            s_currentGroup = new GameObject(groupName).transform;
            s_currentGroup.SetParent(root, false);
        }

        /// <summary>
        /// プレハブを (x, 今の階の高さ ＋ y) に置く。プレハブとのつながりは残したまま置く。
        /// 置いたオブジェクトを返す（見つからなければ null）。
        /// </summary>
        private static GameObject Add(string prefabPath, float x, float y)
        {
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (asset == null)
            {
                Debug.LogWarning($"[OtsukaStageBuilder] プレハブが見つかりません: {prefabPath}");
                return null;
            }

            GameObject part = (GameObject)PrefabUtility.InstantiatePrefab(asset, s_currentGroup.gameObject.scene);
            part.transform.SetParent(s_currentGroup, false);
            part.transform.position = new Vector3(x, s_floorIndex * FloorHeight + y, 0f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
            return part;
        }

        /// <summary>
        /// 名前でオブジェクトを探す（非表示のものも探す）。見つからなければ警告を出して null を返す。
        /// </summary>
        private static GameObject FindInScene(string objectName)
        {
            foreach (GameObject rootObject in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (Transform child in rootObject.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == objectName)
                    {
                        return child.gameObject;
                    }
                }
            }

            Debug.LogWarning($"[OtsukaStageBuilder] シーンに「{objectName}」が見つかりません。そのまま進めます。");
            return null;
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

        /// <summary>オブジェクトの位置（X と Y）を変える。</summary>
        private static void SetPosition(string objectName, Vector2 position)
        {
            GameObject target = FindInScene(objectName);
            if (target == null)
            {
                return;
            }

            Undo.RecordObject(target.transform, "Move Stage Object");
            target.transform.position = new Vector3(position.x, position.y, target.transform.position.z);
        }
    }
}
