using UnityEngine;

// スタートの演出の案2：正面からPlayerを映し、上昇して安定したら、flyの姿勢でゆっくりスタート位置に着く。
// Take offは使わず、立ち姿からそのままflyに移る。着いたら待機の姿勢になり、少し待ったら暗転して、真っ黒の間にMainカメラへ切り替えて明ける。
public sealed class FrontViewRaceIntro : RaceIntroBase
{
    [Header("上がり終わってから")]
    [Tooltip("上がり終わる位置（スタート位置から見て。X＝右、Y＝上、Z＝前）。ここからflyでスタート位置まで進む")]
    [SerializeField] private Vector3 _ascentEndOffset = new Vector3(0f, -2.5f, -10f);

    [Tooltip("上がり終わってから、flyに移り始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _settleSeconds = 0.5f;

    [Tooltip("flyに移り始めてから、スタート位置に着くまでの秒数")]
    [Min(0.1f)]
    [SerializeField] private float _approachSeconds = 2.5f;

    [Tooltip("スタート位置に着いてから、暗転を始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _holdSeconds = 0.6f;

    [Header("カメラ（Playerの足元から見た位置。X＝右、Y＝上、Z＝前）")]
    [Tooltip("床に立っているとき")]
    [SerializeField] private Vector3 _idleOffset = new Vector3(2f, 1.8f, 8f);

    [Tooltip("上がり終わるとき")]
    [SerializeField] private Vector3 _ascentOffset = new Vector3(2f, 2.2f, 9f);

    [Tooltip("スタート位置に着くとき")]
    [SerializeField] private Vector3 _arrivalOffset = new Vector3(2.5f, 2.6f, 9.5f);

    [Tooltip("見る位置。左（Xがマイナス）に寄せると、上がっていく他のレーサーが入る")]
    [SerializeField] private Vector3 _lookOffset = new Vector3(-2.5f, 2.2f, 0f);

    [Tooltip("Playerを追うときの遅れ（秒）。0なら遅れなし")]
    [Min(0f)]
    [SerializeField] private float _followSmoothTime = 0.15f;

    [Header("暗転")]
    [SerializeField] private RaceIntroFade _fade;

    [Min(0.01f)]
    [SerializeField] private float _fadeOutSeconds = 0.4f;

    [Tooltip("真っ黒のままにする秒数（この間にMainカメラへ切り替える）")]
    [Min(0f)]
    [SerializeField] private float _blackSeconds = 0.2f;

    [Min(0.01f)]
    [SerializeField] private float _fadeInSeconds = 0.4f;

    private Vector3 _followPosition;
    private Vector3 _followVelocity;
    private bool _hasStartedFly;
    private bool _hasStartedLanding;
    private bool _hasSwitchedCamera;

    protected override float Duration => FadeInStartTime + _fadeInSeconds;

    protected override float PlayerArrivalTime => FlyStartTime + _approachSeconds;

    protected override Vector3 PlayerAscentEndPosition => Player.GridPosition + GetLevelRotation(Player) * _ascentEndOffset;

    private float FlyStartTime => AscentEndTime + _settleSeconds;

    private float FadeOutStartTime => PlayerArrivalTime + _holdSeconds;

    private float BlackStartTime => FadeOutStartTime + _fadeOutSeconds;

    private float FadeInStartTime => BlackStartTime + _blackSeconds;

    protected override void OnIntroStarted()
    {
        _hasStartedFly = false;
        _hasStartedLanding = false;
        _hasSwitchedCamera = false;
        _followPosition = Player.Position;
        _followVelocity = Vector3.zero;
        SetFade(0f);
    }

    protected override void UpdateIntro(float time, float deltaTime)
    {
        if (time > AscentEndTime)
        {
            UpdateApproach(time);
        }

        UpdateCamera(time, deltaTime);
        UpdateFade(time);
    }

    protected override void OnIntroEnded()
    {
        SetFade(0f);
    }

    // 上がり終わった位置で待つ → flyでスタート位置へ → 待機の姿勢。
    private void UpdateApproach(float time)
    {
        if (!_hasStartedFly && time >= FlyStartTime)
        {
            _hasStartedFly = true;
            Player.FadeToFly(FlyFadeSeconds);
        }

        if (!_hasStartedLanding && time >= PlayerArrivalTime - LandingFadeSeconds)
        {
            _hasStartedLanding = true;
            Player.FadeToSetUpEnd(LandingFadeSeconds);
        }

        float rate = Ease(Mathf.InverseLerp(FlyStartTime, PlayerArrivalTime, time));
        Player.SetPose(Vector3.Lerp(PlayerAscentEndPosition, Player.GridPosition, rate), Player.GridRotation);
    }

    private void UpdateCamera(float time, float deltaTime)
    {
        if (deltaTime > 0f && _followSmoothTime > 0f)
        {
            _followPosition = Vector3.SmoothDamp(_followPosition, Player.Position, ref _followVelocity, _followSmoothTime, Mathf.Infinity, deltaTime);
        }
        else if (_followSmoothTime <= 0f || time <= 0f)
        {
            _followPosition = Player.Position;
        }

        Vector3 offset = Vector3.Lerp(_idleOffset, _ascentOffset, Ease(Mathf.InverseLerp(AscentStartTime, AscentEndTime, time)));
        offset = Vector3.Lerp(offset, _arrivalOffset, Ease(Mathf.InverseLerp(FlyStartTime, PlayerArrivalTime, time)));
        Quaternion levelRotation = GetLevelRotation(Player);
        Vector3 position = _followPosition + levelRotation * offset;
        Quaternion rotation = Quaternion.LookRotation(_followPosition + levelRotation * _lookOffset - position, Vector3.up);
        IntroCamera.transform.SetPositionAndRotation(position, rotation);
    }

    private void UpdateFade(float time)
    {
        if (time < BlackStartTime)
        {
            SetFade(Mathf.InverseLerp(FadeOutStartTime, BlackStartTime, time));
            return;
        }

        if (!_hasSwitchedCamera)
        {
            _hasSwitchedCamera = true;
            ShowIntroCamera(false);
        }

        SetFade(1f - Mathf.InverseLerp(FadeInStartTime, Duration, time));
    }

    private void SetFade(float alpha)
    {
        if (_fade != null)
        {
            _fade.SetAlpha(alpha);
        }
    }
}
