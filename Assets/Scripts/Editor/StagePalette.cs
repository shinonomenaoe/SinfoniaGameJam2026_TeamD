using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GravityGame.Editor
{
    public class StagePalette : EditorWindow
    {
        private static readonly string[] Paths = {
            "Enemies/GroundAlienEnemy", "Enemies/FlyingShooterAlien",
            "Gimmicks/ReleasableFallingDebris", "Gimmicks/GravityAttractionMine",
            "MapParts/AirGapGate", "MapParts/BossCoverBlock", "MapParts/FloorBlock_4x1",
            "MapParts/FloorBlock_8x1", "MapParts/WallBlock_1x4",
            "Gimmicks/RespawningFallingWall",
            "Enemies/SwarmSerpentEnemy", "Enemies/RushStrikerEnemy"
        };
        private static readonly string[] Labels = {
            "地上敵", "飛行敵", "射撃で落下", "吸引機雷", "空中ゲート", "遮蔽物", "床 4", "床 8", "壁 4", "復活落下壁（10秒）", "群泳敵（蛇型）", "往復突進敵"
        };
        private int _brush;
        private bool _painting;
        private float _grid = 0.5f;

        [MenuItem("Tools/Stage Palette")]
        private static void Open() => GetWindow<StagePalette>("Stage Palette");
        private void OnEnable() => SceneView.duringSceneGui += Paint;
        private void OnDisable() => SceneView.duringSceneGui -= Paint;

        private void OnGUI()
        {
            _brush = GUILayout.SelectionGrid(_brush, Labels, 3, GUILayout.Height(140));
            _grid = EditorGUILayout.Slider("グリッド (m)", _grid, 0.25f, 2f);
            _painting = GUILayout.Toggle(_painting, "配置モード", "Button");
            EditorGUILayout.HelpBox("Sceneでクリックして配置。Shift＋クリックで部品を削除。Escで通常操作。Ctrl+Zで戻す。保存後に▶で試遊。", MessageType.Info);
        }

        private void Paint(SceneView view)
        {
            if (!_painting || EditorApplication.isPlayingOrWillChangePlaymode ||
                PrefabStageUtility.GetCurrentPrefabStage() != null) return;
            Event e = Event.current;
            if (e.keyCode == KeyCode.Escape && e.type == EventType.KeyDown)
            {
                _painting = false;
                Repaint();
                return;
            }
            if (e.alt) return;
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            if (!new Plane(Vector3.forward, Vector3.zero).Raycast(ray, out float depth)) return;
            Vector3 point = ray.GetPoint(depth);
            point = new Vector3(Mathf.Round(point.x / _grid), Mathf.Round(point.y / _grid)) * _grid;
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            Handles.color = e.shift ? Color.red : Color.cyan;
            Handles.DrawWireCube(point, new Vector3(_grid, _grid, 0));
            Handles.Label(point, e.shift ? "削除" : Labels[_brush]);
            if (e.type == EventType.MouseMove) view.Repaint();
            if (e.type != EventType.MouseDown || e.button != 0) return;
            if (e.shift)
            {
                GameObject hit = HandleUtility.PickGameObject(e.mousePosition, false);
                if (hit != null)
                {
                    GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(hit);
                    if (root != null && System.Array.Exists(Paths, p =>
                        PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(root) == PathFor(p)))
                        Undo.DestroyObjectImmediate(root);
                }
            }
            else
            {
                GameObject part = Place(_brush, point, null);
                Undo.RegisterCreatedObjectUndo(part, "Place stage part");
                Selection.activeGameObject = part;
            }
            e.Use();
        }

        private static string PathFor(string p) => $"Assets/Prefabs/{p}.prefab";

        private static GameObject Place(int id, Vector3 point, Transform parent)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(PathFor(Paths[id]));
            var part = (GameObject)PrefabUtility.InstantiatePrefab(asset, SceneManager.GetActiveScene());
            if (parent != null) part.transform.SetParent(parent, false);
            part.transform.position = point;
            PrefabUtility.RecordPrefabInstancePropertyModifications(part.transform);
            return part;
        }

        internal static void BuildCourse()
        {
            Transform zone = new GameObject("01 Intro").transform;
            void Add(int id, float x, float y) => Place(id, new Vector3(x, y), zone);
            Add(0,-7,-5); Add(0,-5,-5); Add(0,-3,-5);
            Add(5,0,-4.2f);
            Add(2,5,4.8f);
            Add(0,4,-5); Add(0,5,-5); Add(0,6,-5);

            zone = new GameObject("02 Flight").transform;
            Add(1,10,3); Add(3,13,-3); Add(4,18,0);
            Add(1,22,0); Add(1,26,-4);

            zone = new GameObject("03 Pursuit").transform;
            Add(3,29,3); Add(2,33,4.8f);
            Add(0,32,-5); Add(0,33,-5); Add(0,34,-5);
            Add(1,36,2); Add(4,39,0); Add(1,43,-3);

            zone = new GameObject("04 Arena").transform;
            Add(5,52,-4.2f); Add(5,64,4.2f); Add(2,58,4.8f);
        }
    }
}
