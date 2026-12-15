using System;
using UnityEngine;

// ゴール演出のカメラ。PlayerのMainカメラをそのまま動かす（雲・音・UIがMainカメラを前提にしているため、別のカメラに切り替えない）。
// 1人称の位置 → 後ろ上の3人称へ引く → 着地で縦に揺れる → カメラのFBXの視点、の順に動かす。終わったら必ずRestoreを呼ぶ。
public sealed class GoalCameraWork
{
    [Serializable]
    public sealed class Settings
    {
        [Header("3人称への引き")]
        [Tooltip("1人称から3人称へ引き終わるまでの秒数")]
        [Min(0.01f)]
        public float PullBackSeconds = 2.5f;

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
        [Tooltip("縦の揺れの大きさ（m）")]
        [Min(0f)]
        public float ShakeAmplitude = 0.45f;

        [Tooltip("揺れの速さ（1秒に何往復するか）")]
        [Min(0f)]
        public float ShakeFrequency = 9f;

        [Tooltip("揺れの収まりの速さ。大きいほど早く止まる")]
        [Min(0f)]
        public float ShakeDamping = 7f;
    }

    private readonly Camera _camera;
    private readonly Transform _cameraTransform;
    private readonly CameraController _controller;
    private readonly Settings _settings;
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

    // カメラのFBXは、切り替えるときに引っかからないように最初に作っておく（映すのには使わず、位置・向き・画角だけを読む）。
    public GoalCameraWork(Camera camera, Settings settings, GoalAnimationProfile profile, Vector3 landingPosition, Quaternion landingRotation)
    {
        _camera = camera;
        _cameraTransform = camera.transform;
        _controller = camera.GetComponent<CameraController>();
        _settings = settings;
        _clip = profile.CameraClip;
        if (profile.CameraModel == null || _clip == null)
        {
            return;
        }

        _clipCameraRoot = CreateClipCamera(profile.CameraModel, landingPosition, landingRotation, out _clipCameraObject, out _clipCamera);
    }

    private bool HasClipCamera => _clipCamera != null;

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

    // LateUpdateで、キャラの位置が決まった後に呼ぶ。useClipCameraがtrueならカメラのFBXの視点にする。
    public void Apply(RacerGoalMotion motion, bool useClipCamera)
    {
        if (_camera == null)
        {
            return;
        }

        if (!_hasStarted)
        {
            Begin(motion);
        }

        if (useClipCamera && HasClipCamera)
        {
            ApplyClipCamera(motion.ClipTime);
        }
        else
        {
            ApplyThirdPerson(motion);
        }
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
        if (_controller != null)
        {
            _wasControllerEnabled = _controller.enabled;
            _controller.enabled = false;
        }
    }

    private void ApplyThirdPerson(RacerGoalMotion motion)
    {
        // 位置は、キャラが起き上がって頭が前を横切る前に離れるように、最初を速くする。向きと画角はなだらかに変える。
        float time = Mathf.Clamp01(motion.Elapsed / _settings.PullBackSeconds);
        float moveRate = 1f - (1f - time) * (1f - time);
        float rate = Mathf.SmoothStep(0f, 1f, time);

        Vector3 backOffset = motion.Heading * new Vector3(0f, _settings.Height, -_settings.Distance);
        Vector3 offset = Vector3.Lerp(_startOffset, backOffset, moveRate);
        offset += Vector3.up * (Mathf.Sin(moveRate * Mathf.PI) * _settings.ArcHeight);

        Vector3 position = motion.HipPosition + offset;
        position.y = Mathf.Max(position.y, motion.LandingPosition.y + _settings.MinFloorHeight);
        Quaternion lookRotation = Quaternion.LookRotation(motion.HipPosition - position, Vector3.up);

        position += Vector3.up * EvaluateShake(motion.SecondsFromLanding);
        _cameraTransform.SetPositionAndRotation(position, Quaternion.Slerp(_startRotation, lookRotation, rate));

        // ブーストの演出が毎フレーム画角を動かすので、ここで上書きする。
        _camera.fieldOfView = Mathf.Lerp(_restFieldOfView, _settings.FieldOfView, rate);
    }

    // 着地の瞬間に下へ沈み、揺れながら収まる。
    private float EvaluateShake(float secondsFromLanding)
    {
        if (secondsFromLanding <= 0f)
        {
            return 0f;
        }

        float decay = Mathf.Exp(-_settings.ShakeDamping * secondsFromLanding);
        return -_settings.ShakeAmplitude * decay * Mathf.Sin(secondsFromLanding * _settings.ShakeFrequency * Mathf.PI * 2f);
    }

    private void ApplyClipCamera(float clipTime)
    {
        _clip.SampleAnimation(_clipCameraObject, Mathf.Min(clipTime, _clip.length));
        Transform source = _clipCamera.transform;
        _cameraTransform.SetPositionAndRotation(source.position, source.rotation);
        _camera.fieldOfView = GetVerticalFieldOfView(_clipCamera, _camera.aspect);
    }
}
