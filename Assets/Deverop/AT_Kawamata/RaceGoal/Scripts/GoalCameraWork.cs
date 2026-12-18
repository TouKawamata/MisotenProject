using System;
using UnityEngine;

// ゴール演出のカメラ。PlayerのMainカメラをそのまま動かす（雲・音・UIがMainカメラを前提にしているため、別のカメラに切り替えない）。
// 1人称の位置 → 後ろ上の3人称へ一気に引く → カメラワーク（GoalCameraPattern）、の順に動かし、着地で揺らす。終わったら必ずRestoreを呼ぶ。
public sealed class GoalCameraWork
{
    [Serializable]
    public sealed class Settings
    {
        [Header("3人称への引き")]
        [Tooltip("1人称から3人称へ、勢いよく引き終わるまでの秒数。着地の姿勢に切り替わったときに、キャラの真後ろへ回る秒数にも使う")]
        [Min(0.01f)]
        public float PullBackSeconds = 0.35f;

        [Tooltip("キャラの後ろへの距離（m）")]
        [Min(0.1f)]
        public float Distance = 9f;

        [Tooltip("キャラの腰からの高さ（m）")]
        public float Height = 3.5f;

        [Tooltip("引く途中で頭の上を越えるための高さ（m）。0だと体の中を通り抜ける")]
        [Min(0f)]
        public float ArcHeight = 2f;

        [Tooltip("3人称の画角（度）")]
        [Range(10f, 120f)]
        public float FieldOfView = 60f;

        [Tooltip("床からこの高さ（m）より下には行かない")]
        [Min(0f)]
        public float MinFloorHeight = 1f;

        [Header("着地の揺れ")]
        [Tooltip("揺れの大きさ（カメラの位置。m）")]
        [Min(0f)]
        public float ShakeAmplitude = 0.35f;

        [Tooltip("揺れの大きさ（カメラの向き。度）")]
        [Min(0f)]
        public float ShakeAngle = 5f;

        [Tooltip("揺れの速さ（1秒に何往復するか）")]
        [Min(0f)]
        public float ShakeFrequency = 11f;

        [Tooltip("揺れの収まりの速さ。大きいほど早く止まる")]
        [Min(0f)]
        public float ShakeDamping = 5f;
    }

    // 揺れたカメラが床の下に入らないように、床からこの高さ（m）より上に保つ。
    private const float MinShakenHeight = 0.12f;

    // 横の揺れ・傾きの揺れは、縦と違う速さと大きさにする（同じだと、まっすぐな往復に見える）。
    private const float SideShakeRate = 0.5f;
    private const float SideShakeFrequencyRate = 0.77f;

    private readonly Camera _camera;
    private readonly Transform _cameraTransform;
    private readonly CameraController _controller;
    private readonly Settings _settings;
    private readonly GoalCameraPattern _pattern;
    private readonly GoalClipTimeline _timeline;
    private readonly float _frameRate;
    private readonly float _clipCameraDelay;
    private readonly AnimationClip _clip;
    private readonly GameObject _clipCameraRoot;
    private readonly GameObject _clipCameraObject;
    private readonly Camera _clipCamera;

    private bool _hasStarted;
    private bool _wasControllerEnabled;
    private Vector3 _restLocalPosition;
    private Quaternion _restLocalRotation;
    private float _restFieldOfView;
    private Vector3 _startOffset;
    private Quaternion _startRotation;
    private Quaternion _startHeading;

    // patternがnullなら、カメラのFBXを使う。clipCameraDelayは、そのときに着地の何秒後に切り替えるか。
    // カメラのFBXは、切り替えるときに引っかからないように最初に作っておく（映すのには使わず、位置・向き・画角だけを読む）。
    public GoalCameraWork(
        Camera camera,
        Settings settings,
        GoalAnimationProfile profile,
        GoalCameraPattern pattern,
        float clipCameraDelay,
        Vector3 landingPosition,
        Quaternion landingRotation)
    {
        _camera = camera;
        _cameraTransform = camera.transform;
        _controller = camera.GetComponent<CameraController>();
        _settings = settings;
        _timeline = profile.CreateTimeline();
        _frameRate = profile.FrameRate;
        _clipCameraDelay = clipCameraDelay;
        if (pattern != null && pattern.KeyCount > 0)
        {
            _pattern = pattern;
            return;
        }

        _clip = profile.CameraClip;
        if (profile.CameraModel == null || _clip == null)
        {
            return;
        }

        _clipCameraRoot = CreateClipCamera(profile.CameraModel, landingPosition, landingRotation, out _clipCameraObject, out _clipCamera);
    }

    // 3人称からカメラワークへ切り替わる、着地からの秒数（着地前はマイナス）。この瞬間にゲームUIも消す。
    public float SwitchSeconds => _pattern != null ? _pattern.GetStartSeconds(_timeline, _frameRate) : _clipCameraDelay;

    // クリップが終わってから、最後の姿勢のまま見せる秒数。
    public float EndHoldSeconds => _pattern != null ? _pattern.EndHoldSeconds : 0f;

    // カメラのFBXを、着地点を原点にして置く。クリップがFBXの一番上のTransformを動かすので、置く場所は親で決める。
    public static GameObject CreateClipCamera(GameObject model, Vector3 position, Quaternion rotation, out GameObject instance, out Camera camera)
    {
        var root = new GameObject("GoalClipCamera");
        root.transform.SetPositionAndRotation(position, rotation);
        instance = UnityEngine.Object.Instantiate(model, root.transform, false);
        camera = instance.GetComponentInChildren<Camera>(true);
        if (camera != null)
        {
            camera.enabled = false;
        }

        return root;
    }

    // 実際の縦の画角（度）。物理カメラ（焦点距離とフィルムの大きさ）でも、画面の縦横比に合わせた後の値になる。
    public static float GetVerticalFieldOfView(Camera camera, float aspect)
    {
        camera.aspect = aspect;
        return 2f * Mathf.Atan(1f / camera.projectionMatrix.m11) * Mathf.Rad2Deg;
    }

    // LateUpdateで、キャラの位置が決まった後に呼ぶ。
    public void Apply(RacerGoalMotion motion)
    {
        if (_camera == null)
        {
            return;
        }

        if (!_hasStarted)
        {
            Begin(motion);
        }

        if (motion.SecondsFromLanding < SwitchSeconds || (_pattern == null && _clipCamera == null))
        {
            ApplyThirdPerson(motion);
        }
        else if (_pattern != null)
        {
            ApplyPattern(motion);
        }
        else
        {
            ApplyClipCamera(motion.ClipTime);
        }

        ApplyShake(motion);
    }

    public void Restore()
    {
        if (_clipCameraRoot != null)
        {
            UnityEngine.Object.Destroy(_clipCameraRoot);
        }

        if (!_hasStarted || _camera == null)
        {
            return;
        }

        _cameraTransform.SetLocalPositionAndRotation(_restLocalPosition, _restLocalRotation);
        _camera.fieldOfView = _restFieldOfView;
        if (_controller != null)
        {
            _controller.enabled = _wasControllerEnabled;
        }
    }

    // CameraControllerがこのフレームの位置を決めた後に引き継ぐので、つなぎ目でカメラが跳ばない。
    private void Begin(RacerGoalMotion motion)
    {
        _hasStarted = true;
        _cameraTransform.GetLocalPositionAndRotation(out _restLocalPosition, out _restLocalRotation);
        _restFieldOfView = _camera.fieldOfView;
        _startOffset = _cameraTransform.position - motion.HipPosition;
        _startRotation = _cameraTransform.rotation;
        _startHeading = motion.Heading;
        if (_controller != null)
        {
            _wasControllerEnabled = _controller.enabled;
            _controller.enabled = false;
        }
    }

    private void ApplyThirdPerson(RacerGoalMotion motion)
    {
        // この後の切り替えと勢いを揃えて、一気に引く。引いた後にゆっくり回り込まないように、飛行中はキャラが向きを変えても、ゴールしたときの向きの後ろから追う。
        // 着地の姿勢に切り替わったら、背中が見えるように、キャラの真後ろへ一気に回る。
        float rate = EaseWhip(motion.Elapsed);
        Quaternion heading = Quaternion.SlerpUnclamped(_startHeading, motion.LandingRotation, EaseWhip(motion.SecondsFromPoseSwitch));

        Vector3 backOffset = heading * new Vector3(0f, _settings.Height, -_settings.Distance);
        Vector3 offset = Vector3.LerpUnclamped(_startOffset, backOffset, rate);
        offset += Vector3.up * (Mathf.Sin(Mathf.Clamp01(rate) * Mathf.PI) * _settings.ArcHeight);

        // 向きは、引き終わった位置からの向きへ変える（途中の位置から見ると、頭の上を越えるときに真下を向く）。
        Quaternion lookRotation = Quaternion.LookRotation(motion.HipPosition - ClampToFloor(motion.HipPosition + backOffset, motion), Vector3.up);
        _cameraTransform.SetPositionAndRotation(
            ClampToFloor(motion.HipPosition + offset, motion),
            Quaternion.SlerpUnclamped(_startRotation, lookRotation, rate));

        // ブーストの演出が毎フレーム画角を動かすので、ここで上書きする。
        _camera.fieldOfView = Mathf.LerpUnclamped(_restFieldOfView, _settings.FieldOfView, rate);
    }

    private float EaseWhip(float seconds)
    {
        return GoalCameraPattern.Ease(GoalCameraMove.Whip, Mathf.Clamp01(seconds / _settings.PullBackSeconds));
    }

    private Vector3 ClampToFloor(Vector3 position, RacerGoalMotion motion)
    {
        position.y = Mathf.Max(position.y, motion.LandingPosition.y + _settings.MinFloorHeight);
        return position;
    }

    private void ApplyPattern(RacerGoalMotion motion)
    {
        GoalCameraPose pose = _pattern.Evaluate(_timeline, _frameRate, motion.SecondsFromLanding);
        _cameraTransform.SetPositionAndRotation(
            motion.LandingPosition + motion.LandingRotation * pose.Position,
            motion.LandingRotation * pose.Rotation);
        _camera.fieldOfView = pose.FieldOfView;
    }

    // 着地と、揺れを付けた視点になった瞬間に、カメラを揺らす。
    private void ApplyShake(RacerGoalMotion motion)
    {
        Vector2 shake = EvaluateShake(motion.SecondsFromLanding);
        for (int i = 0; _pattern != null && i < _pattern.KeyCount; i++)
        {
            float strength = _pattern.GetKey(i).Shake;
            if (strength > 0f)
            {
                shake += EvaluateShake(motion.SecondsFromLanding - _pattern.GetSeconds(i, _timeline, _frameRate)) * strength;
            }
        }

        if (shake == Vector2.zero)
        {
            return;
        }

        // アップ（画角が小さい）のときは、同じ角度でも大きく見えるので、その分を弱める。
        float angle = _settings.ShakeAngle * Mathf.Min(1f, _camera.fieldOfView / _settings.FieldOfView);
        _cameraTransform.GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
        position += rotation * new Vector3(shake.x, shake.y, 0f) * _settings.ShakeAmplitude;
        position.y = Mathf.Max(position.y, motion.LandingPosition.y + MinShakenHeight);
        rotation *= Quaternion.Euler(-shake.y * angle, 0f, shake.x * angle);
        _cameraTransform.SetPositionAndRotation(position, rotation);
    }

    // 下へ沈み、揺れながら収まる（xが横、yが縦。大きさは約1）。
    private Vector2 EvaluateShake(float seconds)
    {
        if (seconds <= 0f)
        {
            return Vector2.zero;
        }

        float phase = seconds * _settings.ShakeFrequency * Mathf.PI * 2f;
        return new Vector2(SideShakeRate * Mathf.Sin(phase * SideShakeFrequencyRate), -Mathf.Sin(phase)) * Mathf.Exp(-_settings.ShakeDamping * seconds);
    }

    private void ApplyClipCamera(float clipTime)
    {
        _clip.SampleAnimation(_clipCameraObject, Mathf.Min(clipTime, _clip.length));
        Transform source = _clipCamera.transform;
        _cameraTransform.SetPositionAndRotation(source.position, source.rotation);
        _camera.fieldOfView = GetVerticalFieldOfView(_clipCamera, _camera.aspect);
    }
}
