using UnityEngine;

/// <summary>
/// 円の飾り（HudRingLayer）を重ねた組。組全体を「1本の見えない軸を持つ立体」として扱う。
/// 子の円は傾かず、この軸に沿って奥へ並び、軸まわりに回るだけ。
/// 軸は見ている人（HUD 専用カメラ）の方を向き、そこから少しだけ傾けてゆっくり揺らす（ジャイロ）。
/// Rotate Parent が ON なら、付けた先の UI（BoostHUD など）ごと向きを変えるので、UI_ring・ゲージ・アイコンが立体の一番手前の面になる。
/// 左右反転（localScale.x がマイナス）のときは、左右の傾きも反転して左右対称にする。
/// </summary>
[DisallowMultipleComponent]
public class HudRingStack : MonoBehaviour
{
    [Header("軸の向き")]
    [Tooltip("ONなら、付けた先の UI（親）ごと向きを変える。OFFならこの組だけ向きを変える")]
    [SerializeField] private bool _rotateParent = true;

    [Tooltip("見ている人の方を向く強さ（1でカメラの方をまっすぐ向く、0で画面と平行）。HUD 専用カメラで描いていないときは画面と平行")]
    [SerializeField, Range(0f, 1f)] private float _facing = 1f;

    [Tooltip("カメラの方向から、軸をずらす角度（度）。x：上下に倒す、y：左右に倒す。0でまっすぐこちらを向く")]
    [SerializeField] private Vector2 _tiltOffset = new Vector2(-8f, 14f);

    [Tooltip("軸の揺れ幅（度）。x・y を少しずれた周期で揺らす")]
    [SerializeField] private Vector2 _wobbleAmplitude = new Vector2(3f, 4f);

    [Tooltip("軸の揺れの速さ（1秒あたりの往復の回数）")]
    [SerializeField, Range(0f, 2f)] private float _wobbleSpeed = 0.06f;

    [Header("全体の倍率（確認用）")]
    [Tooltip("軸の傾き・揺れの強さの倍率（0でカメラの方をまっすぐ向くだけ）")]
    [SerializeField, Range(0f, 2f)] private float _gyroStrength = 1f;

    [Tooltip("子の円の奥行きの倍率（0で同じ面に並ぶ）")]
    [SerializeField, Range(0f, 3f)] private float _depthScale = 1f;

    [Tooltip("子の円の回転・明滅と、軸の揺れの速さの倍率（0で止まる）")]
    [SerializeField, Range(0f, 3f)] private float _speedScale = 1f;

    [Header("時間")]
    [Tooltip("ONならポーズ中（Time.timeScale = 0）も揺らす")]
    [SerializeField] private bool _useUnscaledTime = false;

    private Transform _rotated;
    private Canvas _canvas;
    private Quaternion _originalRotation;
    private float _time;

    /// <summary>傾き・揺れの強さの倍率</summary>
    public float GyroStrength
    {
        get => _gyroStrength;
        set => _gyroStrength = Mathf.Max(0f, value);
    }

    /// <summary>奥行きの倍率</summary>
    public float DepthScale
    {
        get => _depthScale;
        set => _depthScale = Mathf.Max(0f, value);
    }

    /// <summary>回転・揺れ・明滅の速さの倍率</summary>
    public float SpeedScale
    {
        get => _speedScale;
        set => _speedScale = Mathf.Max(0f, value);
    }

    private void OnEnable()
    {
        _rotated = null;
        _canvas = GetComponentInParent<Canvas>();
    }

    private void OnTransformParentChanged()
    {
        _canvas = GetComponentInParent<Canvas>();
    }

    private void OnDisable()
    {
        RestoreRotation();
    }

    private void LateUpdate()
    {
        Transform target = _rotateParent && transform.parent != null ? transform.parent : transform;
        if (_rotated != target)
        {
            RestoreRotation();
            _rotated = target;
            _originalRotation = target.localRotation;
        }

        float deltaTime = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        _time += deltaTime * _speedScale;

        // 画面と平行な向き（付けた先の親の向き）
        Transform reference = target.parent;
        Quaternion flat = reference != null ? reference.rotation : Quaternion.identity;
        Vector3 up = reference != null ? reference.up : Vector3.up;

        // カメラの方を向く向き（UI の正面は -Z 側なので、Z をカメラから遠ざかる向きにそろえる）
        Quaternion facing = flat;
        Camera viewer = FindViewerCamera();
        if (viewer != null)
        {
            Vector3 away = target.position - viewer.transform.position;
            if (away.sqrMagnitude > 1e-8f)
            {
                facing = Quaternion.Slerp(flat, Quaternion.LookRotation(away.normalized, up), _facing);
            }
        }

        // 左右反転しているときは、左右の傾きを反転する
        float side = transform.localScale.x < 0f ? -1f : 1f;
        float phase = _time * _wobbleSpeed * Mathf.PI * 2f;
        float tiltX = (_tiltOffset.x + _wobbleAmplitude.x * Mathf.Sin(phase)) * _gyroStrength;
        // y は周期を少しずらして、8の字のような揺れにする
        float tiltY = (_tiltOffset.y + _wobbleAmplitude.y * Mathf.Sin(phase * 1.37f + Mathf.PI * 0.5f)) * _gyroStrength * side;

        target.rotation = facing * Quaternion.Euler(tiltX, tiltY, 0f);
    }

    /// <summary>この UI を描いているカメラ（Screen Space - Camera のときだけ。Overlay なら null）</summary>
    private Camera FindViewerCamera()
    {
        if (_canvas == null)
        {
            return null;
        }
        Canvas root = _canvas.rootCanvas;
        if (root.renderMode != RenderMode.ScreenSpaceCamera)
        {
            return null;
        }
        return root.worldCamera;
    }

    private void RestoreRotation()
    {
        if (_rotated != null)
        {
            _rotated.localRotation = _originalRotation;
            _rotated = null;
        }
    }
}
