using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

namespace AT_Murayama.TestFlight.Editor
{
    // TestFlightSceneBuilder のインスペクター。3つのボタンで、テストフライトシーンの骨組みを作る。
    //  ① 本編のシーンを複製して、テストフライトシーンを作る（すでにあれば上書きしない）
    //  ② 開いているテストフライトシーンを整える（RaceManagerの設定・本編専用のものの無効化・直線コース）
    //  ③ 構成をチェックする（読むだけで、何も変えない）
    //  ④ チュートリアルの進行役（TutorialDirector）を組み込む（RaceManager の Intro 枠に入れる）
    //  ⑤ 移動区間（左右・上下）に障害物を置く（TutorialObstaclePlacer を区間ごとに作り、障害物を生成する）
    //  ⑥ NPCを置く（CPUのプレハブを1体置き、TutorialNpc を付けて RaceManager の CPU の欄と進行役に入れる）
    //  ⑦ 自動テスト（TestFlightSelfTest。シーンを変えない）
    // 他のフォルダのコンポーネントは、コードを変えずにシーン上の値（SerializedObject）だけを変える。変更はUndoで戻せる。
    [CustomEditor(typeof(TestFlightSceneBuilder))]
    public sealed class TestFlightSceneBuilderEditor : UnityEditor.Editor
    {
        private const string LogPrefix = "[TestFlightSceneBuilder] ";
        private const string TutorialObjectName = "TestFlight_Tutorial";
        private const string ObstacleRootName = "TestFlight_Obstacles";
        private const string NpcObjectName = "TestFlight_NPC";
        private const string NpcPrefabPath = "Assets/Deverop/AT_Kawamata/Prefab/CPURacer.prefab";
        private const string NpcBoostProfilePath = "Assets/Deverop/AT_Murayama/TestFlight/Data/TF_NPC_BoostProfile.asset";
        private const string DefaultJapaneseFontPath = "Assets/TeamResources/Art/Fonts/NotoSerifJP-Bold SDF.asset";
        private const string ScreenTransitionMaterialPath = "Assets/Deverop/AT_Miyata/Entry/Materials/EntryTransition.mat";
        private const string ScreenTransitionObjectName = "SceneTransition";

        // 無効にすると壊れるもの。これらを自分か子に持つGameObjectは無効にしない。
        private static readonly Type[] ProtectedTypes =
        {
            typeof(RaceManager),
            typeof(PlayerManager),
            typeof(GameLifetimeScope),
            typeof(CourseSpline),
            typeof(RaceInputProvider),
            typeof(CountdownUI),
            typeof(TutorialNpc)
        };

        private readonly List<string> _report = new List<string>();
        private MessageType _reportType = MessageType.None;
        private string _reportTitle = string.Empty;
        private Vector2 _reportScroll;

        public override void OnInspectorGUI()
        {
            TestFlightSceneBuilder builder = (TestFlightSceneBuilder)target;

            DrawHeaderBox(builder);
            EditorGUILayout.Space(6);
            DrawStepButtons(builder);
            EditorGUILayout.Space(6);
            DrawReport();
            EditorGUILayout.Space(8);

            EditorGUILayout.LabelField("設定", EditorStyles.boldLabel);
            DrawDefaultInspector();
        }

        private static void DrawHeaderBox(TestFlightSceneBuilder builder)
        {
            EditorGUILayout.BeginVertical("box");
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            EditorGUILayout.LabelField("🛫 テストフライトシーン 骨組みビルダー", titleStyle);
            EditorGUILayout.HelpBox(
                "本編のシーンを複製し、本編専用のもの（CPU・ゴール演出・スタート演出・ギミック・空の切り替えなど）を無効にして、コースを直線に作り直します。\n" +
                "HUD・カメラ・画面演出・トラッキング入力のつなぎ方は本編のまま引き継ぎます。\n" +
                "他メンバーのスクリプトは変更せず、テストフライトシーン上の値だけを変えます（Undoで戻せます）。保存は Ctrl+S で行ってください。",
                MessageType.Info);

            Scene active = SceneManager.GetActiveScene();
            bool isOutputActive = active.path == builder.OutputScenePath;
            bool outputExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(builder.OutputScenePath) != null;
            EditorGUILayout.LabelField("テストフライトシーン", outputExists ? "作成済み" : "未作成");
            EditorGUILayout.LabelField("開いているシーン", string.IsNullOrEmpty(active.path) ? "（未保存のシーン）" : active.path);
            if (outputExists && !isOutputActive)
            {
                EditorGUILayout.HelpBox("②③はテストフライトシーンを開いているときだけ使えます。", MessageType.None);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawStepButtons(TestFlightSceneBuilder builder)
        {
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField("手順", EditorStyles.boldLabel);

            bool outputExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(builder.OutputScenePath) != null;
            bool isOutputActive = SceneManager.GetActiveScene().path == builder.OutputScenePath;

            if (!outputExists)
            {
                if (GUILayout.Button("① 本編のシーンを複製して、テストフライトシーンを作る", GUILayout.Height(28)))
                {
                    CreateSceneFromSource(builder);
                }
            }
            else if (!isOutputActive)
            {
                if (GUILayout.Button("① テストフライトシーンを開く", GUILayout.Height(28)))
                {
                    OpenScene(builder.OutputScenePath);
                }
            }

            using (new EditorGUI.DisabledScope(!isOutputActive))
            {
                if (GUILayout.Button("② 開いているテストフライトシーンを整える（RaceManager・無効化・直線コース）", GUILayout.Height(28)))
                {
                    SetupActiveScene(builder);
                }

                if (GUILayout.Button("③ 構成をチェックする（何も変えない）", GUILayout.Height(24)))
                {
                    CheckActiveScene(builder);
                }

                if (GUILayout.Button("④ チュートリアルの進行役を組み込む（TutorialDirector・説明UI・暗転）", GUILayout.Height(28)))
                {
                    InstallTutorialDirector(builder);
                }

                if (GUILayout.Button("⑤ 移動区間（左右・上下）に障害物を置く", GUILayout.Height(28)))
                {
                    InstallObstacles(builder);
                }

                if (GUILayout.Button("⑥ NPCを置く（ブースト・妨害弾・シールドの区間用）", GUILayout.Height(28)))
                {
                    InstallNpc(builder);
                }
            }

            // 自動テストはシーンに頼らないので、どのシーンを開いていても動かせる（再生中は動かさない）。
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (GUILayout.Button($"⑦ 自動テスト（全 {TestFlightSelfTest.TestCount} 項目。何も変えない）", GUILayout.Height(24)))
                {
                    RunSelfTests();
                }
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawReport()
        {
            if (_report.Count == 0)
            {
                return;
            }

            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField(_reportTitle, EditorStyles.boldLabel);
            _reportScroll = EditorGUILayout.BeginScrollView(_reportScroll, GUILayout.MaxHeight(260));
            EditorGUILayout.HelpBox(string.Join("\n", _report), _reportType);
            EditorGUILayout.EndScrollView();
            if (GUILayout.Button("結果を消す"))
            {
                _report.Clear();
            }

            EditorGUILayout.EndVertical();
        }

        // ---------------------------------------------------------------
        // ① 複製
        // ---------------------------------------------------------------

        private void CreateSceneFromSource(TestFlightSceneBuilder builder)
        {
            BeginReport("① シーンの作成");

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(builder.SourceScenePath) == null)
            {
                AddError($"複製元のシーンが見つかりません：{builder.SourceScenePath}");
                EndReport();
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(builder.OutputScenePath) != null)
            {
                AddWarning($"すでにあるため上書きしません：{builder.OutputScenePath}");
                EndReport();
                return;
            }

            if (!EnsureFolder(GetDirectory(builder.OutputScenePath)))
            {
                AddError($"フォルダを作れませんでした：{GetDirectory(builder.OutputScenePath)}");
                EndReport();
                return;
            }

            if (!AssetDatabase.CopyAsset(builder.SourceScenePath, builder.OutputScenePath))
            {
                AddError($"複製に失敗しました：{builder.SourceScenePath} → {builder.OutputScenePath}");
                EndReport();
                return;
            }

            AddOk($"複製しました：{builder.SourceScenePath} → {builder.OutputScenePath}");
            AddInfo("保存済みの本編シーンを複製しています（本編を開いて未保存の変更がある場合、その変更は入りません）。");
            EndReport();

            if (EditorUtility.DisplayDialog("テストフライトシーン", "作成したテストフライトシーンを開きますか？\n開いたら ② で整えてください。", "開く", "あとで"))
            {
                OpenScene(builder.OutputScenePath);
            }
        }

        private static void OpenScene(string path)
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }
        }

        // ---------------------------------------------------------------
        // ② 整える
        // ---------------------------------------------------------------

        private void SetupActiveScene(TestFlightSceneBuilder builder)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != builder.OutputScenePath)
            {
                return;
            }

            if (!EditorUtility.DisplayDialog("テストフライトシーンを整える",
                    "開いているテストフライトシーンに、次の変更を加えます（Undoで戻せます）。\n\n" +
                    "・RaceManager：CPUの欄・Introを外し、RaceSettingsを専用のコピーに差し替える\n" +
                    "・本編専用のもの（設定の型の一覧）を無効にする\n" +
                    "・コースを直線に作り直す（制御点を並べ直す・足りなければ足す・余れば消す）\n" +
                    "・トンネルの区画を空にする",
                    "実行", "やめる"))
            {
                return;
            }

            BeginReport("② シーンを整えた結果");

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("テストフライトシーンを整える");

            RaceManager raceManager = FindFirstInScene<RaceManager>(scene);
            if (raceManager == null)
            {
                AddError("RaceManager がシーンにありません。複製元のシーンを確認してください。");
                EndReport();
                return;
            }

            SetupRaceManager(builder, raceManager);
            DisableGameOnlyObjects(builder, scene);

            CourseSpline course = GetObjectField<CourseSpline>(raceManager, "_courseSpline");
            if (course != null)
            {
                BuildStraightCourse(builder, course);
            }
            else
            {
                AddError("RaceManager の Course Spline が未設定のため、直線コースを作れませんでした。");
            }

            if (builder.ClearTunnelSections)
            {
                ClearTunnelSections(scene);
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();

            AddInfo("シーンは保存していません。確認してから Ctrl+S で保存してください。");
            EndReport();
        }

        private void SetupRaceManager(TestFlightSceneBuilder builder, RaceManager raceManager)
        {
            SerializedObject serialized = new SerializedObject(raceManager);

            if (builder.ClearCpuRacers)
            {
                SerializedProperty cpuRacers = serialized.FindProperty("_cpuRacers");
                if (cpuRacers != null && cpuRacers.isArray)
                {
                    int before = cpuRacers.arraySize;
                    int kept = 0;
                    for (int i = cpuRacers.arraySize - 1; i >= 0; i--)
                    {
                        GameObject cpuObject = cpuRacers.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                        if (cpuObject != null && cpuObject.GetComponent<TutorialNpc>() != null)
                        {
                            kept++;
                            continue;
                        }

                        // 参照が入っている要素は、1回目のDeleteで空になるだけなので、空にしてから消す。
                        cpuRacers.GetArrayElementAtIndex(i).objectReferenceValue = null;
                        cpuRacers.DeleteArrayElementAtIndex(i);
                    }

                    AddOk($"RaceManager の CPU の欄から本編のCPUを外しました（{before} → {cpuRacers.arraySize}。チュートリアルのNPC {kept} 体は残す）");
                }
                else
                {
                    AddWarning("RaceManager に _cpuRacers が見つかりません（RaceManager側の変更の可能性）");
                }
            }

            if (builder.ClearIntro)
            {
                SerializedProperty intro = serialized.FindProperty("_intro");
                if (intro != null && intro.objectReferenceValue is TutorialDirector)
                {
                    AddInfo("RaceManager の Intro はチュートリアルの進行役なので、そのままにしました");
                }
                else if (intro != null)
                {
                    bool hadIntro = intro.objectReferenceValue != null;
                    intro.objectReferenceValue = null;
                    AddOk(hadIntro ? "RaceManager の Intro を外しました" : "RaceManager の Intro は元から空です");
                }
                else
                {
                    AddWarning("RaceManager に _intro が見つかりません（RaceManager側の変更の可能性）");
                }
            }

            if (builder.UseOwnRaceSettings)
            {
                SerializedProperty settings = serialized.FindProperty("_settings");
                if (settings == null)
                {
                    AddWarning("RaceManager に _settings が見つかりません（RaceManager側の変更の可能性）");
                }
                else
                {
                    UnityEngine.Object own = GetOrCreateOwnRaceSettings(builder, settings.objectReferenceValue);
                    if (own != null)
                    {
                        settings.objectReferenceValue = own;
                        AddOk($"RaceSettings を専用のコピーに差し替えました：{builder.RaceSettingsOutputPath}");
                    }
                }
            }

            serialized.ApplyModifiedProperties();
        }

        // 専用のRaceSettingsのコピーを返す。無ければ、今の設定をコピーして作る（本編のアセットは変えない）。
        private UnityEngine.Object GetOrCreateOwnRaceSettings(TestFlightSceneBuilder builder, UnityEngine.Object current)
        {
            string outputPath = builder.RaceSettingsOutputPath;
            RaceSettings existing = AssetDatabase.LoadAssetAtPath<RaceSettings>(outputPath);
            if (existing != null)
            {
                return existing;
            }

            if (current == null)
            {
                AddError("RaceManager の RaceSettings が未設定のため、コピー元がありません。");
                return null;
            }

            string sourcePath = AssetDatabase.GetAssetPath(current);
            if (string.IsNullOrEmpty(sourcePath) || !EnsureFolder(GetDirectory(outputPath)) || !AssetDatabase.CopyAsset(sourcePath, outputPath))
            {
                AddError($"RaceSettings のコピーに失敗しました：{sourcePath} → {outputPath}");
                return null;
            }

            AddOk($"RaceSettings をコピーしました：{sourcePath} → {outputPath}");
            return AssetDatabase.LoadAssetAtPath<RaceSettings>(outputPath);
        }

        private void DisableGameOnlyObjects(TestFlightSceneBuilder builder, Scene scene)
        {
            HashSet<string> typeNames = new HashSet<string>(builder.DisableComponentTypeNames ?? Array.Empty<string>());
            HashSet<GameObject> targets = new HashSet<GameObject>();
            foreach (MonoBehaviour behaviour in FindAllInScene<MonoBehaviour>(scene))
            {
                // スクリプトが見つからない（Missing）コンポーネントはnullになる。
                if (behaviour != null && typeNames.Contains(behaviour.GetType().Name))
                {
                    targets.Add(behaviour.gameObject);
                }
            }

            int disabledCount = 0;
            foreach (GameObject target in targets)
            {
                string path = GetHierarchyPath(target.transform);
                if (ContainsProtectedComponent(target, out string protectedName))
                {
                    AddWarning($"無効にしませんでした（{protectedName} を含むため）：{path}");
                    continue;
                }

                if (!target.activeSelf)
                {
                    AddInfo($"元から無効：{path}");
                    continue;
                }

                Undo.RecordObject(target, "本編専用のものを無効にする");
                target.SetActive(false);
                disabledCount++;
                AddOk($"無効にしました：{path}");
            }

            if (targets.Count == 0)
            {
                AddInfo("無効にする対象は見つかりませんでした。");
            }
            else
            {
                AddInfo($"無効にした数：{disabledCount}（対象 {targets.Count}）");
            }
        }

        private void BuildStraightCourse(TestFlightSceneBuilder builder, CourseSpline course)
        {
            SerializedObject courseSerialized = new SerializedObject(course);
            SerializedProperty containerProperty = courseSerialized.FindProperty("pointsContainer");
            Transform root = containerProperty != null && containerProperty.objectReferenceValue is Transform container ? container : course.transform;

            List<CourseSplinePoint> points = new List<CourseSplinePoint>();
            for (int i = 0; i < root.childCount; i++)
            {
                if (root.GetChild(i).TryGetComponent(out CourseSplinePoint point))
                {
                    points.Add(point);
                }
            }

            Vector3 start;
            Vector3 forward;
            if (builder.UseExistingStart && points.Count >= 2)
            {
                start = points[0].transform.position;
                Vector3 direction = points[1].transform.position - points[0].transform.position;
                direction.y = 0f;
                forward = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
            }
            else
            {
                if (builder.UseExistingStart)
                {
                    AddWarning("今のコースの制御点が2つ未満のため、設定の始点と向きを使います。");
                }

                start = builder.StartPosition;
                forward = Quaternion.Euler(0f, builder.StartYaw, 0f) * Vector3.forward;
            }

            start += Vector3.up * builder.HeightOffset;

            int count = Mathf.Max(2, Mathf.CeilToInt(builder.CourseLength / builder.PointSpacing) + 1);
            float spacing = builder.CourseLength / (count - 1);
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            int reused = 0;
            int created = 0;

            for (int i = 0; i < count; i++)
            {
                CourseSplinePoint point;
                if (i < points.Count)
                {
                    point = points[i];
                    Undo.RecordObject(point.gameObject, "直線コース");
                    Undo.RecordObject(point.transform, "直線コース");
                    reused++;
                }
                else
                {
                    GameObject pointObject = new GameObject();
                    Undo.RegisterCreatedObjectUndo(pointObject, "直線コース");
                    Undo.SetTransformParent(pointObject.transform, root, "直線コース");
                    point = Undo.AddComponent<CourseSplinePoint>(pointObject);
                    created++;
                }

                point.gameObject.name = $"Point_{i:000}";
                point.transform.SetPositionAndRotation(start + forward * (spacing * i), rotation);

                SerializedObject pointSerialized = new SerializedObject(point);
                SetFloat(pointSerialized, "bankAngle", 0f);
                SetFloat(pointSerialized, "radiusScale", 1f);
                pointSerialized.ApplyModifiedProperties();
            }

            int removed = 0;
            for (int i = points.Count - 1; i >= count; i--)
            {
                Undo.DestroyObjectImmediate(points[i].gameObject);
                removed++;
            }

            EditorUtility.SetDirty(course);
            AddOk($"直線コースを作りました：長さ {builder.CourseLength:F0}m、制御点 {count} 個（間隔 {spacing:F1}m。並べ直し {reused}・追加 {created}・削除 {removed}）");
            AddInfo($"始点 {start}、向き {forward}（建物などと重なる場合は、Height Offset か始点・向きを変えて ② をやり直してください）");
        }

        private void ClearTunnelSections(Scene scene)
        {
            List<CourseTunnelMesh> tunnels = FindAllInScene<CourseTunnelMesh>(scene);
            if (tunnels.Count == 0)
            {
                AddInfo("CourseTunnelMesh はシーンにありません。");
                return;
            }

            foreach (CourseTunnelMesh tunnel in tunnels)
            {
                SerializedObject serialized = new SerializedObject(tunnel);
                SerializedProperty sections = serialized.FindProperty("_sections");
                if (sections == null || !sections.isArray)
                {
                    AddWarning($"CourseTunnelMesh に _sections が見つかりません：{GetHierarchyPath(tunnel.transform)}");
                    continue;
                }

                int before = sections.arraySize;
                sections.arraySize = 0;
                serialized.ApplyModifiedProperties();
                AddOk($"トンネルの区画を空にしました（{before} → 0）：{GetHierarchyPath(tunnel.transform)}");
            }
        }

        // ---------------------------------------------------------------
        // ④ 進行役の組み込み
        // ---------------------------------------------------------------

        private void InstallTutorialDirector(TestFlightSceneBuilder builder)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != builder.OutputScenePath)
            {
                return;
            }

            BeginReport("④ 進行役の組み込み");

            RaceManager raceManager = FindFirstInScene<RaceManager>(scene);
            if (raceManager == null)
            {
                AddError("RaceManager がシーンにありません。");
                EndReport();
                return;
            }

            PlayerManager player = GetObjectField<PlayerManager>(raceManager, "_playerManager");
            CourseSpline course = GetObjectField<CourseSpline>(raceManager, "_courseSpline");
            if (player == null || course == null)
            {
                AddError("RaceManager の Player Manager / Course Spline が未設定です。先に ② を実行してください。");
                EndReport();
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("チュートリアルの進行役を組み込む");

            TutorialDirector director = FindFirstInScene<TutorialDirector>(scene);
            GameObject tutorialObject;
            if (director != null)
            {
                tutorialObject = director.gameObject;
                AddInfo($"既存の進行役をつなぎ直します：{GetHierarchyPath(tutorialObject.transform)}");
            }
            else
            {
                tutorialObject = new GameObject(TutorialObjectName);
                Undo.RegisterCreatedObjectUndo(tutorialObject, "チュートリアルの進行役を組み込む");
                SceneManager.MoveGameObjectToScene(tutorialObject, scene);
                director = Undo.AddComponent<TutorialDirector>(tutorialObject);
                AddOk($"進行役を作りました：{TutorialObjectName}（区間は仮の距離・文言。インスペクターで調整）");
            }

            TutorialInstructionUI instructionUI = GetOrAddComponent<TutorialInstructionUI>(tutorialObject);
            TutorialScreenFader fader = GetOrAddComponent<TutorialScreenFader>(tutorialObject);
            AudioSource voiceSource = GetOrAddComponent<AudioSource>(tutorialObject);
            if (voiceSource.playOnAwake)
            {
                Undo.RecordObject(voiceSource, "チュートリアルの進行役を組み込む");
                voiceSource.playOnAwake = false;
            }

            TMP_FontAsset tutorialFont = GetTutorialFont();
            AssignTutorialFont(instructionUI, "説明UI", tutorialFont);

            SerializedObject directorSerialized = new SerializedObject(director);
            SetObject(directorSerialized, "_raceManager", raceManager);
            SetObject(directorSerialized, "_player", player);
            SetObject(directorSerialized, "_courseSpline", course);
            SetObject(directorSerialized, "_instructionUI", instructionUI);
            SetObject(directorSerialized, "_fader", fader);
            SetObject(directorSerialized, "_voiceSource", voiceSource);
            directorSerialized.ApplyModifiedProperties();
            AddOk("進行役に RaceManager・Player・Course・説明UI・暗転・AudioSource をつなぎました");

            // 妨害弾の警告：すでに入っているもの（正式な警告UIのつなぎ役など）は変えない。空のときだけ仮の警告を付ける。
            SerializedProperty warningProperty = directorSerialized.FindProperty("_jammerWarning");
            if (warningProperty == null)
            {
                AddError("TutorialDirector に _jammerWarning が見つかりません。");
            }
            else if (warningProperty.objectReferenceValue != null)
            {
                AddInfo($"妨害弾の警告はそのままにします：{warningProperty.objectReferenceValue.GetType().Name}");
            }
            else
            {
                TutorialJammerWarningTemporary warning = GetOrAddComponent<TutorialJammerWarningTemporary>(tutorialObject);
                warningProperty.objectReferenceValue = warning;
                directorSerialized.ApplyModifiedProperties();
                AddOk("妨害弾の警告に、仮の警告（TutorialJammerWarningTemporary）を付けました（正式な警告UIができたら、つなぎ役に差し替える：チーム確認 T5）");
            }

            if (warningProperty != null && warningProperty.objectReferenceValue is TutorialJammerWarningTemporary temporaryWarning)
            {
                AssignTutorialFont(temporaryWarning, "仮の妨害弾の警告", tutorialFont);
            }

            InstallScreenTransition(tutorialObject, directorSerialized);

            SerializedObject raceSerialized = new SerializedObject(raceManager);
            SerializedProperty intro = raceSerialized.FindProperty("_intro");
            if (intro == null)
            {
                AddError("RaceManager に _intro が見つかりません（RaceManager側の変更の可能性）。進行役が呼ばれません。");
            }
            else
            {
                intro.objectReferenceValue = director;
                raceSerialized.ApplyModifiedProperties();
                AddOk("RaceManager の Intro に進行役を入れました（最初の区間の説明の後に3カウント）");
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AddInfo("シーンは保存していません。確認してから Ctrl+S で保存してください。");
            EndReport();
        }

        // チュートリアルのUI専用の日本語フォント（無ければ作る）。作れなければ共有のフォントを返す。
        private TMP_FontAsset GetTutorialFont()
        {
            TMP_FontAsset tutorialFont = TutorialFontAssetUtility.GetOrCreate(out bool created, out string error);
            if (tutorialFont != null)
            {
                if (created)
                {
                    AddOk($"チュートリアルのUI専用の日本語フォントを作りました（Multi Atlas ON。共有のフォントの文字の枠を使わない）：{TutorialFontAssetUtility.TutorialFontPath}");
                }

                return tutorialFont;
            }

            AddWarning($"チュートリアルのUI専用の日本語フォントを作れませんでした（{error}）。共有のフォントを使います（文字が多いと □ になることがあります）");
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DefaultJapaneseFontPath);
        }

        // チュートリアルのUIのフォントを、専用のフォントにする。空か共有のフォントのときだけ変える（自分で別のフォントを入れていたら、そのまま）。
        private void AssignTutorialFont(Component target, string label, TMP_FontAsset tutorialFont)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty fontProperty = serialized.FindProperty("_font");
            if (fontProperty == null || tutorialFont == null)
            {
                return;
            }

            UnityEngine.Object current = fontProperty.objectReferenceValue;
            if (current == tutorialFont)
            {
                return;
            }

            if (current != null && AssetDatabase.GetAssetPath(current) != DefaultJapaneseFontPath)
            {
                AddInfo($"{label}のフォントは、入っているものをそのまま使います：{current.name}");
                return;
            }

            fontProperty.objectReferenceValue = tutorialFont;
            serialized.ApplyModifiedProperties();
            AddOk($"{label}のフォントを、チュートリアル専用のフォントにしました：{tutorialFont.name}");
        }

        // 完了の後に GameScene へ移るときの画面トランジション（Entry と同じ ScreenTransition）。
        // ScreenTransition はシーンを移るときに自分を親から外して DontDestroyOnLoad にするので、進行役とは別の子オブジェクトに付ける。
        private void InstallScreenTransition(GameObject tutorialObject, SerializedObject directorSerialized)
        {
            SerializedProperty transitionProperty = directorSerialized.FindProperty("_screenTransition");
            if (transitionProperty == null)
            {
                AddError("TutorialDirector に _screenTransition が見つかりません。");
                return;
            }

            if (transitionProperty.objectReferenceValue != null)
            {
                AddInfo("完了の後の画面トランジションはそのままにします");
                return;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(ScreenTransitionMaterialPath);
            if (material == null)
            {
                AddWarning($"画面トランジションのマテリアルが見つからないため、付けません（完了の後は自前の暗転で移ります）：{ScreenTransitionMaterialPath}");
                return;
            }

            Transform existing = tutorialObject.transform.Find(ScreenTransitionObjectName);
            GameObject transitionObject;
            if (existing != null)
            {
                transitionObject = existing.gameObject;
            }
            else
            {
                transitionObject = new GameObject(ScreenTransitionObjectName);
                Undo.RegisterCreatedObjectUndo(transitionObject, "チュートリアルの進行役を組み込む");
                Undo.SetTransformParent(transitionObject.transform, tutorialObject.transform, "チュートリアルの進行役を組み込む");
            }

            ScreenTransition transition = GetOrAddComponent<ScreenTransition>(transitionObject);
            SerializedObject transitionSerialized = new SerializedObject(transition);
            SetObject(transitionSerialized, "_material", material);
            transitionSerialized.ApplyModifiedProperties();

            transitionProperty.objectReferenceValue = transition;
            directorSerialized.ApplyModifiedProperties();
            AddOk($"完了の後の画面トランジション（ScreenTransition。Entry と同じ見た目）を付けました：{ScreenTransitionObjectName}");
        }

        // ---------------------------------------------------------------
        // ⑤ 障害物
        // ---------------------------------------------------------------

        private void InstallObstacles(TestFlightSceneBuilder builder)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != builder.OutputScenePath)
            {
                return;
            }

            BeginReport("⑤ 障害物の配置");

            TutorialDirector director = FindFirstInScene<TutorialDirector>(scene);
            if (director == null)
            {
                AddError("チュートリアルの進行役がありません。先に ④ を実行してください。");
                EndReport();
                return;
            }

            CourseSpline course = GetObjectField<CourseSpline>(director, "_courseSpline");
            if (course == null)
            {
                AddError("進行役の Course Spline が未設定です。④ をやり直してください。");
                EndReport();
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("移動区間に障害物を置く");

            List<TutorialObstaclePlacer> placers = FindAllInScene<TutorialObstaclePlacer>(scene);
            List<string> log = new List<string>();
            int movementSections = 0;

            // すでに配置があるときは、区間を等分した既定の配置に戻すかを聞く（区間の長さを変えたあとは、戻さないと間隔が変わらない）。
            bool resetEntries = placers.Count > 0 && EditorUtility.DisplayDialog("障害物の配置",
                "すでにある障害物の配置を、区間を等分した既定の配置（4枚）に戻しますか？\n\n" +
                "区間の長さを変えたあと（推奨の並びにしたあとなど）は、戻さないと障害物の間隔が変わりません。\n" +
                "「今のまま」を選ぶと、配置の一覧はそのままで作り直します。",
                "既定に戻す", "今のまま");

            for (int i = 0; i < director.Sections.Count; i++)
            {
                TutorialSection section = director.Sections[i];
                if (!section.IsMovementSection)
                {
                    continue;
                }

                movementSections++;
                TutorialObstaclePlacer placer = placers.Find(p => p.SectionIndex == i);
                if (placer == null)
                {
                    placer = CreatePlacer(scene, director, course, i, section);
                    AddOk($"区間 {i + 1}（{section.Name}）の配置を作りました：{GetHierarchyPath(placer.transform)}");
                    TutorialObstacleGenerator.SetDefaultEntries(placer, log);
                }
                else
                {
                    if (resetEntries || placer.Entries.Count == 0)
                    {
                        AddInfo($"区間 {i + 1}（{section.Name}）の配置を、既定の配置に戻して作り直します：{GetHierarchyPath(placer.transform)}");
                        TutorialObstacleGenerator.SetDefaultEntries(placer, log);
                    }
                    else
                    {
                        AddInfo($"区間 {i + 1}（{section.Name}）の配置は既にあるので、一覧はそのままで作り直します：{GetHierarchyPath(placer.transform)}");
                    }
                }

                TutorialObstacleGenerator.AssignMissingMaterials(placer, log);
                TutorialObstacleGenerator.Regenerate(placer, log);
            }

            foreach (string line in log)
            {
                _report.Add(line);
                if (line.StartsWith("❌"))
                {
                    _reportType = MessageType.Error;
                }
                else if (line.StartsWith("⚠️") && _reportType != MessageType.Error)
                {
                    _reportType = MessageType.Warning;
                }
            }

            if (movementSections == 0)
            {
                AddWarning("進行役の区間に、移動の区間（MoveLateral / MoveVertical）がありません。");
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AddInfo("上下の障害物の色は仮です（ユーザー確認事項 U2）。シーンは保存していません。Ctrl+S で保存してください。");
            EndReport();
        }

        // ---------------------------------------------------------------
        // ⑥ NPC
        // ---------------------------------------------------------------

        private void InstallNpc(TestFlightSceneBuilder builder)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != builder.OutputScenePath)
            {
                return;
            }

            BeginReport("⑥ NPCの配置");

            RaceManager raceManager = FindFirstInScene<RaceManager>(scene);
            TutorialDirector director = FindFirstInScene<TutorialDirector>(scene);
            if (raceManager == null || director == null)
            {
                AddError("RaceManager かチュートリアルの進行役がありません。先に ②④ を実行してください。");
                EndReport();
                return;
            }

            CourseSpline course = GetObjectField<CourseSpline>(raceManager, "_courseSpline");
            PlayerManager player = GetObjectField<PlayerManager>(raceManager, "_playerManager");
            if (course == null || player == null)
            {
                AddError("RaceManager の Course Spline / Player Manager が未設定です。");
                EndReport();
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("NPCを置く");

            TutorialNpc npc = FindFirstInScene<TutorialNpc>(scene);
            if (npc == null)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NpcPrefabPath);
                if (prefab == null || prefab.GetComponent<CPUManager>() == null)
                {
                    AddError($"CPUのプレハブが見つからないか、CPUManager がありません：{NpcPrefabPath}");
                    EndReport();
                    return;
                }

                GameObject npcObject = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(npcObject, "NPCを置く");
                npcObject.name = NpcObjectName;
                npc = Undo.AddComponent<TutorialNpc>(npcObject);
                AddOk($"CPUのプレハブを置き、TutorialNpc を付けました：{NpcObjectName}（元のプレハブは変更していません）");
            }
            else
            {
                AddInfo($"既存のNPCをつなぎ直します：{GetHierarchyPath(npc.transform)}");
            }

            SerializedObject npcSerialized = new SerializedObject(npc);
            SetObject(npcSerialized, "_cpu", npc.GetComponent<CPUManager>());
            npcSerialized.ApplyModifiedProperties();

            PlayerFlightController flight = npc.GetComponent<PlayerFlightController>();
            if (flight != null)
            {
                SerializedObject flightSerialized = new SerializedObject(flight);
                SetObject(flightSerialized, "_courseSpline", course);
                flightSerialized.ApplyModifiedProperties();
                AddOk("NPCのコースを、テストフライトのコースにしました");
            }
            else
            {
                AddError("NPCに PlayerFlightController がありません。");
            }

            AssignNpcBoostProfile(npc, player);

            SerializedObject raceSerialized = new SerializedObject(raceManager);
            SerializedProperty cpuRacers = raceSerialized.FindProperty("_cpuRacers");
            if (cpuRacers != null && cpuRacers.isArray)
            {
                bool contains = false;
                for (int i = 0; i < cpuRacers.arraySize; i++)
                {
                    if (cpuRacers.GetArrayElementAtIndex(i).objectReferenceValue == npc.gameObject)
                    {
                        contains = true;
                        break;
                    }
                }

                if (!contains)
                {
                    cpuRacers.arraySize++;
                    cpuRacers.GetArrayElementAtIndex(cpuRacers.arraySize - 1).objectReferenceValue = npc.gameObject;
                    raceSerialized.ApplyModifiedProperties();
                }

                AddOk("RaceManager の CPU の欄にNPCを入れました");
            }
            else
            {
                AddError("RaceManager に _cpuRacers が見つかりません（RaceManager側の変更の可能性）。");
            }

            SerializedObject directorSerialized = new SerializedObject(director);
            SetObject(directorSerialized, "_npc", npc);
            ApplyDefaultNpcSettings(directorSerialized);
            directorSerialized.ApplyModifiedProperties();
            AddOk("進行役にNPCをつなぎました");

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(scene);
            AddInfo("NPCの位置・速度・妨害弾の数は、進行役の各区間の「NPC」の項目で調整できます。シーンは保存していません。Ctrl+S で保存してください。");
            EndReport();
        }

        // NPCの速度の設定を、プレイヤーの設定のテストフライト用コピーにする（CPUの設定はプレイヤーより遅く、ブーストなしでも追いつけてしまうため）。
        private void AssignNpcBoostProfile(TutorialNpc npc, PlayerManager player)
        {
            BoostController npcBoost = npc.GetComponent<BoostController>();
            BoostController playerBoost = player.GetComponent<BoostController>();
            UnityEngine.Object playerProfile = playerBoost != null ? GetObjectField<UnityEngine.Object>(playerBoost, "_profile") : null;
            if (npcBoost == null || playerProfile == null)
            {
                AddWarning("NPCかプレイヤーの BoostController／Boost Profile が見つからないため、NPCの速度の設定は変えていません。");
                return;
            }

            UnityEngine.Object copy = AssetDatabase.LoadMainAssetAtPath(NpcBoostProfilePath);
            if (copy == null)
            {
                string sourcePath = AssetDatabase.GetAssetPath(playerProfile);
                if (!EnsureFolder(GetDirectory(NpcBoostProfilePath)) || !AssetDatabase.CopyAsset(sourcePath, NpcBoostProfilePath))
                {
                    AddError($"Boost Profile のコピーに失敗しました：{sourcePath} → {NpcBoostProfilePath}");
                    return;
                }

                copy = AssetDatabase.LoadMainAssetAtPath(NpcBoostProfilePath);
                AddOk($"プレイヤーの Boost Profile をNPC用にコピーしました：{sourcePath} → {NpcBoostProfilePath}");
            }

            SerializedObject boostSerialized = new SerializedObject(npcBoost);
            SetObject(boostSerialized, "_profile", copy);
            boostSerialized.ApplyModifiedProperties();
            AddOk("NPCの速度の設定を、プレイヤーと同じ値のコピーにしました（コピーを変えればNPCだけ調整できます）");
        }

        // NPCの設定が手つかず（位置0・弾0）の区間に、既定値を入れる（ブースト＋40m、妨害弾＋30m、シールド－30m・3発）。
        private void ApplyDefaultNpcSettings(SerializedObject directorSerialized)
        {
            SerializedProperty sections = directorSerialized.FindProperty("_sections");
            if (sections == null || !sections.isArray)
            {
                return;
            }

            for (int i = 0; i < sections.arraySize; i++)
            {
                SerializedProperty section = sections.GetArrayElementAtIndex(i);
                SerializedProperty kind = section.FindPropertyRelative("_kind");
                SerializedProperty offset = section.FindPropertyRelative("_npcOffset");
                SerializedProperty shots = section.FindPropertyRelative("_npcShotCount");
                if (kind == null || offset == null || shots == null || !Mathf.Approximately(offset.floatValue, 0f) || shots.intValue != 0)
                {
                    continue;
                }

                string sectionName = section.FindPropertyRelative("_name")?.stringValue;
                switch ((ETutorialSectionKind)kind.enumValueIndex)
                {
                    case ETutorialSectionKind.Boost:
                        offset.floatValue = 40f;
                        AddOk($"区間「{sectionName}」：NPCを 40m 前に置く既定値を入れました");
                        break;
                    case ETutorialSectionKind.Jammer:
                        offset.floatValue = 30f;
                        AddOk($"区間「{sectionName}」：NPCを 30m 前に置く既定値を入れました");
                        break;
                    case ETutorialSectionKind.Shield:
                        offset.floatValue = -30f;
                        shots.intValue = 3;
                        AddOk($"区間「{sectionName}」：NPCを 30m 後ろに置き、妨害弾を3発撃たせる既定値を入れました");
                        break;
                }
            }
        }

        private static TutorialObstaclePlacer CreatePlacer(Scene scene, TutorialDirector director, CourseSpline course, int sectionIndex, TutorialSection section)
        {
            GameObject root = null;
            foreach (GameObject candidate in scene.GetRootGameObjects())
            {
                if (candidate.name == ObstacleRootName)
                {
                    root = candidate;
                    break;
                }
            }

            if (root == null)
            {
                root = new GameObject(ObstacleRootName);
                Undo.RegisterCreatedObjectUndo(root, "移動区間に障害物を置く");
                SceneManager.MoveGameObjectToScene(root, scene);
            }

            GameObject placerObject = new GameObject($"Section{sectionIndex + 1:00}_{section.Name}");
            Undo.RegisterCreatedObjectUndo(placerObject, "移動区間に障害物を置く");
            Undo.SetTransformParent(placerObject.transform, root.transform, "移動区間に障害物を置く");

            TutorialObstaclePlacer placer = Undo.AddComponent<TutorialObstaclePlacer>(placerObject);
            SerializedObject serialized = new SerializedObject(placer);
            serialized.FindProperty("_courseSpline").objectReferenceValue = course;
            serialized.FindProperty("_director").objectReferenceValue = director;
            serialized.FindProperty("_sectionIndex").intValue = sectionIndex;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return placer;
        }

        private static T GetOrAddComponent<T>(GameObject target) where T : Component
        {
            T component = target.GetComponent<T>();
            return component != null ? component : Undo.AddComponent<T>(target);
        }

        private void SetObject(SerializedObject serialized, string fieldName, UnityEngine.Object value)
        {
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
            {
                AddWarning($"{serialized.targetObject.GetType().Name} に {fieldName} が見つかりません");
                return;
            }

            property.objectReferenceValue = value;
        }

        // ---------------------------------------------------------------
        // ③ チェック
        // ---------------------------------------------------------------

        private void CheckActiveScene(TestFlightSceneBuilder builder)
        {
            Scene scene = SceneManager.GetActiveScene();
            BeginReport("③ 構成のチェック結果");

            RaceManager raceManager = FindFirstInScene<RaceManager>(scene);
            if (raceManager == null)
            {
                AddError("RaceManager がありません。");
                EndReport();
                return;
            }

            if (!raceManager.gameObject.activeInHierarchy)
            {
                AddError("RaceManager が無効になっています。");
            }

            PlayerManager player = GetObjectField<PlayerManager>(raceManager, "_playerManager");
            CourseSpline course = GetObjectField<CourseSpline>(raceManager, "_courseSpline");
            UnityEngine.Object settings = GetObjectField<UnityEngine.Object>(raceManager, "_settings");
            CheckNotNull(player, "RaceManager の Player Manager");
            CheckNotNull(course, "RaceManager の Course Spline");
            CheckNotNull(settings, "RaceManager の Settings");

            if (settings != null)
            {
                string settingsPath = AssetDatabase.GetAssetPath(settings);
                if (builder.UseOwnRaceSettings && settingsPath != builder.RaceSettingsOutputPath)
                {
                    AddWarning($"RaceSettings が専用のコピーではありません（本編の設定を共有中）：{settingsPath}");
                }
                else
                {
                    AddOk($"RaceSettings：{settingsPath}");
                }
            }

            SerializedObject raceSerialized = new SerializedObject(raceManager);
            SerializedProperty cpuRacers = raceSerialized.FindProperty("_cpuRacers");
            if (cpuRacers != null && cpuRacers.isArray)
            {
                int npcCount = 0;
                int otherCount = 0;
                for (int i = 0; i < cpuRacers.arraySize; i++)
                {
                    GameObject cpuObject = cpuRacers.GetArrayElementAtIndex(i).objectReferenceValue as GameObject;
                    if (cpuObject != null && cpuObject.GetComponent<TutorialNpc>() != null)
                    {
                        npcCount++;
                    }
                    else
                    {
                        otherCount++;
                    }
                }

                if (otherCount > 0)
                {
                    AddWarning($"RaceManager の CPU の欄に、チュートリアルのNPC以外が {otherCount} 件入っています");
                }

                if (npcCount == 1)
                {
                    AddOk("RaceManager の CPU の欄 = チュートリアルのNPC 1体");
                }
                else if (npcCount == 0)
                {
                    AddInfo("チュートリアルのNPCはまだありません（⑥ で置きます）");
                }
                else
                {
                    AddWarning($"チュートリアルのNPCが {npcCount} 体入っています（1体で使い回す前提）");
                }
            }

            SerializedProperty intro = raceSerialized.FindProperty("_intro");
            TutorialDirector director = FindFirstInScene<TutorialDirector>(scene);
            if (intro != null && intro.objectReferenceValue is TutorialDirector introDirector)
            {
                AddOk($"RaceManager の Intro = チュートリアルの進行役（{introDirector.name}）");
            }
            else if (intro != null && intro.objectReferenceValue != null)
            {
                AddWarning($"RaceManager の Intro が、チュートリアルの進行役ではありません：{intro.objectReferenceValue.name}");
            }
            else
            {
                AddInfo(director != null
                    ? "RaceManager の Intro が空です（④ を押すと進行役が入ります）"
                    : "チュートリアルの進行役はまだありません（④ で組み込みます）");
            }

            if (director != null)
            {
                CheckNotNull(GetObjectField<RaceManager>(director, "_raceManager"), "TutorialDirector の Race Manager");
                CheckNotNull(GetObjectField<PlayerManager>(director, "_player"), "TutorialDirector の Player");
                CheckNotNull(GetObjectField<CourseSpline>(director, "_courseSpline"), "TutorialDirector の Course Spline");
                CheckNotNull(GetObjectField<TutorialInstructionUI>(director, "_instructionUI"), "TutorialDirector の Instruction UI");
                CheckNotNull(GetObjectField<TutorialScreenFader>(director, "_fader"), "TutorialDirector の Fader");
                TutorialJammerWarningBase warning = GetObjectField<TutorialJammerWarningBase>(director, "_jammerWarning");
                if (warning == null)
                {
                    AddInfo("TutorialDirector の Jammer Warning が空です（再生すると仮の警告を付けます。④ を押すと付けておけます）");
                }
                else
                {
                    AddOk($"TutorialDirector の Jammer Warning：{warning.GetType().Name}{(warning is TutorialJammerWarningTemporary ? "（仮の警告）" : "")}");
                }

                AddInfo(GetObjectField<ScreenTransition>(director, "_screenTransition") != null
                    ? "完了の後：画面トランジション（ScreenTransition）で GameScene へ移ります"
                    : "完了の後：自前の暗転で GameScene へ移ります（④ を押すと、Entry と同じ画面トランジションを付けます）");

                AddInfo(FindFirstInScene<AT_Murayama.PauseMenu.PauseMenu>(scene) != null
                    ? "ポーズメニュー：あり（説明中に閉じても時間は止めたまま。「リスタート」はテストフライトを読み直す＝Build Settings への追加が必要：チーム確認 T1）"
                    : "ポーズメニュー：シーンにありません（ポーズとの連携はしません）");
            }

            GameLifetimeScope scope = FindFirstInScene<GameLifetimeScope>(scene);
            if (scope == null)
            {
                AddError("GameLifetimeScope がありません（RaceManager が動きません）。");
            }
            else
            {
                RaceManager scopeRaceManager = GetObjectField<RaceManager>(scope, "_raceManager");
                if (scopeRaceManager != raceManager)
                {
                    AddError("GameLifetimeScope の Race Manager が、シーンの RaceManager と違います。");
                }
                else
                {
                    AddOk("GameLifetimeScope → RaceManager");
                }

                CheckNotNull(GetObjectField<CountdownUI>(scope, "_countdownUI"), "GameLifetimeScope の Countdown UI");
            }

            if (player != null)
            {
                PlayerFlightController flight = player.GetComponent<PlayerFlightController>();
                CourseSpline playerCourse = flight != null ? GetObjectField<CourseSpline>(flight, "_courseSpline") : null;
                if (playerCourse != course)
                {
                    AddWarning("Player の PlayerFlightController の Course Spline が、RaceManager のコースと違います。");
                }
                else
                {
                    AddOk("Player のコース = RaceManager のコース");
                }
            }

            TrackingRaceInputBootstrapper bootstrapper = FindFirstInScene<TrackingRaceInputBootstrapper>(scene);
            if (bootstrapper == null)
            {
                AddWarning("TrackingRaceInputBootstrapper がありません（キーボード入力だけになります）。");
            }
            else
            {
                RaceInputProvider provider = GetObjectField<RaceInputProvider>(bootstrapper, "_raceInputProvider");
                if (provider == null && bootstrapper.GetComponent<RaceInputProvider>() == null)
                {
                    AddError("TrackingRaceInputBootstrapper の Race Input Provider が未設定です。");
                }
                else
                {
                    AddOk("トラッキング入力 → Player の RaceInputProvider");
                }
            }

            CheckGameOnlyObjectsDisabled(builder, scene);

            if (course != null)
            {
                CheckCourseStraight(course);
            }

            bool inBuildSettings = false;
            foreach (EditorBuildSettingsScene buildScene in EditorBuildSettings.scenes)
            {
                if (buildScene.path == builder.OutputScenePath)
                {
                    inBuildSettings = true;
                    break;
                }
            }

            AddInfo(inBuildSettings
                ? "Build Settings に登録済みです。"
                : "Build Settings には未登録です（本編の流れに組み込むときにチームと相談：チーム確認事項 T1）。エディタでの単体再生には不要です。");

            EndReport();
        }

        private void CheckGameOnlyObjectsDisabled(TestFlightSceneBuilder builder, Scene scene)
        {
            HashSet<string> typeNames = new HashSet<string>(builder.DisableComponentTypeNames ?? Array.Empty<string>());
            int activeCount = 0;
            foreach (MonoBehaviour behaviour in FindAllInScene<MonoBehaviour>(scene))
            {
                if (behaviour != null && typeNames.Contains(behaviour.GetType().Name) && behaviour.gameObject.activeInHierarchy
                    && behaviour.GetComponent<TutorialNpc>() == null)
                {
                    activeCount++;
                    AddWarning($"本編専用のものが有効のままです（{behaviour.GetType().Name}）：{GetHierarchyPath(behaviour.transform)}");
                }
            }

            if (activeCount == 0)
            {
                AddOk("本編専用のもの（設定の型の一覧）はすべて無効です");
            }
        }

        private void CheckCourseStraight(CourseSpline course)
        {
            SerializedObject courseSerialized = new SerializedObject(course);
            SerializedProperty containerProperty = courseSerialized.FindProperty("pointsContainer");
            Transform root = containerProperty != null && containerProperty.objectReferenceValue is Transform container ? container : course.transform;

            List<Vector3> positions = new List<Vector3>();
            for (int i = 0; i < root.childCount; i++)
            {
                if (root.GetChild(i).TryGetComponent(out CourseSplinePoint point))
                {
                    positions.Add(point.transform.position);
                }
            }

            if (positions.Count < 2)
            {
                AddError("コースの制御点が2つ未満です。");
                return;
            }

            Vector3 first = positions[0];
            Vector3 last = positions[positions.Count - 1];
            Vector3 axis = (last - first).normalized;
            float maxDeviation = 0f;
            foreach (Vector3 position in positions)
            {
                Vector3 offset = position - first;
                maxDeviation = Mathf.Max(maxDeviation, (offset - axis * Vector3.Dot(offset, axis)).magnitude);
            }

            float length = Vector3.Distance(first, last);
            if (maxDeviation > 0.01f)
            {
                AddWarning($"コースが直線ではありません（直線からのずれ 最大 {maxDeviation:F2}m）。制御点 {positions.Count} 個、始点〜終点 {length:F0}m");
            }
            else
            {
                AddOk($"コースは直線です：制御点 {positions.Count} 個、始点〜終点 {length:F0}m");
            }
        }

        // ---------------------------------------------------------------
        // 共通
        // ---------------------------------------------------------------

        private void CheckNotNull(UnityEngine.Object value, string label)
        {
            if (value == null)
            {
                AddError($"{label} が未設定です。");
            }
            else
            {
                AddOk($"{label}：{value.name}");
            }
        }

        private static T GetObjectField<T>(UnityEngine.Object owner, string fieldName) where T : UnityEngine.Object
        {
            if (owner == null)
            {
                return null;
            }

            SerializedProperty property = new SerializedObject(owner).FindProperty(fieldName);
            return property != null && property.propertyType == SerializedPropertyType.ObjectReference ? property.objectReferenceValue as T : null;
        }

        private static void SetFloat(SerializedObject serialized, string fieldName, float value)
        {
            SerializedProperty property = serialized.FindProperty(fieldName);
            if (property != null && property.propertyType == SerializedPropertyType.Float)
            {
                property.floatValue = value;
            }
        }

        private static List<T> FindAllInScene<T>(Scene scene) where T : Component
        {
            List<T> results = new List<T>();
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return results;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                results.AddRange(root.GetComponentsInChildren<T>(true));
            }

            return results;
        }

        private static T FindFirstInScene<T>(Scene scene) where T : Component
        {
            List<T> all = FindAllInScene<T>(scene);
            return all.Count > 0 ? all[0] : null;
        }

        private static bool ContainsProtectedComponent(GameObject target, out string typeName)
        {
            foreach (Type type in ProtectedTypes)
            {
                if (target.GetComponentInChildren(type, true) != null)
                {
                    typeName = type.Name;
                    return true;
                }
            }

            typeName = null;
            return false;
        }

        private static string GetHierarchyPath(Transform transform)
        {
            StringBuilder builder = new StringBuilder(transform.name);
            Transform current = transform.parent;
            while (current != null)
            {
                builder.Insert(0, current.name + "/");
                current = current.parent;
            }

            return builder.ToString();
        }

        private static string GetDirectory(string assetPath)
        {
            int index = assetPath.LastIndexOf('/');
            return index > 0 ? assetPath.Substring(0, index) : assetPath;
        }

        // "Assets/A/B" のようなフォルダを、無ければ上から順に作る。
        private static bool EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return true;
            }

            string[] parts = folderPath.Split('/');
            if (parts.Length == 0 || parts[0] != "Assets")
            {
                return false;
            }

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

            return AssetDatabase.IsValidFolder(folderPath);
        }

        private void RunSelfTests()
        {
            BeginReport("⑦ 自動テスト");
            string result = TestFlightSelfTest.RunAll(out int passed, out int failed);
            _report.AddRange(result.TrimEnd().Split('\n'));
            _report.Add($"結果：{passed} 件成功 ／ {failed} 件失敗");
            _reportType = failed > 0 ? MessageType.Error : MessageType.Info;
            EndReport();
        }

        private void BeginReport(string title)
        {
            _report.Clear();
            _reportTitle = title;
            _reportType = MessageType.Info;
            _reportScroll = Vector2.zero;
        }

        private void EndReport()
        {
            Debug.Log(LogPrefix + _reportTitle + "\n" + string.Join("\n", _report));
            Repaint();
        }

        private void AddOk(string message)
        {
            _report.Add("✅ " + message);
        }

        private void AddInfo(string message)
        {
            _report.Add("ℹ️ " + message);
        }

        private void AddWarning(string message)
        {
            _report.Add("⚠️ " + message);
            if (_reportType != MessageType.Error)
            {
                _reportType = MessageType.Warning;
            }
        }

        private void AddError(string message)
        {
            _report.Add("❌ " + message);
            _reportType = MessageType.Error;
        }
    }
}
