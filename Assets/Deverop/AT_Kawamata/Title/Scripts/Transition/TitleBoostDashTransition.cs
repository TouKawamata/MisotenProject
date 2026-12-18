using System.Collections;
using UnityEngine;

// 視野を広げながら加速し、白い閃光から暗転する。
public sealed class TitleBoostDashTransition : TitleTransitionEffect
{
    private static readonly int CenterId = Shader.PropertyToID("_Center");
    private static readonly int LineColor1Id = Shader.PropertyToID("_LineColor1");
    private static readonly int LineColor2Id = Shader.PropertyToID("_LineColor2");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");

    [Header("視野を広げながら加速し、白い閃光から暗転する。")]
    [Tooltip("全画面に重ねる演出用シェーダー")]
    [SerializeField] private Shader _shader;

    [Tooltip("前進するカメラ。空欄ならメインカメラ")]
    [SerializeField] private Camera _camera;

    [Tooltip("閃光が始まるまでの秒数")]
    [SerializeField, Min(0f)] private float _dashSeconds = 1.03f;

    [Tooltip("閃光が白くなり切るまでの前進距離（m）")]
    [SerializeField, Min(0f)] private float _dashDistance = 18f;

    [Tooltip("前進後の垂直視野角（度）")]
    [SerializeField, Range(1f, 179f)] private float _fovTo = 100f;

    [Tooltip("放射の中心（画面左下が0、右上が1）")]
    [SerializeField] private Vector2 _center = new Vector2(0.5f, 0.5f);

    [Tooltip("光の線の色1")]
    [SerializeField] private Color _lineColor1 = Color.white;

    [Tooltip("光の線の色2")]
    [SerializeField] private Color _lineColor2 = new Color(0.4f, 0.8f, 1f);

    [Tooltip("線の明るさ")]
    [SerializeField, Min(0f)] private float _intensity = 1.5f;

    [Tooltip("白く飛ばす秒数")]
    [SerializeField, Min(0f)] private float _flashSeconds = 0.15f;

    [Tooltip("白から黒にする秒数")]
    [SerializeField, Min(0f)] private float _blackSeconds = 0.12f;

    [Tooltip("画面の描画順と読み込み後の明け方")]
    [SerializeField] private TitleTransitionOverlay.Settings _overlay = new TitleTransitionOverlay.Settings();

    public override float Duration => _dashSeconds + _flashSeconds + _blackSeconds;

    public override IEnumerator Play()
    {
        var overlay = _overlay.Create(_shader, this);
        var material = overlay.Material;
        if (material == null)
        {
            yield return overlay.Close(Duration);
            yield break;
        }

        var view = _camera != null ? _camera : Camera.main;
        Vector3 start = view != null ? view.transform.position : Vector3.zero;
        Vector3 forward = view != null ? view.transform.forward : Vector3.forward;
        float fov = view != null ? view.fieldOfView : _fovTo;
        float travel = _dashSeconds + _flashSeconds;

        overlay.AddEffect();
        var flash = overlay.AddImage("Flash");
        flash.color = Color.clear;
        material.SetVector(CenterId, new Vector4(_center.x, _center.y, 0f, 0f));
        material.SetColor(LineColor1Id, _lineColor1);
        material.SetColor(LineColor2Id, _lineColor2);
        material.SetFloat(IntensityId, _intensity);

        yield return overlay.Close(Duration, time =>
        {
            float t = travel > 0f ? Mathf.Clamp01(time / travel) : 1f;
            if (view != null)
            {
                view.transform.position = start + forward * (_dashDistance * t * t);
                view.fieldOfView = Mathf.SmoothStep(fov, _fovTo, t);
            }

            material.SetFloat(ProgressId, TitleTransitionOverlay.Progress(time, _dashSeconds));
            flash.color = new Color(1f, 1f, 1f, TitleTransitionOverlay.Progress(time - _dashSeconds, _flashSeconds));
            overlay.SetBlack(TitleTransitionOverlay.Progress(time - travel, _blackSeconds));
        });
    }
}
