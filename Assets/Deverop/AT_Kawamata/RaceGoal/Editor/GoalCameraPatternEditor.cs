using AT_Murayama.PlayerAnimation;
using UnityEditor;
using UnityEngine;

// カメラワークの視点を、シーンビューで見ながら決めるためのInspector。
// ・コマのつまみを動かすと、その瞬間のキャラを着地点（Player_Position1）に出し、シーンビューをその視点に合わせる。
// ・シーンビューを好きな位置に動かして「取り込む」を押すと、その視点がキーに入る。
// 表示用のキャラはシーンに保存されず、選択を外すと消える。
[CustomEditor(typeof(GoalCameraPattern))]
public sealed class GoalCameraPatternEditor : Editor
{
    private const string RacerProfilePath = "Assets/Deverop/AT_Murayama/PlayerAnimation/Generated/RacerAnimationProfile.asset";
    private const float DefaultSceneFieldOfView = 60f;

    private GameObject _character;
    private float _frame;

    private GoalCameraPattern Pattern => (GoalCameraPattern)target;

    private void OnDisable()
    {
        if (_character != null)
        {
            DestroyImmediate(_character);
        }
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("シーンビューで確認・編集", EditorStyles.boldLabel);

        var presentation = FindFirstObjectByType<GoalPresentation>(FindObjectsInactive.Include);
        if (Application.isPlaying || presentation == null || !TryGetSetup(presentation, out GoalAnimationProfile profile, out GoalLandingPoint point))
        {
            EditorGUILayout.HelpBox("再生を止めて、GoalPresentationのあるシーンを開くと使えます。", MessageType.Info);
            return;
        }

        EditorGUI.BeginChangeCheck();
        _frame = EditorGUILayout.Slider("コマ", _frame, 0f, profile.CharacterClip.length * profile.FrameRate);
        if (EditorGUI.EndChangeCheck() && Pattern.KeyCount > 0)
        {
            GoalClipTimeline timeline = profile.CreateTimeline();
            GoalCameraPose pose = Pattern.Evaluate(timeline, profile.FrameRate, timeline.ToSecondsFromLanding(_frame / profile.FrameRate));
            Show(profile, point, _frame, pose);
        }

        for (int i = 0; i < Pattern.KeyCount; i++)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"{i}（{Pattern.GetKey(i).Frame}コマ）", GUILayout.Width(100f));
                if (GUILayout.Button("見る"))
                {
                    _frame = Mathf.Max(0f, Pattern.GetKey(i).Frame);
                    Show(profile, point, _frame, GoalCameraPattern.ToPose(Pattern.GetKey(i)));
                }

                if (GUILayout.Button("シーンビューの視点を取り込む"))
                {
                    Capture(i, point);
                }
            }
        }

        if (GUILayout.Button("シーンビューの画角を戻す") && SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.cameraSettings.fieldOfView = DefaultSceneFieldOfView;
            SceneView.lastActiveSceneView.Repaint();
        }
    }

    private static bool TryGetSetup(GoalPresentation presentation, out GoalAnimationProfile profile, out GoalLandingPoint point)
    {
        var serialized = new SerializedObject(presentation);
        SerializedProperty animations = serialized.FindProperty("_rankAnimations");
        SerializedProperty points = serialized.FindProperty("_playerPoints");
        profile = animations.arraySize > 0
            ? animations.GetArrayElementAtIndex(0).FindPropertyRelative("Profile").objectReferenceValue as GoalAnimationProfile
            : null;
        point = points.arraySize > 0 ? points.GetArrayElementAtIndex(0).objectReferenceValue as GoalLandingPoint : null;
        return profile != null && profile.CharacterClip != null && point != null;
    }

    // シーンビューを、着地点から見たカメラの視点に合わせる。
    public static void AlignSceneView(GoalLandingPoint point, GoalCameraPose pose)
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null)
        {
            return;
        }

        // シーンビューは「見る点」と「そこからの距離」で置くので、カメラの位置が合うように見る点を決める。
        Quaternion rotation = point.Rotation * pose.Rotation;
        sceneView.orthographic = false;
        sceneView.cameraSettings.fieldOfView = pose.FieldOfView;
        sceneView.LookAtDirect(point.Position + point.Rotation * pose.Position + rotation * Vector3.forward * sceneView.cameraDistance, rotation);
        sceneView.Repaint();
    }

    private void Show(GoalAnimationProfile profile, GoalLandingPoint point, float frame, GoalCameraPose pose)
    {
        ShowCharacter(profile, point, frame);
        AlignSceneView(point, pose);
    }

    private void ShowCharacter(GoalAnimationProfile profile, GoalLandingPoint point, float frame)
    {
        if (_character == null)
        {
            var racerProfile = AssetDatabase.LoadAssetAtPath<RacerAnimationProfile>(RacerProfilePath);
            if (racerProfile == null || racerProfile.ReferenceModelPrefab == null)
            {
                return;
            }

            _character = Instantiate(racerProfile.ReferenceModelPrefab);
            foreach (Transform child in _character.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        _character.transform.SetPositionAndRotation(point.Position, point.Rotation);
        profile.CharacterClip.SampleAnimation(_character, frame / profile.FrameRate);
    }

    // 位置・向き・画角を入れる。見る場所は、今のキーと同じ距離だけ先にする。傾きは変えない。
    private void Capture(int index, GoalLandingPoint point)
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null)
        {
            return;
        }

        Transform view = sceneView.camera.transform;
        Quaternion toLocal = Quaternion.Inverse(point.Rotation);
        Vector3 position = toLocal * (view.position - point.Position);
        GoalCameraPattern.Key key = Pattern.GetKey(index);
        float distance = Mathf.Max(0.5f, Vector3.Distance(key.Position, key.LookAt));

        SerializedProperty property = serializedObject.FindProperty("_keys").GetArrayElementAtIndex(index);
        property.FindPropertyRelative("Position").vector3Value = position;
        property.FindPropertyRelative("LookAt").vector3Value = position + toLocal * view.forward * distance;
        property.FindPropertyRelative("FieldOfView").floatValue = sceneView.cameraSettings.fieldOfView;
        serializedObject.ApplyModifiedProperties();
    }
}
