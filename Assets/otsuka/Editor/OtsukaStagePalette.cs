using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityGame.Editor
{
    /// <summary>
    /// 大塚用のステージ配置パレット（Tools → Stage Palette (Otsuka)）。
    /// 共有の Stage Palette（Assets/Scripts/Editor/StagePalette.cs）と同じ使い方で、
    /// 共通部品に加えて、Assets/otsuka/MapParts に置いたプレハブもボタンに並ぶ。
    /// MapParts にプレハブを増やしたら、「部品を読み込み直す」を押すと反映される。
    ///
    /// ※ このファイルは Editor フォルダーの中に置く（ゲームのビルドには入らない、エディター専用のスクリプト）。
    /// </summary>
    public class OtsukaStagePalette : EditorWindow
    {
        // 自分で作った部品を置くフォルダー
        private const string MyPartsFolder = "Assets/otsuka/MapParts";

        // ボタンを横に何個並べるか
        private const int ButtonColumns = 3;

        // ボタン1段ぶんの高さ
        private const float ButtonRowHeight = 35f;

        // 共有パレットと同じ、共通部品（パスとボタンの文字）
        private static readonly string[] SharedPartPaths = {
            "Assets/Prefabs/Enemies/GroundAlienEnemy.prefab",
            "Assets/Prefabs/Enemies/FlyingShooterAlien.prefab",
            "Assets/Prefabs/Gimmicks/ReleasableFallingDebris.prefab",
            "Assets/Prefabs/Gimmicks/GravityAttractionMine.prefab",
            "Assets/Prefabs/MapParts/AirGapGate.prefab",
            "Assets/Prefabs/MapParts/BossCoverBlock.prefab",
            "Assets/Prefabs/MapParts/FloorBlock_4x1.prefab",
            "Assets/Prefabs/MapParts/FloorBlock_8x1.prefab",
            "Assets/Prefabs/MapParts/WallBlock_1x4.prefab",
            "Assets/Prefabs/Gimmicks/RespawningFallingWall.prefab",
            "Assets/Prefabs/Enemies/SwarmSerpentEnemy.prefab", "Assets/Prefabs/Enemies/RushStrikerEnemy.prefab"
        };
        private static readonly string[] SharedPartLabels = {
            "地上敵", "飛行敵", "射撃で落下", "吸引機雷", "空中ゲート", "遮蔽物", "床 4", "床 8", "壁 4", "復活落下壁（10秒）", "群泳敵（蛇型）", "往復突進敵"
        };

        // パレットに並べる部品（共通部品 ＋ 自分の部品）のパスとボタンの文字
        private readonly List<string> _partPaths = new List<string>();
        private readonly List<string> _partLabels = new List<string>();

        private int _brush;          // 今選んでいる部品の番号
        private bool _painting;      // 配置モードがオンか
        private float _grid = 0.5f;  // 置く位置の刻み幅（メートル）

        [MenuItem("Tools/Stage Palette (Otsuka)")]
        private static void Open() => GetWindow<OtsukaStagePalette>("Stage Palette (Otsuka)");

        private void OnEnable()
        {
            LoadParts();
            SceneView.duringSceneGui += Paint;
        }

        private void OnDisable() => SceneView.duringSceneGui -= Paint;

        /// <summary>共通部品と、MapParts フォルダーのプレハブを一覧にする。</summary>
        private void LoadParts()
        {
            _partPaths.Clear();
            _partLabels.Clear();

            _partPaths.AddRange(SharedPartPaths);
            _partLabels.AddRange(SharedPartLabels);

            // フォルダーがまだ無ければ、共通部品だけにする
            if (!AssetDatabase.IsValidFolder(MyPartsFolder))
            {
                return;
            }

            // MapParts フォルダーの中のプレハブを全部探す。ボタンの文字はファイル名にする
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { MyPartsFolder });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                _partPaths.Add(path);
                _partLabels.Add(System.IO.Path.GetFileNameWithoutExtension(path));
            }

            // 部品が減って番号がはみ出したら、先頭に戻す
            if (_brush >= _partPaths.Count)
            {
                _brush = 0;
            }
        }

        private void OnGUI()
        {
            int rowCount = Mathf.CeilToInt((float)_partLabels.Count / ButtonColumns);
            _brush = GUILayout.SelectionGrid(_brush, _partLabels.ToArray(), ButtonColumns,
                GUILayout.Height(rowCount * ButtonRowHeight));

            if (GUILayout.Button("部品を読み込み直す（MapParts に増やしたら押す）"))
            {
                LoadParts();
            }

            _grid = EditorGUILayout.Slider("グリッド (m)", _grid, 0.25f, 2f);
            _painting = GUILayout.Toggle(_painting, "配置モード", "Button");
            EditorGUILayout.HelpBox(
                "Sceneでクリックして配置。Shift＋クリックで部品を削除。Escで通常操作。Ctrl+Zで戻す。保存後に▶で試遊。\n" +
                $"自分の部品は {MyPartsFolder} に置く。",
                MessageType.Info);
        }

        /// <summary>Scene ビューでのクリックを見て、部品を置いたり消したりする。</summary>
        private void Paint(SceneView view)
        {
            // 配置モードがオフ・再生中・プレハブ編集中は何もしない
            if (!_painting || EditorApplication.isPlayingOrWillChangePlaymode ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                return;
            }

            Event e = Event.current;

            // Esc で配置モードを終わる
            if (e.keyCode == KeyCode.Escape && e.type == EventType.KeyDown)
            {
                _painting = false;
                Repaint();
                return;
            }

            // Alt を押している間は、ふつうの画面操作（視点の回転など）を優先する
            if (e.alt)
            {
                return;
            }

            // マウスの位置を、ゲームの平面（Z = 0）の上の点に直して、グリッドに合わせる
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!new Plane(Vector3.forward, Vector3.zero).Raycast(ray, out float depth))
            {
                return;
            }
            Vector3 point = ray.GetPoint(depth);
            point = new Vector3(Mathf.Round(point.x / _grid), Mathf.Round(point.y / _grid)) * _grid;

            // 置く場所の目印（四角と部品名）を描く
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            Handles.color = e.shift ? Color.red : Color.cyan;
            Handles.DrawWireCube(point, new Vector3(_grid, _grid, 0));
            Handles.Label(point, e.shift ? "削除" : _partLabels[_brush]);
            if (e.type == EventType.MouseMove)
            {
                view.Repaint();
            }

            // 左クリックのときだけ、置く・消す
            if (e.type != EventType.MouseDown || e.button != 0)
            {
                return;
            }

            if (e.shift)
            {
                DeletePartAt(e.mousePosition);
            }
            else
            {
                GameObject part = Place(_partPaths[_brush], point);
                if (part != null)
                {
                    Undo.RegisterCreatedObjectUndo(part, "Place stage part");
                    Selection.activeGameObject = part;
                }
            }
            e.Use();
        }

        /// <summary>クリックした場所にある部品を消す（パレットに並んでいる部品だけ）。</summary>
        private void DeletePartAt(Vector2 mousePosition)
        {
            GameObject hit = HandleUtility.PickGameObject(mousePosition, false);
            if (hit == null)
            {
                return;
            }

            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(hit);
            if (root == null)
            {
                return;
            }

            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root);
            if (_partPaths.Contains(path))
            {
                Undo.DestroyObjectImmediate(root);
            }
        }

        /// <summary>プレハブを今開いているシーンに置く。</summary>
        private static GameObject Place(string path, Vector3 point)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null)
            {
                Debug.LogWarning($"[OtsukaStagePalette] プレハブが見つかりません: {path}");
                return null;
            }

            var part = (GameObject)PrefabUtility.InstantiatePrefab(asset, SceneManager.GetActiveScene());
            part.transform.position = point;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
            return part;
        }
    }
}
