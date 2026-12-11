#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace AT_Murayama.PlayerAnimation.Editor
{
    /// <summary>
    /// 弾発射モーション（Attack.fbx）を、キャラクターモデルの mainRig/ 階層に合わせた Attack_Fixed.anim へ変換し、Profile の Fire Clip に設定します。
    /// Attack.fbx は右腕が伸び切った瞬間に終わるため、腕を伸ばしたままの時間（HoldSeconds）を後ろに足します。
    /// Attack.fbx を差し替えたときは、メニューから作り直してください（同じアセットを上書きするので、AnimatorController の参照は切れません）。
    /// </summary>
    public static class RacerFireClipBuilder
    {
        public const string SourcePath = RacerAnimationClipUtility.DefaultAnimationFolderPath + "/Attack.fbx";
        public const string FixedFileName = "Attack_Fixed.anim";
        private const float HoldSeconds = 0.3f;
        private const string ProfilePath = "Assets/Deverop/AT_Murayama/PlayerAnimation/Generated/RacerAnimationProfile.asset";

        [MenuItem("Tools/PlayerAnimation/Attackのクリップを作り直す")]
        public static void Rebuild()
        {
            RacerAnimationProfile profile = AssetDatabase.LoadAssetAtPath<RacerAnimationProfile>(ProfilePath);
            AnimationClip source = RacerAnimationClipUtility.LoadPrimaryAnimationClipFromAsset(SourcePath);
            if (profile == null || source == null)
            {
                Debug.LogError($"RacerFireClipBuilder: {ProfilePath} か {SourcePath} が見つかりません");
                return;
            }

            bool needsPrefix = RacerAnimationClipUtility.DoesClipNeedMainRigPrefix(source, profile.ReferenceModelPrefab);
            AnimationClip clip = RacerAnimationClipUtility.BuildPathNormalizedClipInMemory(source, needsPrefix, loopTime: false, clipName: "Attack_Fixed");
            AppendHold(clip, HoldSeconds);
            profile.FireClip = RacerAnimationClipUtility.SaveOrUpdateAnimationClipAsset(clip, $"{profile.GeneratedAssetFolder}/{FixedFileName}");
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            Debug.Log($"RacerFireClipBuilder: {FixedFileName} を作り直しました（{profile.FireClip.length:F3}秒）");
        }

        // 最後の姿勢のまま、seconds だけクリップを伸ばす。
        private static void AppendHold(AnimationClip clip, float seconds)
        {
            float end = clip.length + seconds;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                Keyframe[] keys = AnimationUtility.GetEditorCurve(clip, binding).keys;
                int last = keys.Length - 1;
                keys[last].outTangent = 0f;

                AnimationCurve curve = new AnimationCurve(keys);
                curve.AddKey(new Keyframe(end, keys[last].value, 0f, 0f));
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
        }
    }
}
#endif
