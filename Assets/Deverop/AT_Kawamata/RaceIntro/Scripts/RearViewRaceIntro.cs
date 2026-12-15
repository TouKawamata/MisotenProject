using UnityEngine;

// スタートの演出の案1：後ろからPlayerを映し、上昇を追いかけ、上がり終わったらMainカメラの位置に合わせて切り替える。
// Playerは立ったままスタート位置に着き、GOでTake off → flyに移る。
public sealed class RearViewRaceIntro : RaceIntroBase
{
    [Header("カメラ（Playerの足元から見た位置。X＝右、Y＝上、Z＝前）")]
    [Tooltip("床に立っているとき")]
    [SerializeField] private Vector3 _idleOffset = new Vector3(2f, 2f, -7.5f);

    [Tooltip("上がり終わるとき")]
    [SerializeField] private Vector3 _ascentEndOffset = new Vector3(2.5f, 4.5f, -10f);

    [Tooltip("見る位置。左（Xがマイナス）に寄せると、先に上がる他のレーサーが入る")]
    [SerializeField] private Vector3 _lookOffset = new Vector3(-1f, 2.2f, 0f);

    [Tooltip("Playerを追うときの遅れ（秒）。0なら遅れなし")]
    [Min(0f)]
    [SerializeField] private float _followSmoothTime = 0.15f;

    [Header("Mainカメラに合わせる")]
    [Tooltip("上がり終わってから、Mainカメラの位置・向き・FOVに合うまでの秒数")]
    [Min(0.1f)]
    [SerializeField] private float _mergeSeconds = 1.2f;

    [Tooltip("合わせる途中で上を回る高さ（m）。Playerの体を突き抜けないようにする")]
    [Min(0f)]
    [SerializeField] private float _mergeArcHeight = 1f;

    private Vector3 _followPosition;
    private Vector3 _followVelocity;
    private float _introFieldOfView;

    protected override float Duration => AscentEndTime + _mergeSeconds;

    protected override float PlayerArrivalTime => AscentEndTime;

    protected override Vector3 PlayerAscentEndPosition => Player.GridPosition;

    protected override void Awake()
    {
        base.Awake();
        _introFieldOfView = IntroCamera != null ? IntroCamera.fieldOfView : 60f;
    }

    protected override void OnIntroStarted()
    {
        _followPosition = Player.Position;
        _followVelocity = Vector3.zero;
    }

    protected override void UpdateIntro(float time, float deltaTime)
    {
        if (time > AscentEndTime)
        {
            Player.SetPose(Player.GridPosition, Player.GridRotation);
        }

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
        Quaternion rotation = Quaternion.LookRotation(_followPosition + levelRotation * _lookOffset - position, Vector3.up);

        float mergeRate = Ease(Mathf.InverseLerp(AscentEndTime, Duration, time));
        Transform gameplay = GameplayCamera.transform;
        Vector3 arc = Vector3.up * (Mathf.Sin(mergeRate * Mathf.PI) * _mergeArcHeight);
        IntroCamera.transform.SetPositionAndRotation(
            Vector3.Lerp(position, gameplay.position, mergeRate) + arc,
            Quaternion.Slerp(rotation, gameplay.rotation, mergeRate));
        IntroCamera.fieldOfView = Mathf.Lerp(_introFieldOfView, GameplayCamera.fieldOfView, mergeRate);
    }
}
