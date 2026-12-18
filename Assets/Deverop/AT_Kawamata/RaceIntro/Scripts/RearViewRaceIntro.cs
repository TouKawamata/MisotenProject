using UnityEngine;

// スタートの演出の案1：Playerの真後ろから、Playerと同じ正面を向いて映し、上昇を追いかけ、上がり終わったら頭のすぐ後ろまで近づく。
// 近づき切るところで、まばたきのように素早く画面を閉じ、閉じきったらMainカメラ（一人称）へ切り替えてすぐ開く。
// 開ききってから少し待って、カウントダウンに移る。
// Playerは立ったままスタート位置に着き、GOでTake off → flyに移る。
public sealed class RearViewRaceIntro : RaceIntroBase
{
    [Header("カメラ（Playerの足元から見た位置。X＝右、Y＝上、Z＝前）")]
    [Tooltip("床に立っているとき")]
    [SerializeField] private Vector3 _idleOffset = new Vector3(0f, 2.2f, -7f);

    [Tooltip("上がり終わるとき")]
    [SerializeField] private Vector3 _ascentEndOffset = new Vector3(0f, 3f, -8f);

    [Tooltip("カメラを下へ向ける角度（度）。0ならPlayerと同じ正面（水平）を向く")]
    [Range(-30f, 60f)]
    [SerializeField] private float _lookDownAngle;

    [Tooltip("Playerを追うときの遅れ（秒）。0なら遅れなし")]
    [Min(0f)]
    [SerializeField] private float _followSmoothTime = 0.15f;

    [Header("頭に近づく")]
    [Tooltip("上がり終わってから、目を閉じ始めるまでの秒数（頭には、目が閉じきるときに着く）")]
    [Min(0f)]
    [SerializeField] private float _blinkStartSeconds = 0.9f;

    [Tooltip("近づき切る位置（頭から見て。X＝右、Y＝上、Z＝前）。頭の中に入らないように、Zはマイナスにする")]
    [SerializeField] private Vector3 _headOffset = new Vector3(0f, 0.15f, -1f);

    [Tooltip("頭のボーンの名前")]
    [SerializeField] private string _headBoneName = "neck_C0_head_jnt";

    [Header("まばたき")]
    [SerializeField] private RaceIntroBlink _blink;

    [Tooltip("目を閉じる秒数。閉じきったときにMainカメラへ切り替える")]
    [Min(0.01f)]
    [SerializeField] private float _closeSeconds = 0.1f;

    [Tooltip("閉じたままにする秒数。0なら閉じきったらすぐ開く")]
    [Min(0f)]
    [SerializeField] private float _blackSeconds;

    [Tooltip("目を開く秒数")]
    [Min(0.01f)]
    [SerializeField] private float _openSeconds = 0.18f;

    [Tooltip("開ききってから、カウントダウンを始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _waitAfterOpenSeconds = 0.5f;

    private Vector3 _followPosition;
    private Vector3 _followVelocity;
    private Transform _head;
    private bool _hasSwitchedCamera;

    protected override float Duration => OpenedTime + _waitAfterOpenSeconds;

    protected override float PlayerArrivalTime => AscentEndTime;

    protected override Vector3 PlayerAscentEndPosition => Player.GridPosition;

    // 頭に近づき切って、目が閉じ終わる時刻。
    private float ClosedTime => AscentEndTime + _blinkStartSeconds + _closeSeconds;

    private float OpenStartTime => ClosedTime + _blackSeconds;

    private float OpenedTime => OpenStartTime + _openSeconds;

    protected override void OnIntroStarted()
    {
        _followPosition = Player.Position;
        _followVelocity = Vector3.zero;
        _hasSwitchedCamera = false;
        _head = Player.FindBone(_headBoneName);
        if (_head == null)
        {
            Debug.LogWarning($"RearViewRaceIntro: 頭のボーン「{_headBoneName}」が見つからないため、Mainカメラの位置に近づきます", this);
        }

        SetBlink(0f);
    }

    protected override void OnIntroEnded()
    {
        SetBlink(0f);
    }

    protected override void UpdateIntro(float time, float deltaTime)
    {
        if (time > AscentEndTime)
        {
            Player.SetPose(Player.GridPosition, Player.GridRotation);
        }

        UpdateCamera(time, deltaTime);
        UpdateBlink(time);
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

        float ascentRate = Mathf.InverseLerp(AscentStartTime, AscentEndTime, time);
        Vector3 offset = Vector3.Lerp(_idleOffset, _ascentEndOffset, Ease(ascentRate));
        Quaternion levelRotation = GetLevelRotation(Player);
        Vector3 position = _followPosition + levelRotation * offset;
        Quaternion rotation = levelRotation * Quaternion.Euler(_lookDownAngle, 0f, 0f);

        // 頭に吸い込まれるように、だんだん速く近づく（着くときには目が閉じているので、止まり際は見えない）。
        float approachRate = Mathf.InverseLerp(AscentEndTime, ClosedTime, time);
        approachRate *= approachRate;
        Transform gameplay = GameplayCamera.transform;
        Vector3 headPosition = _head != null ? _head.position : gameplay.position;
        IntroCamera.transform.SetPositionAndRotation(
            Vector3.Lerp(position, headPosition + levelRotation * _headOffset, approachRate),
            Quaternion.Slerp(rotation, gameplay.rotation, approachRate));
    }

    private void UpdateBlink(float time)
    {
        if (time < ClosedTime)
        {
            SetBlink(Ease(Mathf.InverseLerp(ClosedTime - _closeSeconds, ClosedTime, time)));
            return;
        }

        if (!_hasSwitchedCamera)
        {
            _hasSwitchedCamera = true;
            ShowIntroCamera(false);
        }

        SetBlink(1f - Ease(Mathf.InverseLerp(OpenStartTime, OpenedTime, time)));
    }

    private void SetBlink(float rate)
    {
        if (_blink != null)
        {
            _blink.SetClosed(rate);
        }
    }
}
