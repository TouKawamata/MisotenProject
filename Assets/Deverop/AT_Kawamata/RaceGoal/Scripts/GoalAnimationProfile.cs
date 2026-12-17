using UnityEngine;

// ゴール演出のアニメーション1種類分の設定（キャラ・カメラのクリップと、着地・起き上がりのコマ）。
// 順位ごとにGoalPresentationへ割り当てる。別のアニメーションにするときは、このアセットのクリップとコマを変えるだけでよい。
[CreateAssetMenu(fileName = "GoalAnimationProfile", menuName = "RaceGoal/Goal Animation Profile")]
public sealed class GoalAnimationProfile : ScriptableObject
{
    private const float DefaultFrameRate = 60f;

    [Header("クリップ")]
    [Tooltip("キャラのクリップ。骨の階層をゲームのキャラに合わせたもの（Tools/RaceGoalで作る）")]
    [SerializeField] private AnimationClip _characterClip;

    [Tooltip("着地からのカメラワーク。空なら、下のカメラのFBXを使う")]
    [SerializeField] private GoalCameraPattern _cameraPattern;

    [Tooltip("カメラのFBX（Camera Patternが空のときに使う）。これも空なら、カメラを切り替えず3人称のまま見せる")]
    [SerializeField] private GameObject _cameraModel;

    [Tooltip("カメラのFBXに入っているクリップ")]
    [SerializeField] private AnimationClip _cameraClip;

    [Header("着地（元のクリップのコマ）")]
    [Tooltip("落下中に止めておくコマ。着地の動きが始まる前のコマにする")]
    [Min(0)]
    [SerializeField] private int _holdFrame = 14;

    [Tooltip("足が地面に着くコマ")]
    [Min(0)]
    [SerializeField] private int _landingFrame = 31;

    [Header("区間を伸ばす（元のクリップのコマ）")]
    [Tooltip("ゆっくり再生し始めるコマ（着地のコマ以降）")]
    [Min(0)]
    [SerializeField] private int _stretchStartFrame = 31;

    [Tooltip("ゆっくり再生し終わるコマ")]
    [Min(0)]
    [SerializeField] private int _stretchEndFrame = 80;

    [Tooltip("区間を何倍の時間にするか（1なら伸ばさない）")]
    [Min(0.1f)]
    [SerializeField] private float _stretchScale = 2.5f;

    [Header("CPUの立ち姿")]
    [Tooltip("立ち姿にするクリップ（最初のコマの姿勢を使う）。空なら、CPUも最後までアニメーションする")]
    [SerializeField] private AnimationClip _standClip;

    [Tooltip("立ち姿に移り始めるコマ（起き上がったころ、ポーズの前）")]
    [Min(0)]
    [SerializeField] private int _standStartFrame = 100;

    [Tooltip("立ち姿に移る秒数")]
    [Min(0.01f)]
    [SerializeField] private float _standBlendSeconds = 0.4f;

    public AnimationClip CharacterClip => _characterClip;

    public GoalCameraPattern CameraPattern => _cameraPattern;

    public GameObject CameraModel => _cameraModel;

    public AnimationClip CameraClip => _cameraClip;

    public AnimationClip StandClip => _standClip;

    public float StandBlendSeconds => _standBlendSeconds;

    // コマ（元のクリップ）を秒に直すときの、1秒のコマ数。
    public float FrameRate => _characterClip != null && _characterClip.frameRate > 0f ? _characterClip.frameRate : DefaultFrameRate;

    public float StandStartTime => ToSeconds(_standStartFrame);

    public GoalClipTimeline CreateTimeline()
    {
        float clipLength = _characterClip != null ? _characterClip.length : 0f;
        return new GoalClipTimeline(
            ToSeconds(_holdFrame),
            ToSeconds(_landingFrame),
            ToSeconds(_stretchStartFrame),
            ToSeconds(_stretchEndFrame),
            _stretchScale,
            clipLength);
    }

    private float ToSeconds(int frame)
    {
        return frame / FrameRate;
    }
}
