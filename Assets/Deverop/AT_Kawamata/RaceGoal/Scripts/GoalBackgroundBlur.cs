using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 着地のポーズ中だけ、一時的なGlobal VolumeでPlayerにピントを合わせ、背景をぼかす。
// 演出が終わったらRestoreで片付ける。
public sealed class GoalBackgroundBlur
{
    [System.Serializable]
    public sealed class Settings
    {
        [Tooltip("ON：着地のポーズ中、背景をぼかす")]
        public bool Enabled = true;

        [Tooltip("ぼかしがかかりきるまでの秒数")]
        [Min(0f)]
        public float FadeSeconds = 0.3f;

        [Tooltip("レンズの焦点距離（mm）。大きいほど背景が強くぼける")]
        [Range(1f, 300f)]
        public float FocalLength = 70f;

        [Tooltip("絞り（F値）。小さいほど背景が強くぼける")]
        [Range(1f, 32f)]
        public float Aperture = 2.8f;

        [Tooltip("ピントの位置をPlayerから前後にずらす（m）。＋で奥")]
        public float FocusOffset = 0f;
    }

    private readonly Transform _cameraTransform;
    private readonly Settings _settings;
    private readonly Volume _volume;
    private readonly VolumeProfile _profile;
    private readonly DepthOfField _depthOfField;

    public GoalBackgroundBlur(Camera camera, Settings settings)
    {
        _cameraTransform = camera.transform;
        _settings = settings;

        var volumeObject = new GameObject("GoalBackgroundBlur");
        volumeObject.layer = GetVolumeLayer(camera);
        _volume = volumeObject.AddComponent<Volume>();
        _volume.isGlobal = true;
        _volume.priority = 100f;
        _volume.weight = 0f;

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _depthOfField = _profile.Add<DepthOfField>(true);
        _depthOfField.mode.Override(DepthOfFieldMode.Bokeh);
        _depthOfField.focalLength.Override(settings.FocalLength);
        _depthOfField.aperture.Override(settings.Aperture);
        _volume.profile = _profile;
    }

    public void Apply(Vector3 focusTarget, float deltaTime)
    {
        if (_cameraTransform == null || _volume == null)
        {
            return;
        }

        _volume.weight = _settings.FadeSeconds <= 0f
            ? 1f
            : Mathf.MoveTowards(_volume.weight, 1f, deltaTime / _settings.FadeSeconds);

        // 画面の中心からずれていても、カメラの正面方向の奥行きに合わせる。
        float depth = Vector3.Dot(focusTarget - _cameraTransform.position, _cameraTransform.forward);
        _depthOfField.focusDistance.Override(Mathf.Max(0.1f, depth + _settings.FocusOffset));
    }

    public void Restore()
    {
        if (_volume != null)
        {
            _volume.weight = 0f;
            DestroyObject(_volume.gameObject);
        }

        DestroyObject(_profile);
        DestroyObject(_depthOfField);
    }

    private static int GetVolumeLayer(Camera camera)
    {
        if (camera.TryGetComponent(out UniversalAdditionalCameraData data))
        {
            int mask = data.volumeLayerMask.value;
            for (int layer = 0; layer < 32; layer++)
            {
                if ((mask & (1 << layer)) != 0)
                {
                    return layer;
                }
            }
        }

        return 0;
    }

    private static void DestroyObject(Object target)
    {
        if (target == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Object.Destroy(target);
        }
        else
        {
            Object.DestroyImmediate(target);
        }
    }
}
