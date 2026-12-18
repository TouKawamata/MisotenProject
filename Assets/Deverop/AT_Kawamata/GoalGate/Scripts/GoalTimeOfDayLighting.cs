// ゲートのルートに付け、空の時刻に合わせてホログラムと照明を調整する。
using System;
using UnityEngine;
using Minakuchi.Sky;

[ExecuteAlways]
public class GoalTimeOfDayLighting : MonoBehaviour
{
    [Serializable]
    private class LampLight
    {
        [Tooltip("夜間に点灯する照明")]
        public Light Light;
        [Tooltip("完全に点灯した時の強さ")]
        public float MaxIntensity;
    }

    [Header("時刻")]
    [Tooltip("参照する空。実行中は未指定なら現在の空を使う")]
    [SerializeField] private SkyTransitionController _sky;
    [Tooltip("空の時刻に合わせる")]
    [SerializeField] private bool _useSky = true;
    [Range(0, 24)]
    [Tooltip("空を使わない場合の確認用時刻")]
    [SerializeField] private float _previewHour = 12f;

    [Header("時刻ごとの調整")]
    [Tooltip("発光の倍率（横軸は時）")]
    [SerializeField] private AnimationCurve _intensityByHour = new AnimationCurve(new Keyframe(0, .8f), new Keyframe(5, .85f), new Keyframe(6.5f, 1.2f), new Keyframe(9, 1.6f), new Keyframe(16, 1.6f), new Keyframe(18, 1.3f), new Keyframe(19.5f, .9f), new Keyframe(24, .8f));
    [Tooltip("発光色の補正（左から0〜24時）")]
    [SerializeField] private Gradient _tintByHour = DefaultTint();
    [Tooltip("背景を隠す濃さの倍率")]
    [SerializeField] private AnimationCurve _bodyByHour = new AnimationCurve(new Keyframe(0, .6f), new Keyframe(6, .8f), new Keyframe(9, 1), new Keyframe(16, 1), new Keyframe(19, .7f), new Keyframe(24, .6f));
    [Tooltip("ランプの点灯率")]
    [SerializeField] private AnimationCurve _lampByHour = new AnimationCurve(new Keyframe(0, 1), new Keyframe(5.5f, 1), new Keyframe(7, 0), new Keyframe(17, 0), new Keyframe(18.5f, 1), new Keyframe(24, 1));
    [Tooltip("連動させる照明")]
    [SerializeField] private LampLight[] _lampLights = Array.Empty<LampLight>();

    private int _frame = -1;
    private GoalLightingState _state;

    private static Gradient DefaultTint()
    {
        Color midnight = new Color(.75f, .85f, 1);
        Gradient gradient = new Gradient();
        gradient.SetKeys(new[]
        {
            new GradientColorKey(midnight, 0),
            new GradientColorKey(new Color(.8f, .85f, 1), 5f / 24),
            new GradientColorKey(new Color(1, .85f, .8f), 6.5f / 24),
            new GradientColorKey(Color.white, 9f / 24),
            new GradientColorKey(Color.white, 16f / 24),
            new GradientColorKey(new Color(1, .72f, .45f), 18f / 24),
            new GradientColorKey(new Color(.85f, .8f, 1), 19.5f / 24),
            new GradientColorKey(midnight, 1)
        }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
        return gradient;
    }

    private void OnValidate()
    {
        _frame = -1;
    }

    public GoalLightingState GetState()
    {
        SkyTransitionController sky = _sky != null || !Application.isPlaying ? _sky : SkyTransitionController.Active;
        // 空の遷移中は日付をまたいで24時を超えることがある。
        float hour = _useSky && sky != null ? Mathf.Repeat(sky.timeOfDay, 24f) : _previewHour;
        if (_frame != Time.frameCount || _state.Hour != hour)
        {
            _frame = Time.frameCount;
            _state.Hour = hour;
            _state.Intensity = _intensityByHour.Evaluate(hour);
            _state.Tint = _tintByHour.Evaluate(hour / 24f);
            _state.Body = _bodyByHour.Evaluate(hour);
            _state.LampAmount = Mathf.Clamp01(_lampByHour.Evaluate(hour));
        }
        return _state;
    }

    public void SetLampLights(Light[] lights, float maxIntensity)
    {
        _lampLights = new LampLight[lights.Length];
        for (int i = 0; i < lights.Length; i++)
        {
            _lampLights[i] = new LampLight { Light = lights[i], MaxIntensity = maxIntensity };
        }
    }

    private void LateUpdate()
    {
        float amount = GetState().LampAmount;
        foreach (LampLight lamp in _lampLights)
        {
            if (lamp != null && lamp.Light != null)
            {
                lamp.Light.intensity = lamp.MaxIntensity * amount;
                lamp.Light.enabled = amount >= .01f;
            }
        }
    }
}
