using AT_Murayama.PlayerAnimation;
using AT_Murayama.PlayerAnimation.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// 弾発射モーション（Attack_Fixed.anim）を左右反転した Attack_Mirrored.anim を作り、弾発射のモーションをこれに差し替える。
// 反転の計算は、旋回モーション（LeftCurve_Mirrored.anim）と同じ RacerAnimationClipUtility.GenerateMirroredClipAsset を使う。
// 「Attackのクリップを作り直す」を実行すると Profile の Fire Clip が反転前に戻るので、そのあとにこちらも実行する。
// 同じアセットを上書きするので、参照は切れない。
public static class AttackMirrorClipBuilder
{
    private const string ProfilePath = "Assets/Deverop/AT_Murayama/PlayerAnimation/Generated/RacerAnimationProfile.asset";
    private const string SourcePath = "Assets/Deverop/AT_Murayama/PlayerAnimation/Generated/Attack_Fixed.anim";
    private const string OutputFolder = "Assets/Deverop/AT_Kawamata/Player/Animation";
    private const string OutputPath = OutputFolder + "/Attack_Mirrored.anim";

    [MenuItem("Tools/PlayerAnimation/Attackを左右反転して差し替える")]
    public static void Build()
    {
        RacerAnimationProfile profile = AssetDatabase.LoadAssetAtPath<RacerAnimationProfile>(ProfilePath);
        AnimationClip source = AssetDatabase.LoadAssetAtPath<AnimationClip>(SourcePath);
        if (profile == null || source == null || profile.ReferenceModelPrefab == null)
        {
            Debug.LogError($"AttackMirrorClipBuilder: {ProfilePath} か {SourcePath}、またはProfileのモデルが見つかりません");
            return;
        }

        RacerAnimationClipUtility.EnsureAssetFolderExists(OutputFolder);
        AnimationClip mirrored = RacerAnimationClipUtility.GenerateMirroredClipAsset(
            source,
            profile.ReferenceModelPrefab,
            OutputPath,
            loopTime: false,
            profile.MirrorBakeFrameRate,
            out string summary);

        if (mirrored == null)
        {
            Debug.LogError($"AttackMirrorClipBuilder: 反転クリップを作れませんでした\n{summary}");
            return;
        }

        // Profile は AnimatorController を作り直すときの元になるので、こちらも差し替えておく。
        profile.FireClip = mirrored;
        EditorUtility.SetDirty(profile);

        AnimatorController controller = profile.GeneratedController as AnimatorController;
        int replaced = controller != null ? ReplaceFireMotion(controller, mirrored) : 0;
        if (replaced == 0)
        {
            Debug.LogWarning("AttackMirrorClipBuilder: AnimatorController に Fire ステートが見つからず、モーションを差し替えられませんでした");
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"AttackMirrorClipBuilder: {OutputPath} を作り、弾発射のモーションを差し替えました（{mirrored.length:F3}秒）\n{summary}", mirrored);
    }

    // Fire ステートのモーションを clip にする。差し替えたステートの数を返す。
    private static int ReplaceFireMotion(AnimatorController controller, AnimationClip clip)
    {
        int replaced = 0;
        foreach (AnimatorControllerLayer layer in controller.layers)
        {
            replaced += ReplaceFireMotion(layer.stateMachine, clip);
        }

        if (replaced > 0)
        {
            EditorUtility.SetDirty(controller);
        }

        return replaced;
    }

    private static int ReplaceFireMotion(AnimatorStateMachine stateMachine, AnimationClip clip)
    {
        int replaced = 0;
        foreach (ChildAnimatorState child in stateMachine.states)
        {
            if (child.state.name != RacerAnimationProfile.StateFire)
            {
                continue;
            }

            child.state.motion = clip;
            EditorUtility.SetDirty(child.state);
            replaced++;
        }

        foreach (ChildAnimatorStateMachine sub in stateMachine.stateMachines)
        {
            replaced += ReplaceFireMotion(sub.stateMachine, clip);
        }

        return replaced;
    }
}
