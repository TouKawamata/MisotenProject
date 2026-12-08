using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AT_Murayama.TestFlight.Editor
{
    // 障害物の配置（TutorialObstaclePlacer）から、障害物を生成する処理（エディタ専用）。
    // 配置のインスペクターと、テストフライトシーンのビルダー（⑤）の両方から使う。変更はすべてUndoで戻せる。
    public static class TutorialObstacleGenerator
    {
        public const string MaterialFolder = "Assets/Deverop/AT_Murayama/TestFlight/Materials";

        // 既定の配置の枚数（仕様書の左右移動：4枚）。
        public const int DefaultObstacleCount = 4;

        // 仮の色。左右は仕様書どおり（左＝赤、右＝水色）。上下は未定（ユーザー確認事項 U2）なので仮の色。
        private static readonly Color LeftColor = new Color(1f, 0.15f, 0.15f, 1f);
        private static readonly Color RightColor = new Color(0.35f, 0.85f, 1f, 1f);
        private static readonly Color UpColor = new Color(1f, 0.8f, 0.1f, 1f);
        private static readonly Color DownColor = new Color(0.35f, 1f, 0.45f, 1f);

        // 色ごとのマテリアル（URP Unlit）を返す。無ければ作る。
        public static Material GetOrCreateMaterial(ETutorialObstacleSide side)
        {
            string path = $"{MaterialFolder}/TF_Obstacle_{side}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                Debug.LogError("TutorialObstacleGenerator: Universal Render Pipeline/Unlit シェーダーが見つかりません");
                return null;
            }

            EnsureFolder(MaterialFolder);
            material = new Material(shader) { name = $"TF_Obstacle_{side}" };
            material.SetColor("_BaseColor", GetColor(side));
            AssetDatabase.CreateAsset(material, path);
            AssetDatabase.SaveAssets();
            return material;
        }

        // 未設定の色だけ、マテリアルを入れる。
        public static void AssignMissingMaterials(TutorialObstaclePlacer placer, List<string> log)
        {
            SerializedObject serialized = new SerializedObject(placer);
            AssignIfMissing(serialized, "_leftMaterial", ETutorialObstacleSide.Left, log);
            AssignIfMissing(serialized, "_rightMaterial", ETutorialObstacleSide.Right, log);
            AssignIfMissing(serialized, "_upMaterial", ETutorialObstacleSide.Up, log);
            AssignIfMissing(serialized, "_downMaterial", ETutorialObstacleSide.Down, log);
            serialized.ApplyModifiedProperties();
        }

        // 進行役の区間に合わせて、既定の配置（区間を等分した位置に4枚、左右／上下を交互）を入れる。
        public static bool SetDefaultEntries(TutorialObstaclePlacer placer, List<string> log)
        {
            TutorialDirector director = placer.Director;
            if (director == null || placer.SectionIndex >= director.Sections.Count)
            {
                log?.Add($"⚠️ {placer.name}：進行役か区間の番号が正しくないため、既定の配置を入れられません");
                return false;
            }

            TutorialSection section = director.Sections[placer.SectionIndex];
            bool isVertical = section.Kind == ETutorialSectionKind.MoveVertical;
            float length = section.GoalDistance - section.StartDistance;

            Undo.RecordObject(placer, "既定の配置");
            placer.Entries.Clear();
            for (int i = 0; i < DefaultObstacleCount; i++)
            {
                float distance = section.StartDistance + length * (i + 1) / (DefaultObstacleCount + 1);
                ETutorialObstacleSide side = isVertical
                    ? (i % 2 == 0 ? ETutorialObstacleSide.Up : ETutorialObstacleSide.Down)
                    : (i % 2 == 0 ? ETutorialObstacleSide.Left : ETutorialObstacleSide.Right);
                placer.Entries.Add(new TutorialObstaclePlacer.Entry(Mathf.Round(distance), side));
            }

            EditorUtility.SetDirty(placer);
            log?.Add($"✅ {placer.name}：区間「{section.Name}」に既定の配置（{DefaultObstacleCount}枚）を入れました");
            return true;
        }

        // コンテナの中身を消して、配置の一覧どおりに障害物を作り直す。
        public static bool Regenerate(TutorialObstaclePlacer placer, List<string> log)
        {
            CourseSpline course = placer.CourseSpline;
            if (course == null)
            {
                log?.Add($"❌ {placer.name}：Course Spline が未設定です");
                return false;
            }

            int obstacleLayer = LayerMask.NameToLayer(CourseGimmickBase.ObstacleLayerName);
            if (obstacleLayer < 0)
            {
                log?.Add($"❌ {CourseGimmickBase.ObstacleLayerName} レイヤーがありません");
                return false;
            }

            Transform container = placer.transform.Find(placer.ContainerName);
            if (container != null)
            {
                for (int i = container.childCount - 1; i >= 0; i--)
                {
                    Undo.DestroyObjectImmediate(container.GetChild(i).gameObject);
                }
            }
            else
            {
                GameObject containerObject = new GameObject(placer.ContainerName);
                Undo.RegisterCreatedObjectUndo(containerObject, "障害物を作り直す");
                Undo.SetTransformParent(containerObject.transform, placer.transform, "障害物を作り直す");
                containerObject.transform.localPosition = Vector3.zero;
                containerObject.transform.localRotation = Quaternion.identity;
                container = containerObject.transform;
            }

            float courseLength = course.TotalLength;
            for (int i = 0; i < placer.Entries.Count; i++)
            {
                TutorialObstaclePlacer.Entry entry = placer.Entries[i];
                if (courseLength > 0f && (entry.Distance < 0f || entry.Distance > courseLength))
                {
                    log?.Add($"⚠️ {placer.name}：{i + 1}枚目の距離 {entry.Distance:F0}m がコースの外（0〜{courseLength:F0}m）のため飛ばしました");
                    continue;
                }

                GameObject obstacleObject = new GameObject($"Obstacle_{i + 1:00}_{entry.Side}_{entry.Distance:F0}m");
                Undo.RegisterCreatedObjectUndo(obstacleObject, "障害物を作り直す");
                Undo.SetTransformParent(obstacleObject.transform, container, "障害物を作り直す");
                obstacleObject.layer = obstacleLayer;

                Vector3 position = course.EvaluatePositionByDistance(entry.Distance);
                Vector3 forward = course.EvaluateForwardByDistance(entry.Distance);
                Vector3 up = course.EvaluateUpByDistance(entry.Distance);
                obstacleObject.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, up));

                TutorialObstacle obstacle = obstacleObject.AddComponent<TutorialObstacle>();
                obstacle.Configure(entry.Side, course.GetTunnelRadiusByDistance(entry.Distance), placer.CoverRatio, placer.Thickness);

                MeshRenderer meshRenderer = obstacleObject.GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = placer.GetMaterial(entry.Side);
                meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
            }

            log?.Add($"✅ {placer.name}：障害物を {placer.Entries.Count} 枚作り直しました（塞ぐ幅 {placer.CoverRatio:P0}）");
            return true;
        }

        private static void AssignIfMissing(SerializedObject serialized, string fieldName, ETutorialObstacleSide side, List<string> log)
        {
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null || property.objectReferenceValue != null)
            {
                return;
            }

            property.objectReferenceValue = GetOrCreateMaterial(side);
            log?.Add($"✅ {serialized.targetObject.name}：{side} の色に仮のマテリアルを入れました");
        }

        private static Color GetColor(ETutorialObstacleSide side)
        {
            switch (side)
            {
                case ETutorialObstacleSide.Right:
                    return RightColor;
                case ETutorialObstacleSide.Up:
                    return UpColor;
                case ETutorialObstacleSide.Down:
                    return DownColor;
                default:
                    return LeftColor;
            }
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
