using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace AT_Murayama.SpeedRingPostProcess.Editor
{
    /// <summary>
    /// SpeedRingPostProcessEffect（案A専用・本番構成）のカスタムインスペクター。
    /// ・Toolsメニュー（[MenuItem]）は一切使用せず、全操作をインスペクター内で完結。
    /// ・EditMode停止中でも 60fps リアルタイムプレビューしながら色・ビネット・ストリーク幅・速度を調整可能
    ///   （PlayMode開始・ドメインリロード・選択解除で自動停止＆0リセット）。
    /// </summary>
    [CustomEditor(typeof(SpeedRingPostProcessEffect))]
    public sealed class SpeedRingPostProcessEffectEditor : UnityEditor.Editor
    {
        private enum PreviewMode
        {
            None = 0,
            LoopAccel = 1,
            LoopDecel = 2,
            PulseAccel = 3,
            PulseDecel = 4
        }

        private const string BaseFolder = "Assets/Deverop/AT_Murayama/SpeedRingPostProcess";
        private const string MaterialFolder = BaseFolder + "/Materials";
        private const string MaterialPath = MaterialFolder + "/M_SpeedRingPostProcess.mat";
        private const string ProfileFolder = BaseFolder + "/Profiles";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";

        private static readonly string[] ColorPresetLabels =
        {
            "リング色\n(緑/コーラル)",
            "プラズマ\n(シアン/紫)",
            "サイバー\n(碧/ローズ)",
            "クール対比\n(青/藍)"
        };

        // EditMode プレビュー用静的状態（ビルドに含まれず、リロード・PlayMode遷移で自動クリア）
        private static SpeedRingPostProcessEffect s_previewTarget;
        private static PreviewMode s_previewMode = PreviewMode.None;
        private static double s_lastEditorTime;
        private static float s_previewAnimTime;
        private static float s_previewStrength;
        private static float s_previewImpact;
        private static float s_pulseRemaining;
        private static bool s_hooked;

        private bool _showSetupGuide;
        private bool _showAdvancedFields = true;
        private float _simulateDuration = 1.0f;
        private SpeedRingColorPreset _selectedColorPreset = SpeedRingColorPreset.RingSynced_GreenRed;
        private string _lastTestSummary;
        private MessageType _lastTestMessageType = MessageType.None;

        private void OnEnable()
        {
            EnsureEditorHooks();
        }

        private void OnDisable()
        {
            if (!Application.isPlaying && s_previewTarget == (SpeedRingPostProcessEffect)target)
            {
                StopEditModePreview();
            }
        }

        public override void OnInspectorGUI()
        {
            SpeedRingPostProcessEffect effect = (SpeedRingPostProcessEffect)target;

            DrawHeaderBanner();
            DrawSetupDiagnosticsPanel();
            EditorGUILayout.Space(4f);
            DrawPreviewPanel(effect);
            EditorGUILayout.Space(4f);
            DrawColorAndResetPanel(effect);
            EditorGUILayout.Space(4f);
            DrawProfileAndTestPanel(effect);
            EditorGUILayout.Space(4f);

            _showAdvancedFields = EditorGUILayout.Foldout(_showAdvancedFields, "詳細パラメータ（色・ビネット・ストリーク幅/速度・フェード時間）", true, EditorStyles.foldoutHeader);
            if (_showAdvancedFields)
            {
                serializedObject.Update();
                DrawDefaultInspector();
                if (serializedObject.ApplyModifiedProperties())
                {
                    if (!Application.isPlaying && s_previewMode != PreviewMode.None && s_previewTarget == effect)
                    {
                        PushEditModePreviewFrame();
                    }
                }
            }
        }

        // ====================================================================
        // セクション1: タイトル＆セットアップ自動診断
        // ====================================================================

        private void DrawHeaderBanner()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            EditorGUILayout.LabelField("SpeedRing Post-Process（案A: スタンダード・ストリーム 本番コントローラー）", titleStyle);
            EditorGUILayout.LabelField(
                "0 GC Alloc / 非使用時 GPU負荷 0（ConditionalFullScreenFeature 連携）/ SpeedRingPresentation 接続済み",
                EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        private void DrawSetupDiagnosticsPanel()
        {
            Shader shader = Shader.Find(SpeedRingPostProcessGlobals.ShaderName);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            bool rendererRegistered = IsRegisteredInPcRenderer(out bool featureActive);

            bool allGood = shader != null && mat != null && rendererRegistered && featureActive;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(
                allGood ? "✅ セットアップ状態：完了（GameViewで即表示可能）" : "🛠️ セットアップ状態（確認してください）",
                EditorStyles.boldLabel);

            EditorGUILayout.LabelField(shader != null
                ? "  ✅ シェーダー: Hidden/AT_Murayama/SpeedRingPostProcess（案A専用）"
                : "  ❌ シェーダーが見つかりません（Console を確認してください）");

            EditorGUILayout.LabelField(mat != null
                ? "  ✅ マテリアル: " + MaterialPath
                : "  ⚠️ マテリアル未作成: 下のボタンで1クリック生成できます");

            if (rendererRegistered && featureActive)
            {
                EditorGUILayout.LabelField("  ✅ PC_Renderer.asset: ConditionalFullScreenFeature 登録・有効化済み");
            }
            else if (rendererRegistered)
            {
                EditorGUILayout.LabelField("  ⚠️ PC_Renderer.asset: 登録されていますがチェックがOFFです");
            }
            else
            {
                EditorGUILayout.LabelField("  ⚠️ PC_Renderer.asset: 未登録（手順を確認してください）");
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("🛠️ マテリアル生成 / 更新", GUILayout.Height(24f)))
            {
                CreateOrUpdateMaterial();
            }

            if (mat != null && GUILayout.Button("📍 マテリアルを選択", GUILayout.Height(24f)))
            {
                EditorGUIUtility.PingObject(mat);
            }

            if (GUILayout.Button(_showSetupGuide ? "手順を閉じる" : "📋 PC_Renderer設定確認", GUILayout.Height(24f)))
            {
                _showSetupGuide = !_showSetupGuide;
            }
            EditorGUILayout.EndHorizontal();

            if (_showSetupGuide)
            {
                EditorGUILayout.HelpBox(
                    "【PC_Renderer.asset 設定値】\n" +
                    "・Renderer Feature: Conditional Full Screen Feature\n" +
                    "・Material: M_SpeedRingPostProcess\n" +
                    "・Pass Index: 0 / Injection Point: After Rendering Post Processing\n" +
                    "・Strength Property: _SpeedRingPostStrength / Threshold: 0.001",
                    MessageType.Info);

                if (GUILayout.Button("📍 PC_Renderer.asset をProjectでハイライト"))
                {
                    UnityEngine.Object pcRenderer = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(PcRendererPath);
                    if (pcRenderer != null)
                    {
                        EditorGUIUtility.PingObject(pcRenderer);
                    }
                }
            }

            EditorGUILayout.EndVertical();
        }

        // ====================================================================
        // セクション2: リアルタイムプレビュー（EditMode / PlayMode 両対応）
        // ====================================================================

        private void DrawPreviewPanel(SpeedRingPostProcessEffect effect)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            string modeTitle = Application.isPlaying
                ? "🎬 ライブ操作リモコン（PlayMode実行中）"
                : "🎬 リアルタイムプレビュー（EditMode停止中でもGameViewに反映）";
            EditorGUILayout.LabelField(modeTitle, EditorStyles.boldLabel);

            _simulateDuration = EditorGUILayout.Slider("通過テスト時間（秒）", _simulateDuration, 0.3f, 4.0f);

            EditorGUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(0.55f, 1.0f, 0.72f);
            if (GUILayout.Button("⚡ 加速通過テスト", GUILayout.Height(28f)))
            {
                if (Application.isPlaying)
                {
                    effect.PlaySpeedUp(_simulateDuration, 1f);
                }
                else
                {
                    StartEditModePreview(effect, PreviewMode.PulseAccel, _simulateDuration);
                }
            }

            GUI.backgroundColor = new Color(1.0f, 0.58f, 0.62f);
            if (GUILayout.Button("⚡ 減速通過テスト", GUILayout.Height(28f)))
            {
                if (Application.isPlaying)
                {
                    effect.PlaySlowDown(_simulateDuration, 1f);
                }
                else
                {
                    StartEditModePreview(effect, PreviewMode.PulseDecel, _simulateDuration);
                }
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            bool isLoopAccel = !Application.isPlaying && s_previewTarget == effect && s_previewMode == PreviewMode.LoopAccel;
            bool isLoopDecel = !Application.isPlaying && s_previewTarget == effect && s_previewMode == PreviewMode.LoopDecel;

            GUI.backgroundColor = isLoopAccel ? new Color(0.35f, 0.95f, 0.60f) : new Color(0.82f, 1.0f, 0.88f);
            if (GUILayout.Button(isLoopAccel ? "● 加速連続プレビュー中" : "▶ 加速 連続プレビュー", GUILayout.Height(24f)))
            {
                if (Application.isPlaying)
                {
                    effect.StopSlowDown(this);
                    effect.PlaySpeedUp(this, 1f);
                }
                else
                {
                    StartEditModePreview(effect, PreviewMode.LoopAccel, 0f);
                }
            }

            GUI.backgroundColor = isLoopDecel ? new Color(0.95f, 0.35f, 0.45f) : new Color(1.0f, 0.82f, 0.85f);
            if (GUILayout.Button(isLoopDecel ? "● 減速連続プレビュー中" : "▶ 減速 連続プレビュー", GUILayout.Height(24f)))
            {
                if (Application.isPlaying)
                {
                    effect.StopSpeedUp(this);
                    effect.PlaySlowDown(this, 1f);
                }
                else
                {
                    StartEditModePreview(effect, PreviewMode.LoopDecel, 0f);
                }
            }

            GUI.backgroundColor = new Color(0.92f, 0.92f, 0.92f);
            if (GUILayout.Button("⏹ 停止", GUILayout.Height(24f), GUILayout.Width(72f)))
            {
                if (Application.isPlaying)
                {
                    effect.StopAll(immediate: false);
                }
                else
                {
                    StopEditModePreview();
                }
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            float gStr = SpeedRingPostProcessGlobals.GetCurrentStrength();
            float gMode = SpeedRingPostProcessGlobals.GetCurrentMode();
            string modeLabel = gStr <= 0.001f ? "待機中（GPU負荷 0）" : (gMode >= 0.5f ? "減速デバフ表示中" : "加速バフ表示中");
            EditorGUILayout.LabelField(
                string.Format("状態: {0}  |  Strength: {1:F2}", modeLabel, gStr),
                EditorStyles.miniLabel);

            EditorGUILayout.EndVertical();
        }

        // ====================================================================
        // セクション3: カラーパレット ＆ 推奨初期値リセット
        // ====================================================================

        private void DrawColorAndResetPanel(SpeedRingPostProcessEffect effect)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("🎨 カラーパレット切替（強度・速度の調整を保ったまま色だけ変更）", EditorStyles.boldLabel);

            if (effect.Profile != null)
            {
                EditorGUILayout.HelpBox(
                    "現在 Profile アセットが割り当てられているため、Profile 側の値が優先されます。",
                    MessageType.Warning);
            }

            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < ColorPresetLabels.Length; i++)
            {
                SpeedRingColorPreset cPreset = (SpeedRingColorPreset)i;
                GUI.backgroundColor = (_selectedColorPreset == cPreset) ? new Color(1.0f, 0.92f, 0.55f) : Color.white;
                if (GUILayout.Button(ColorPresetLabels[i], GUILayout.Height(32f)))
                {
                    _selectedColorPreset = cPreset;
                    Undo.RecordObject(effect, "Apply SpeedRing Color Preset");
                    effect.ApplyColorPresetOnly(cPreset);
                    serializedObject.Update();
                    EditorUtility.SetDirty(effect);
                    RefreshPreviewIfRunning(effect);
                }
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(2f);
            if (GUILayout.Button("↺ 案Aの推奨デフォルト値へリセット（選択中カラーパレット適用）", GUILayout.Height(22f)))
            {
                Undo.RecordObject(effect, "Reset SpeedRing Pattern A Defaults");
                effect.ResetToDefault(_selectedColorPreset);
                serializedObject.Update();
                EditorUtility.SetDirty(effect);
                RefreshPreviewIfRunning(effect);
            }

            EditorGUILayout.EndVertical();
        }

        // ====================================================================
        // セクション4: Profileアセット保存・自動単体テスト
        // ====================================================================

        private void DrawProfileAndTestPanel(SpeedRingPostProcessEffect effect)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("💾 プリセット保存・検証ツール", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("💾 現在の調整を Profile アセット保存", GUILayout.Height(24f)))
            {
                SaveCurrentAsProfileAsset(effect);
            }

            if (GUILayout.Button("🧪 自動単体テスト実行（全10項目）", GUILayout.Height(24f)))
            {
                bool allPassed = SpeedRingPostProcessTest.RunAllFromInspector(out string summary);
                _lastTestSummary = summary;
                _lastTestMessageType = allPassed ? MessageType.Info : MessageType.Error;
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_lastTestSummary))
            {
                EditorGUILayout.HelpBox(_lastTestSummary, _lastTestMessageType);
            }

            EditorGUILayout.EndVertical();
        }

        // ====================================================================
        // EditMode プレビュー制御（自動停止・グローバル保護）
        // ====================================================================

        private static void EnsureEditorHooks()
        {
            if (s_hooked)
            {
                return;
            }

            s_hooked = true;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            AssemblyReloadEvents.beforeAssemblyReload += StopEditModePreview;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
            {
                StopEditModePreview();
            }
        }

        private static void StartEditModePreview(SpeedRingPostProcessEffect effect, PreviewMode mode, float pulseDuration)
        {
            EnsureEditorHooks();
            s_previewTarget = effect;
            s_previewMode = mode;
            s_lastEditorTime = EditorApplication.timeSinceStartup;
            s_previewStrength = 0.25f;
            s_previewImpact = 1.0f;
            s_pulseRemaining = pulseDuration;
            PushEditModePreviewFrame();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static void StopEditModePreview()
        {
            s_previewMode = PreviewMode.None;
            s_previewTarget = null;
            s_previewStrength = 0f;
            s_previewImpact = 0f;
            s_pulseRemaining = 0f;
            SpeedRingPostProcessGlobals.Reset();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static void RefreshPreviewIfRunning(SpeedRingPostProcessEffect effect)
        {
            if (!Application.isPlaying && s_previewMode != PreviewMode.None && s_previewTarget == effect)
            {
                s_previewImpact = 0.85f;
                PushEditModePreviewFrame();
            }
        }

        private static void OnEditorUpdate()
        {
            if (Application.isPlaying || s_previewMode == PreviewMode.None)
            {
                return;
            }

            if (s_previewTarget == null)
            {
                StopEditModePreview();
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - s_lastEditorTime), 0.001f, 0.05f);
            s_lastEditorTime = now;
            s_previewAnimTime += dt;

            bool isPulse = s_previewMode == PreviewMode.PulseAccel || s_previewMode == PreviewMode.PulseDecel;
            float targetStrength = 1f;
            if (isPulse)
            {
                s_pulseRemaining -= dt;
                if (s_pulseRemaining <= 0f)
                {
                    targetStrength = 0f;
                }
            }

            float rampSpeed = targetStrength > s_previewStrength ? (1f / 0.08f) : (1f / 0.28f);
            s_previewStrength = Mathf.MoveTowards(s_previewStrength, targetStrength, dt * rampSpeed);
            s_previewImpact = Mathf.Max(0f, s_previewImpact - dt / 0.18f);

            if (isPulse && s_pulseRemaining <= 0f && s_previewStrength <= 0.001f)
            {
                StopEditModePreview();
                return;
            }

            PushEditModePreviewFrame();
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static void PushEditModePreviewFrame()
        {
            if (s_previewTarget == null)
            {
                return;
            }

            bool isDecel = s_previewMode == PreviewMode.LoopDecel || s_previewMode == PreviewMode.PulseDecel;
            SpeedRingVisualConfig cfg = isDecel ? s_previewTarget.EffectiveDecelConfig : s_previewTarget.EffectiveAccelConfig;
            float curved = s_previewStrength * s_previewStrength * (3f - 2f * s_previewStrength);
            float impact = s_previewImpact * s_previewImpact;
            SpeedRingPostProcessGlobals.Push(in cfg, isDecel, curved, s_previewAnimTime, impact);
        }

        // ====================================================================
        // アセット生成・診断ユーティリティ
        // ====================================================================

        private static void CreateOrUpdateMaterial()
        {
            Shader shader = Shader.Find(SpeedRingPostProcessGlobals.ShaderName);
            if (shader == null)
            {
                EditorUtility.DisplayDialog(
                    "シェーダー未検出",
                    "シェーダー '" + SpeedRingPostProcessGlobals.ShaderName + "' が見つかりません。\nConsole にシェーダーエラーが出ていないか確認してください。",
                    "OK");
                return;
            }

            EnsureFolderExists(MaterialFolder);

            Material existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (existing == null)
            {
                Material mat = new Material(shader) { name = "M_SpeedRingPostProcess" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
                AssetDatabase.SaveAssets();
                EditorGUIUtility.PingObject(mat);
                Debug.Log("[SpeedRingPostProcess] マテリアルを作成しました: " + MaterialPath);
            }
            else
            {
                existing.shader = shader;
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                EditorGUIUtility.PingObject(existing);
                Debug.Log("[SpeedRingPostProcess] 既存マテリアルのシェーダーを更新しました: " + MaterialPath);
            }
        }

        private static void SaveCurrentAsProfileAsset(SpeedRingPostProcessEffect effect)
        {
            EnsureFolderExists(ProfileFolder);

            string rawPath = ProfileFolder + "/SpeedRingPostProcessProfile.asset";
            string uniquePath = AssetDatabase.GenerateUniqueAssetPath(rawPath);

            SpeedRingPostProcessProfile profile = ScriptableObject.CreateInstance<SpeedRingPostProcessProfile>();
            profile.accelConfig = effect.EffectiveAccelConfig;
            profile.decelConfig = effect.EffectiveDecelConfig;

            SerializedObject so = new SerializedObject(effect);
            SerializedProperty atkProp = so.FindProperty("_attackDuration");
            SerializedProperty relProp = so.FindProperty("_releaseDuration");
            SerializedProperty impProp = so.FindProperty("_impactDuration");
            if (atkProp != null) profile.attackDuration = atkProp.floatValue;
            if (relProp != null) profile.releaseDuration = relProp.floatValue;
            if (impProp != null) profile.impactDuration = impProp.floatValue;

            AssetDatabase.CreateAsset(profile, uniquePath);
            AssetDatabase.SaveAssets();
            EditorGUIUtility.PingObject(profile);
            Debug.Log("[SpeedRingPostProcess] Profileアセットを保存しました: " + uniquePath);
        }

        private static bool IsRegisteredInPcRenderer(out bool isActive)
        {
            isActive = false;
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(PcRendererPath);
            if (assets == null || assets.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < assets.Length; i++)
            {
                ScriptableRendererFeature feature = assets[i] as ScriptableRendererFeature;
                if (feature == null)
                {
                    continue;
                }

                SerializedObject so = new SerializedObject(feature);
                SerializedProperty prop = so.FindProperty("_strengthProperty");
                if (prop != null && string.Equals(prop.stringValue, SpeedRingPostProcessGlobals.StrengthPropertyName, StringComparison.Ordinal))
                {
                    isActive = feature.isActive;
                    return true;
                }
            }

            return false;
        }

        private static void EnsureFolderExists(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string[] parts = assetFolderPath.Split('/');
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
