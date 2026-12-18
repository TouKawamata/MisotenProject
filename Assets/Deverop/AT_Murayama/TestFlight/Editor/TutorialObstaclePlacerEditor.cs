using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AT_Murayama.TestFlight.Editor
{
    // TutorialObstaclePlacer のインスペクター。既定の配置を入れる・障害物を作り直すボタンと、配置の確認を出す。
    [CustomEditor(typeof(TutorialObstaclePlacer))]
    public sealed class TutorialObstaclePlacerEditor : UnityEditor.Editor
    {
        private readonly List<string> _log = new List<string>();

        public override void OnInspectorGUI()
        {
            TutorialObstaclePlacer placer = (TutorialObstaclePlacer)target;

            EditorGUILayout.BeginVertical("box");
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            EditorGUILayout.LabelField("🧱 チュートリアルの障害物の配置", titleStyle);
            EditorGUILayout.HelpBox(
                "下の一覧（距離と塞ぐ側）を変えたら「障害物を作り直す」を押してください。生成したものは子の " + placer.ContainerName + " にまとめます（作り直すと中身は消えます）。\n" +
                "障害物はコースギミックの継承元（CourseGimmickBase）を継承した、体を止める障害物です。",
                MessageType.Info);

            DrawSectionInfo(placer);

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("区間に合わせて既定の配置を入れる"))
                {
                    _log.Clear();
                    TutorialObstacleGenerator.SetDefaultEntries(placer, _log);
                }

                if (GUILayout.Button("仮の色のマテリアルを入れる"))
                {
                    _log.Clear();
                    TutorialObstacleGenerator.AssignMissingMaterials(placer, _log);
                }

                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("🧱 障害物を作り直す", GUILayout.Height(28)))
                {
                    _log.Clear();
                    Undo.IncrementCurrentGroup();
                    int group = Undo.GetCurrentGroup();
                    TutorialObstacleGenerator.Regenerate(placer, _log);
                    Undo.CollapseUndoOperations(group);
                    EditorSceneManager.MarkSceneDirty(placer.gameObject.scene);
                }
            }

            if (_log.Count > 0)
            {
                EditorGUILayout.HelpBox(string.Join("\n", _log), MessageType.None);
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(6);
            DrawDefaultInspector();
        }

        private static void DrawSectionInfo(TutorialObstaclePlacer placer)
        {
            TutorialDirector director = placer.Director;
            if (director == null || placer.SectionIndex >= director.Sections.Count)
            {
                EditorGUILayout.HelpBox("進行役（Director）か区間の番号が正しくありません。", MessageType.Warning);
                return;
            }

            TutorialSection section = director.Sections[placer.SectionIndex];
            EditorGUILayout.LabelField("区間", $"{placer.SectionIndex + 1}. {section.Name}（{section.StartDistance:F0}m → {section.GoalDistance:F0}m）");
            if (!section.IsMovementSection)
            {
                EditorGUILayout.HelpBox("この区間は移動の区間ではありません。", MessageType.Warning);
            }

            foreach (TutorialObstaclePlacer.Entry entry in placer.Entries)
            {
                if (entry.Distance < section.StartDistance || entry.Distance > section.GoalDistance)
                {
                    EditorGUILayout.HelpBox($"距離 {entry.Distance:F0}m の障害物が区間の外にあります。", MessageType.Warning);
                }
            }
        }
    }
}
