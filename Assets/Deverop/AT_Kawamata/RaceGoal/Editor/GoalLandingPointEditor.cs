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
        GoalAnimationProfile profile = FindProfile(out GoalCameraPattern pattern);
        if (sceneView != null && profile != null && pattern != null && pattern.KeyCount > 0)
        {
            GoalClipTimeline timeline = profile.CreateTimeline();
            GoalCameraPatternEditor.AlignSceneView(point, pattern.Evaluate(timeline, profile.FrameRate, isEnd ? timeline.EndSeconds : 0f));
            return;
        }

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

    // 1位のアニメーションの設定と、実際に使われるカメラワーク。
    private static GoalAnimationProfile FindProfile(out GoalCameraPattern pattern)
    {
        pattern = null;
        var presentation = FindFirstObjectByType<GoalPresentation>(FindObjectsInactive.Include);
        if (presentation == null)
        {
            return null;
        }

        var serialized = new SerializedObject(presentation);
        SerializedProperty animations = serialized.FindProperty("_rankAnimations");
        GoalAnimationProfile profile = animations.arraySize > 0
            ? animations.GetArrayElementAtIndex(0).FindPropertyRelative("Profile").objectReferenceValue as GoalAnimationProfile
            : null;

        pattern = serialized.FindProperty("_cameraPattern").objectReferenceValue as GoalCameraPattern;
        if (pattern == null && profile != null)
        {
            pattern = profile.CameraPattern;
        }

        return profile;
    }
}
