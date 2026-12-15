using UnityEditor;
using UnityEngine;

// 着地点を置くときに、その場所で喜んだときのカメラの視点をシーンビューで確かめるボタン。
[CustomEditor(typeof(GoalLandingPoint))]
public sealed class GoalLandingPointEditor : Editor
{
    private const float DefaultAspect = 16f / 9f;
    private const float DefaultSceneFieldOfView = 60f;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Yは床の高さ、青い矢印がキャラの正面です。ボタンを押すと、ここで喜んだときのカメラの視点にシーンビューを合わせます。", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("着地した直後の視点"))
            {
                AlignSceneView((GoalLandingPoint)target, isEnd: false);
            }

            if (GUILayout.Button("最後のポーズの視点"))
            {
                AlignSceneView((GoalLandingPoint)target, isEnd: true);
            }
        }

        // カメラの視点は望遠なので、そのままだとシーンビューを動かしにくい。
        if (GUILayout.Button("シーンビューの画角を戻す") && SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.cameraSettings.fieldOfView = DefaultSceneFieldOfView;
            SceneView.lastActiveSceneView.Repaint();
        }
    }

    private static void AlignSceneView(GoalLandingPoint point, bool isEnd)
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        GoalAnimationProfile profile = FindProfile();
        if (sceneView == null || profile == null || profile.CameraModel == null || profile.CameraClip == null)
        {
            Debug.LogWarning("GoalLandingPointEditor: シーンビューか、GoalPresentationのアニメーションの設定（カメラ）がありません", point);
            return;
        }

        GameObject root = GoalCameraWork.CreateClipCamera(profile.CameraModel, point.Position, point.Rotation, out GameObject instance, out Camera camera);
        try
        {
            if (camera == null)
            {
                return;
            }

            float clipTime = isEnd ? profile.CameraClip.length : profile.CreateTimeline().ToClipTime(0f);
            profile.CameraClip.SampleAnimation(instance, clipTime);
            sceneView.orthographic = false;
            sceneView.cameraSettings.fieldOfView = GoalCameraWork.GetVerticalFieldOfView(camera, DefaultAspect);
            sceneView.AlignViewToObject(camera.transform);
            sceneView.Repaint();
        }
        finally
        {
            DestroyImmediate(root);
        }
    }

    private static GoalAnimationProfile FindProfile()
    {
        var presentation = FindFirstObjectByType<GoalPresentation>(FindObjectsInactive.Include);
        if (presentation == null)
        {
            return null;
        }

        SerializedProperty animations = new SerializedObject(presentation).FindProperty("_rankAnimations");
        return animations.arraySize > 0
            ? animations.GetArrayElementAtIndex(0).FindPropertyRelative("Profile").objectReferenceValue as GoalAnimationProfile
            : null;
    }
}
