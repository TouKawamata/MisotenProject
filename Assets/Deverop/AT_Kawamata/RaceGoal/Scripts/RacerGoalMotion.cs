using System;
using AT_Murayama.PlayerAnimation;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// ゴール後のレーサー1人分の見た目（飛行したまま降りる → 着地の姿勢 → 着地 → 喜ぶ、または立つ）を動かす。
// 動かすのはRacerAnimationControllerのCharacterAnimatorのTransformだけで、レーサー本体（当たり判定・通信の位置）は触らない。
// アニメーションはAnimatorControllerの上にPlayableGraphで重ね、重みを0から1にして飛行の姿勢からつなぐ（AnimatorControllerは変えない）。
// 毎フレーム、UpdateでTick、アニメーションが反映された後のLateUpdateでApplyPoseを呼ぶ。終わったら必ずRestoreを呼ぶ。
public sealed class RacerGoalMotion
{
    [Serializable]
    public sealed class Settings
    {
        [Tooltip("ゴールから着地までの秒数")]
        [Min(0.5f)]
        public float FallSeconds = 3f;

        [Tooltip("地面に着くときの落下の速さ（m/秒）。大きいほど、勢いよく着地する。クリップの落下より遅くはならない")]
        [Min(0f)]
        public float LandingSpeed = 45f;

        [Tooltip("ゴールした後も、飛行アニメーションと足裏の炎を続けるか。オフなら、ゴールしたらすぐに着地の姿勢へ切り替える（Flight Dive Angle・Pose Switch Secondsは使わない）")]
        public bool KeepFlying = true;

        [Tooltip("飛行中に、頭を下へ傾ける角度（度）。着地の姿勢へ切り替えるまで、この角度を保つ。0なら水平、90なら真下を向く")]
        [Range(0f, 90f)]
        public float FlightDiveAngle = 60f;

        [Tooltip("着地の何秒前に、飛行から着地の姿勢へ切り替え始めるか。大きいほど、高い所で切り替わる。"
            + "着地のクリップが動き出すまで（今のクリップでは着地の約0.28秒前）に切り替え終わるように、短すぎるときは自動で早める")]
        [Min(0f)]
        public float PoseSwitchSeconds = 0.6f;

        [Tooltip("飛行の姿勢から着地の姿勢へ移る秒数")]
        [Min(0.01f)]
        public float PoseBlendSeconds = 0.2f;

        [Tooltip("切り替え始めてから、体の向きが着地点の向きに変わり終わるまでの秒数。短いほど、素早く向きを変える")]
        [Min(0.01f)]
        public float TurnSeconds = 0.15f;
    }

    private const string HipBoneName = "spine_C0_0_jnt";

    // ゴールしてから、体が飛行中の角度になるまでの秒数。
    private const float DiveStartSeconds = 0.4f;

    // 着地の速さのために足す高さは、落ちる高さのこの割合まで（低い所から始めたときに、上に戻らないようにする）。
    private const float MaxExtraHeightRate = 0.5f;

    private const int GoalInput = 0;
    private const int StandInput = 1;

    private readonly Animator _animator;
    private readonly Transform _character;
    private readonly Transform _hip;
    private readonly BoostFlameView _flameView;
    private readonly SkinnedMeshRenderer[] _skins;
    private readonly bool[] _restUpdateWhenOffscreen;
    private readonly Vector3 _restLocalPosition;
    private readonly Quaternion _restLocalRotation;
    private readonly AnimatorCullingMode _restCullingMode;

    private readonly GoalClipTimeline _timeline;
    private readonly Vector3 _landingPosition;
    private readonly Quaternion _landingRotation;
    private readonly Quaternion _startRotation;
    private readonly GoalFallPath _path;
    private readonly float _extraFallSpeed;
    private readonly float _fallSeconds;
    private readonly float _flightDiveAngle;
    private readonly float _poseSwitchElapsed;
    private readonly float _poseBlendSeconds;
    private readonly float _turnSeconds;
    private readonly bool _standsUp;
    private readonly float _standStartSeconds;
    private readonly float _standBlendSeconds;

    private PlayableGraph _graph;
    private AnimationPlayableOutput _output;
    private AnimationMixerPlayable _mixer;
    private AnimationClipPlayable _goalPlayable;

    private float _elapsed;
    private bool _isFlameHidden;
    private Vector3 _hipPosition;
    private Vector3 _standHipPosition;
    private bool _hasStandHipPosition;

    private RacerGoalMotion(
        Animator animator,
        Transform hip,
        BoostFlameView flameView,
        GoalAnimationProfile profile,
        Vector3 landingPosition,
        Quaternion landingRotation,
        Vector3 startVelocity,
        Settings settings,
        bool standsUp)
    {
        _animator = animator;
        _character = animator.transform;
        _hip = hip;
        _flameView = flameView;
        _restLocalPosition = _character.localPosition;
        _restLocalRotation = _character.localRotation;
        _restCullingMode = animator.cullingMode;
        _skins = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        _restUpdateWhenOffscreen = new bool[_skins.Length];

        _timeline = profile.CreateTimeline();
        _landingPosition = landingPosition;
        _landingRotation = landingRotation;
        _startRotation = _character.rotation;
        _flightDiveAngle = settings.FlightDiveAngle;
        _poseBlendSeconds = Mathf.Max(0.01f, settings.PoseBlendSeconds);
        _turnSeconds = Mathf.Max(0.01f, settings.TurnSeconds);
        _standsUp = standsUp && profile.StandClip != null;
        _standStartSeconds = _timeline.ToSecondsFromLanding(profile.StandStartTime);
        _standBlendSeconds = Mathf.Max(0.01f, profile.StandBlendSeconds);

        // 姿勢と向きの切り替えは、クリップを進めて着地させる（LeadSeconds）前に終わらせ、どちらも必ず落下の中に収める。
        float minSwitchSeconds = _timeline.LeadSeconds + Mathf.Max(_poseBlendSeconds, _turnSeconds);
        _fallSeconds = Mathf.Max(settings.FallSeconds, minSwitchSeconds);
        _poseSwitchElapsed = settings.KeepFlying
            ? Mathf.Max(0f, _fallSeconds - Mathf.Max(settings.PoseSwitchSeconds, minSwitchSeconds))
            : 0f;

        _hipPosition = _hip.position;
        Heading = ToHeading(_character.forward);
        MeasureHoldPose(profile.CharacterClip, out Vector3 holdHipOffset, out Vector3 holdHipVelocity);
        Vector3 holdHipPosition = _landingPosition + _landingRotation * holdHipOffset;
        _extraFallSpeed = GetExtraFallSpeed(settings.LandingSpeed + holdHipVelocity.y, _hipPosition.y - holdHipPosition.y, _timeline.LeadSeconds);
        _path = new GoalFallPath(
            _hipPosition,
            startVelocity,
            holdHipPosition + Vector3.up * (_extraFallSpeed * _timeline.LeadSeconds),
            _landingRotation * holdHipVelocity + Vector3.down * _extraFallSpeed,
            _fallSeconds - _timeline.LeadSeconds);

        // 見た目が本体から離れるので、カメラに映らないと判定されて姿勢の更新や描画が止まらないようにする。
        _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        for (int i = 0; i < _skins.Length; i++)
        {
            _restUpdateWhenOffscreen[i] = _skins[i].updateWhenOffscreen;
            _skins[i].updateWhenOffscreen = true;
        }

        BuildGraph(profile);
        ApplyAnimation();
    }

    // 着地からの秒数（着地前はマイナス）。
    public float SecondsFromLanding => _elapsed - _fallSeconds;

    // ゴールからの秒数。
    public float Elapsed => _elapsed;

    // クリップの最後からの秒数（終わる前はマイナス）。
    public float SecondsFromEnd => SecondsFromLanding - _timeline.EndSeconds;

    public float ClipTime => _timeline.ToClipTime(SecondsFromLanding);

    public Vector3 HipPosition => _hipPosition;

    public Vector3 LandingPosition => _landingPosition;

    public Quaternion LandingRotation => _landingRotation;

    // 着地の姿勢へ切り替え始めてからの秒数（始める前はマイナス）。
    public float SecondsFromPoseSwitch => _elapsed - _poseSwitchElapsed;

    // 今のキャラの水平な向き。
    public Quaternion Heading { get; private set; }

    private float StandRate => _standsUp ? Mathf.SmoothStep(0f, 1f, (SecondsFromLanding - _standStartSeconds) / _standBlendSeconds) : 0f;

    // 見た目を動かせないレーサー（キャラクターモデルの無いDummyRacerなど）ならnullを返す。
    public static RacerGoalMotion Create(
        Transform racer,
        GoalAnimationProfile profile,
        Vector3 landingPosition,
        Quaternion landingRotation,
        Vector3 startVelocity,
        Settings settings,
        bool standsUp)
    {
        if (racer == null || profile == null || profile.CharacterClip == null)
        {
            return null;
        }

        var animationController = racer.GetComponentInChildren<RacerAnimationController>();
        if (animationController == null || animationController.CharacterAnimator == null)
        {
            return null;
        }

        Animator animator = animationController.CharacterAnimator;
        Transform hip = FindChild(animator.transform, HipBoneName);
        if (hip == null)
        {
            return null;
        }

        return new RacerGoalMotion(
            animator,
            hip,
            racer.GetComponentInChildren<BoostFlameView>(),
            profile,
            landingPosition,
            landingRotation,
            startVelocity,
            settings,
            standsUp);
    }

    public void Tick(float deltaTime)
    {
        _elapsed += deltaTime;
        if (!_isFlameHidden && _elapsed >= _poseSwitchElapsed)
        {
            SetFlameHidden(true);
        }

        ApplyAnimation();
    }

    // 骨の位置が決まった後に、見た目全体の位置・向きを決める。腰を基準にするので、姿勢をつないでいる間も体が跳ばない。
    public void ApplyPose()
    {
        if (_character == null || _hip == null)
        {
            return;
        }

        if (_elapsed < _path.Duration)
        {
            float turnRest = 1f - Mathf.Clamp01((_elapsed - _poseSwitchElapsed) / _turnSeconds);
            _character.rotation = Quaternion.Slerp(_landingRotation, GetFlightRotation(), turnRest * turnRest * turnRest);
            _character.position += _path.Evaluate(_elapsed) - _hip.position;
        }
        else
        {
            float extraHeight = _extraFallSpeed * Mathf.Max(0f, -SecondsFromLanding);
            _character.SetPositionAndRotation(_landingPosition + Vector3.up * extraHeight, _landingRotation);
            KeepHipWhileStanding();
        }

        _hipPosition = _hip.position;
        Heading = ToHeading(_character.forward);
    }

    // 見た目の位置・アニメーション・炎を元に戻す。シーンの破棄で、参照先が先に無くなっていることもある。
    public void Restore()
    {
        if (_graph.IsValid())
        {
            _graph.Destroy();
        }

        if (_character != null)
        {
            _character.SetLocalPositionAndRotation(_restLocalPosition, _restLocalRotation);
        }

        if (_animator != null)
        {
            _animator.cullingMode = _restCullingMode;
        }

        for (int i = 0; i < _skins.Length; i++)
        {
            if (_skins[i] != null)
            {
                _skins[i].updateWhenOffscreen = _restUpdateWhenOffscreen[i];
            }
        }

        if (_isFlameHidden)
        {
            SetFlameHidden(false);
        }
    }

    // 飛行の姿勢のまま、決まった角度で頭を下げる。軌道は途中でゆるやかになるので、上下の角度を進む向きに合わせると、途中で体が水平に起きてしまう。
    // 左右は進む向きに合わせる。
    private Quaternion GetFlightRotation()
    {
        // 切り替え始めたら、その時の向きから着地点の向きへ変える。
        float flightSeconds = Mathf.Min(_elapsed, _poseSwitchElapsed);
        Vector3 velocity = _path.EvaluateVelocity(flightSeconds);
        var horizontal = new Vector3(velocity.x, 0f, velocity.z);
        if (horizontal.sqrMagnitude < 0.0001f)
        {
            horizontal = _startRotation * Vector3.forward;
            horizontal.y = 0f;
        }

        Quaternion dive = ToHeading(horizontal) * Quaternion.Euler(_flightDiveAngle, 0f, 0f);
        return Quaternion.Slerp(_startRotation, dive, Mathf.SmoothStep(0f, 1f, flightSeconds / DiveStartSeconds));
    }

    private void SetFlameHidden(bool isHidden)
    {
        _isFlameHidden = isHidden;
        if (_flameView != null)
        {
            _flameView.SetHidden(isHidden);
        }
    }

    // クリップに入っている落下だけだと、高い所から落ちてきたときに着地の直前で急に遅くなる。
    // クリップを進めて着地させる間も体全体を下へ動かして、その分の速さを足す。
    private static float GetExtraFallSpeed(float lackingSpeed, float fallHeight, float leadSeconds)
    {
        if (leadSeconds <= 0f)
        {
            return 0f;
        }

        return Mathf.Clamp(lackingSpeed, 0f, Mathf.Max(0f, fallHeight) * MaxExtraHeightRate / leadSeconds);
    }

    private static Transform FindChild(Transform root, string childName)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == childName)
            {
                return child;
            }
        }

        return null;
    }

    private Quaternion ToHeading(Vector3 forward)
    {
        Vector3 horizontal = Vector3.ProjectOnPlane(forward, Vector3.up);
        return horizontal.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(horizontal) : _landingRotation;
    }

    // クリップの落下の姿勢での、腰の位置（足元の原点から）と落下の速度を測る。骨は測った後に元の姿勢へ戻す。
    private void MeasureHoldPose(AnimationClip clip, out Vector3 hipOffset, out Vector3 hipVelocity)
    {
        Transform[] bones = _character.GetComponentsInChildren<Transform>(true);
        var positions = new Vector3[bones.Length];
        var rotations = new Quaternion[bones.Length];
        var scales = new Vector3[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i].GetLocalPositionAndRotation(out positions[i], out rotations[i]);
            scales[i] = bones[i].localScale;
        }

        float interval = clip.frameRate > 0f ? 1f / clip.frameRate : 1f / 60f;
        hipOffset = SampleHipOffset(clip, _timeline.HoldTime);
        hipVelocity = (SampleHipOffset(clip, _timeline.HoldTime + interval) - hipOffset) / interval;

        for (int i = 0; i < bones.Length; i++)
        {
            bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
            bones[i].localScale = scales[i];
        }
    }

    private Vector3 SampleHipOffset(AnimationClip clip, float time)
    {
        clip.SampleAnimation(_character.gameObject, time);
        return Quaternion.Inverse(_character.rotation) * (_hip.position - _character.position);
    }

    private void BuildGraph(GoalAnimationProfile profile)
    {
        _graph = PlayableGraph.Create("RacerGoalMotion");
        _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        _mixer = AnimationMixerPlayable.Create(_graph, 2);

        // 時刻はApplyAnimationで毎フレーム入れるので、自動では進めない。
        _goalPlayable = AnimationClipPlayable.Create(_graph, profile.CharacterClip);
        _goalPlayable.SetSpeed(0d);
        _graph.Connect(_goalPlayable, 0, _mixer, GoalInput);
        _mixer.SetInputWeight(GoalInput, 1f);

        if (_standsUp)
        {
            AnimationClipPlayable standPlayable = AnimationClipPlayable.Create(_graph, profile.StandClip);
            standPlayable.SetSpeed(0d);
            _graph.Connect(standPlayable, 0, _mixer, StandInput);
            _mixer.SetInputWeight(StandInput, 0f);
        }

        _output = AnimationPlayableOutput.Create(_graph, "Goal", _animator);
        _output.SetSourcePlayable(_mixer);
        _output.SetWeight(0f);
        _graph.Play();
    }

    private void ApplyAnimation()
    {
        if (!_graph.IsValid())
        {
            return;
        }

        _output.SetWeight(Mathf.SmoothStep(0f, 1f, (_elapsed - _poseSwitchElapsed) / _poseBlendSeconds));
        _goalPlayable.SetTime(ClipTime);
        if (_standsUp)
        {
            float standRate = StandRate;
            _mixer.SetInputWeight(GoalInput, 1f - standRate);
            _mixer.SetInputWeight(StandInput, standRate);
        }
    }

    // クリップは起き上がりながら前へ動くが、立ち姿は足元の原点に立つので、そのまま混ぜると滑って戻る。腰の水平位置を保つ。
    private void KeepHipWhileStanding()
    {
        if (StandRate <= 0f)
        {
            return;
        }

        if (!_hasStandHipPosition)
        {
            _standHipPosition = _hipPosition;
            _hasStandHipPosition = true;
        }

        Vector3 offset = _standHipPosition - _hip.position;
        offset.y = 0f;
        _character.position += offset;
    }
}
