using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AT_Murayama.TestFlight.Editor
{
    // TutorialDirector のインスペクター。区間の一覧の確認と、再生中の状態表示・確認用のボタン（成功にする／失敗にする）を出す。
    [CustomEditor(typeof(TutorialDirector))]
    public sealed class TutorialDirectorEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            TutorialDirector director = (TutorialDirector)target;

            EditorGUILayout.BeginVertical("box");
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            EditorGUILayout.LabelField("🛫 テストフライト 進行役（TutorialDirector）", titleStyle);
            EditorGUILayout.HelpBox(
                "RaceManager の Intro 枠にこのコンポーネントを入れて使います（TestFlightSceneBuilder の ④ で自動設定）。\n" +
                "区間はコースの始点からの距離で決めます。区間のゴールにプレイヤーが着くと成功です。\n" +
                "失敗：移動区間は障害物に正面から当たったとき（暗転するパターンのみ）、NPCの区間はNPCが先に区間のゴールに着いたとき。\n" +
                "シールドの区間は、妨害弾に当たったときも失敗（1発で失敗／1発までは許す を切り替えられる）。\n" +
                "下の確認用ボタンでも、成功・失敗を試せます。",
                MessageType.Info);

            if (Application.isPlaying)
            {
                DrawRuntimeStatus(director);
            }
            else
            {
                DrawSectionSummary(director);
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(6);
            DrawDefaultInspector();

            if (Application.isPlaying)
            {
                Repaint();
            }
        }

        private static void DrawRuntimeStatus(TutorialDirector director)
        {
            TutorialSection section = director.CurrentSection;
            string sectionLabel = section != null
                ? $"{director.CurrentSectionIndex + 1}/{director.Sections.Count} {section.Name}（{section.StartDistance:F0}m → {section.GoalDistance:F0}m）"
                : "（なし）";

            EditorGUILayout.LabelField("段階", director.Phase.ToString());
            EditorGUILayout.LabelField("区間", sectionLabel);
            EditorGUILayout.LabelField("プレイヤーの距離", $"{director.PlayerDistance:F1} m");
            if (director.Npc != null)
            {
                string npcState = director.Npc.IsParked
                    ? "止めている（見えない）"
                    : $"{director.NpcDistance:F1} m（残りの妨害弾 {director.Npc.Input.ShotsRemaining}{(director.Npc.Input.IsAiming ? "・狙っている（警告中）" : director.Npc.Input.IsWaitingForShieldRecovery ? "・シールドの回復待ち" : "")}）";
                EditorGUILayout.LabelField("NPC", npcState);
            }

            if (section != null && section.NpcShoots)
            {
                EditorGUILayout.LabelField("妨害弾に当たった数", $"{director.JammerHitCount} 発（許すのは {director.AllowedJammerHits} 発まで）");
                string ruleLabel = director.JammerHitRule == ETutorialJammerHitRule.FailOnFirstHit
                    ? "今：1発で失敗 → 「1発まで許す」にする"
                    : "今：1発まで許す → 「1発で失敗」にする";
                if (GUILayout.Button(ruleLabel))
                {
                    director.JammerHitRule = director.JammerHitRule == ETutorialJammerHitRule.FailOnFirstHit
                        ? ETutorialJammerHitRule.AllowOneHit
                        : ETutorialJammerHitRule.FailOnFirstHit;
                }
            }
            EditorGUILayout.LabelField("Time.timeScale", Time.timeScale.ToString("F2"));
            if (director.Player != null)
            {
                EditorGUILayout.LabelField("ブーストゲージ",
                    $"{director.Player.BoostGaugeNormalized * 100f:F0}%（自動回復 {(director.Player.IsBoostAutoRecoveryEnabled ? "あり" : "止めている")}）");
            }
            if (TutorialRealtime.IsPaused)
            {
                EditorGUILayout.LabelField("ポーズメニュー", "開いている（説明・暗転の時間は止まっている）");
            }

            TutorialInputGate gate = director.InputGate;
            if (gate != null)
            {
                EditorGUILayout.LabelField("使える能力",
                    $"ブースト {(gate.AllowBoost ? "○" : "×")} ／ シールド {(gate.AllowShield ? "○" : "×")} ／ 妨害弾 {(gate.AllowJammer ? "○" : "×")}");
            }

            bool canOperate = director.Phase == TutorialDirector.EPhase.Playing && !director.IsFlowRunning;
            using (new EditorGUI.DisabledScope(!canOperate))
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("✅ 今の区間を成功にする", GUILayout.Height(24)))
                {
                    director.DebugForceSucceed();
                }

                if (GUILayout.Button("❌ 今の区間を失敗にする（やり直し）", GUILayout.Height(24)))
                {
                    director.DebugForceFail();
                }

                EditorGUILayout.EndHorizontal();
            }
        }

        private static void DrawSectionSummary(TutorialDirector director)
        {
            float courseLength = director.CourseSpline != null ? director.CourseSpline.TotalLength : 0f;
            float previousGoal = float.NegativeInfinity;
            for (int i = 0; i < director.Sections.Count; i++)
            {
                TutorialSection section = director.Sections[i];
                string warning = string.Empty;
                if (section.GoalDistance <= section.StartDistance)
                {
                    warning = "  ⚠️ゴールがスタート以前";
                }
                else if (section.StartDistance < previousGoal)
                {
                    warning = "  ⚠️前の区間と重なっている";
                }
                else if (courseLength > 0f && section.GoalDistance > courseLength)
                {
                    warning = "  ⚠️コースの長さを超えている";
                }

                EditorGUILayout.LabelField($"{i + 1}. {section.Name}（{section.Kind}）", $"{section.StartDistance:F0}m → {section.GoalDistance:F0}m{warning}");
                previousGoal = section.GoalDistance;
            }

            if (courseLength > 0f)
            {
                EditorGUILayout.LabelField("コースの長さ", $"{courseLength:F0} m");
                RaceSettings settings = GetRaceSettings(director);
                if (settings != null)
                {
                    float raceGoal = courseLength - settings.GoalDistanceFromEnd;
                    float lastGoal = director.Sections.Count > 0 ? director.Sections[director.Sections.Count - 1].GoalDistance : 0f;
                    string goalWarning = lastGoal > raceGoal - RaceGoalMargin ? "  ⚠️最後の区間のゴールより手前（推奨値のボタンで直せる）" : string.Empty;
                    EditorGUILayout.LabelField("RaceManager のゴール", $"{raceGoal:F0} m（末尾から {settings.GoalDistanceFromEnd:F0}m 手前）{goalWarning}");
                }
            }

            EditorGUILayout.LabelField("妨害弾に当たったとき", director.JammerHitRule == ETutorialJammerHitRule.FailOnFirstHit ? "1発で失敗" : "1発まで許す（2発目で失敗）");
            EditorGUILayout.LabelField("妨害弾の警告", director.JammerWarning != null
                ? $"{director.JammerWarning.GetType().Name}{(director.JammerWarning is TutorialJammerWarningTemporary ? "（仮の警告）" : "")}"
                : "未設定（再生すると仮の警告を付ける。④ のボタンで付けておける）");

            EditorGUILayout.Space(4);
            if (GUILayout.Button("📏 区間の位置と長さを推奨の並びにする（移動の区間を長くして、障害物の間隔を広げる）", GUILayout.Height(24)))
            {
                string layout =
                    $"移動の区間 {TutorialDirector.RecommendedMovementSectionLength:F0}m（障害物4枚なら {TutorialDirector.RecommendedMovementSectionLength / 5f:F0}m 間隔）・" +
                    $"ブースト／妨害弾 {TutorialDirector.RecommendedNpcSectionLength:F0}m・シールド {TutorialDirector.RecommendedShieldSectionLength:F0}m・" +
                    $"区間の間 {TutorialDirector.RecommendedSectionGap:F0}m（コースは {TutorialDirector.RecommendedCourseLength:F0}m 必要）";
                if (EditorUtility.DisplayDialog("区間の位置と長さを推奨の並びにする",
                        "すべての区間のスタート・ゴールの距離を書き換えます（説明文・NPCの設定は変えません。Undoで戻せます）。\n" +
                        "RaceManager のゴールが最後の区間より手前なら、専用の RaceSettings のゴールを末尾寄りにします。\n\n" + layout +
                        "\n\nこの後、ビルダーの ⑤ で「既定に戻す」を選んで、障害物を置き直してください。",
                        "書き換える", "やめる"))
                {
                    ApplyRecommendedLayout(director, layout);
                }
            }

            string recommended =
                $"区間の長さ {TutorialDirector.RecommendedShieldSectionLength:F0}m・NPC {TutorialDirector.RecommendedShieldNpcOffset:+0;-0}m／速度 ×{TutorialDirector.RecommendedShieldNpcSpeedMultiplier:F2}・" +
                $"妨害弾 {TutorialDirector.RecommendedShieldShotCount} 発（{TutorialDirector.RecommendedShieldFirstShotDelay:F1} 秒後から狙う、最短 {TutorialDirector.RecommendedShieldShotInterval:F0} 秒ごと）・" +
                $"警告から {TutorialDirector.RecommendedShieldWarningLeadTime:F1} 秒後に撃つ・シールドの回復 +{TutorialDirector.RecommendedShieldDelayAfterRecovery:F1} 秒を待つ";
            if (GUILayout.Button("🛡 シールドの区間に推奨値を入れる", GUILayout.Height(24)))
            {
                if (EditorUtility.DisplayDialog("シールドの区間に推奨値を入れる",
                        "シールドの区間の、ゴールの距離とNPCの設定を書き換えます（Undoで戻せます）。\n" +
                        "RaceManager のゴールが最後の区間のゴールより手前なら、専用の RaceSettings（TestFlight/Data）のゴールを末尾寄りにします。\n\n" + recommended,
                        "入れる", "やめる"))
                {
                    ApplyRecommendedShieldSettings(director, recommended);
                }
            }
        }

        // RaceManager のゴールが、最後の区間のゴールよりこの距離以上先にあるようにする。
        private const float RaceGoalMargin = 20f;

        private const string OwnSettingsFolder = "Assets/Deverop/AT_Murayama/";

        private static void ApplyRecommendedShieldSettings(TutorialDirector director, string recommended)
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("シールドの区間に推奨値を入れる");

            Undo.RecordObject(director, "シールドの区間に推奨値を入れる");
            int count = director.ApplyRecommendedShieldSettings();
            EditorUtility.SetDirty(director);
            if (!EditorUtility.IsPersistent(director))
            {
                EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            }

            Debug.Log($"TutorialDirector: シールドの区間 {count} 件に推奨値を入れた（{recommended}）", director);
            AdjustRaceGoal(director);
            Undo.CollapseUndoOperations(undoGroup);
        }

        private static void ApplyRecommendedLayout(TutorialDirector director, string layout)
        {
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("区間を推奨の並びにする");

            Undo.RecordObject(director, "区間を推奨の並びにする");
            float lastGoal = director.ApplyRecommendedLayout();
            EditorUtility.SetDirty(director);
            if (!EditorUtility.IsPersistent(director))
            {
                EditorSceneManager.MarkSceneDirty(director.gameObject.scene);
            }

            Debug.Log($"TutorialDirector: 区間を推奨の並びにした（最後の区間のゴール {lastGoal:F0}m。{layout}）。ビルダーの ⑤ で「既定に戻す」を選んで、障害物を置き直してください", director);

            float courseLength = director.CourseSpline != null ? director.CourseSpline.TotalLength : 0f;
            if (courseLength > 0f && courseLength < lastGoal + RaceGoalMargin)
            {
                Debug.LogWarning($"TutorialDirector: コース（{courseLength:F0}m）が短く、最後の区間（ゴール {lastGoal:F0}m）が収まりません。" +
                                 $"ビルダーのコースの長さを {TutorialDirector.RecommendedCourseLength:F0}m にして ② を押し、コースを延ばしてから、もう一度このボタンを押してください", director);
            }
            else
            {
                AdjustRaceGoal(director);
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        // RaceManager のゴールが最後の区間のゴールより手前なら、専用の RaceSettings のゴールを末尾寄りにする（本編の RaceSettings は変えない）。
        private static void AdjustRaceGoal(TutorialDirector director)
        {
            float courseLength = director.CourseSpline != null ? director.CourseSpline.TotalLength : 0f;
            RaceSettings settings = GetRaceSettings(director);
            if (courseLength <= 0f || settings == null || director.Sections.Count == 0)
            {
                Debug.LogWarning("TutorialDirector: コースか RaceManager の RaceSettings が見つからないため、RaceManager のゴールを確かめられませんでした", director);
                return;
            }

            float lastGoal = director.Sections[director.Sections.Count - 1].GoalDistance;
            float maxGoalFromEnd = courseLength - lastGoal - RaceGoalMargin;
            if (settings.GoalDistanceFromEnd <= maxGoalFromEnd)
            {
                return;
            }

            string path = AssetDatabase.GetAssetPath(settings);
            if (!path.StartsWith(OwnSettingsFolder))
            {
                Debug.LogWarning($"TutorialDirector: RaceManager のゴール（末尾から {settings.GoalDistanceFromEnd:F0}m）が最後の区間のゴール（{lastGoal:F0}m）より手前ですが、" +
                                 $"RaceSettings が専用のコピーではないため変えません：{path}（ビルダーの ② で専用のコピーに差し替えてから、もう一度押してください）", director);
                return;
            }

            if (maxGoalFromEnd < 0f)
            {
                Debug.LogWarning($"TutorialDirector: 最後の区間のゴール（{lastGoal:F0}m）がコースの末尾（{courseLength:F0}m）に近すぎます。区間を短くするか、コースを延ばしてください", director);
                return;
            }

            SerializedObject serialized = new SerializedObject(settings);
            SerializedProperty goalFromEnd = serialized.FindProperty("_goalDistanceFromEnd");
            if (goalFromEnd == null)
            {
                Debug.LogWarning("TutorialDirector: RaceSettings に _goalDistanceFromEnd が見つかりません（RaceSettings側の変更の可能性）", director);
                return;
            }

            float before = goalFromEnd.floatValue;
            goalFromEnd.floatValue = Mathf.Floor(maxGoalFromEnd);
            serialized.ApplyModifiedProperties();
            AssetDatabase.SaveAssetIfDirty(settings);
            Debug.Log($"TutorialDirector: 専用の RaceSettings のゴールを、末尾から {before:F0}m → {goalFromEnd.floatValue:F0}m 手前にした（RaceManager のゴール {courseLength - goalFromEnd.floatValue:F0}m）：{path}", settings);
        }

        private static RaceSettings GetRaceSettings(TutorialDirector director)
        {
            if (director.RaceManager == null)
            {
                return null;
            }

            SerializedObject serialized = new SerializedObject(director.RaceManager);
            SerializedProperty settings = serialized.FindProperty("_settings");
            return settings != null ? settings.objectReferenceValue as RaceSettings : null;
        }
    }
}
