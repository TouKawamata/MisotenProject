using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 円の飾り（HudRingLayer）を重ねた組。組全体を「1本の見えない軸を持つ立体」として扱う。
/// 子の円は傾かず、この軸に沿って奥へ並び、軸まわりに回るだけ。
/// 軸は画面中央の奥にある1点（見ている人と画面のあいだ）の方を向く。フルフェイスのマスクの内側のように、
/// 画面の端にある UI ほど中央へ向かって大きく回り込む。そこから少しだけ傾けてゆっくり揺らす（ジャイロ）。
/// Rotate Parent が ON なら、付けた先の UI（BoostHUD など）ごと向きを変えるので、UI_ring・ゲージ・アイコンが立体の一番手前の面になる。
/// 左右反転（localScale.x がマイナス）のときは、左右の傾きも反転して左右対称にする。
/// 編集中（再生していないとき）も向きを変える（揺れなし）。変えた向きは保存しない（DrivenRectTransformTracker と HelmetHudSaveGuard）。
/// 慣性のずれ（再生中だけ）：メインカメラが動く・向きを変える・揺れると、一番奥の円は止めたまま、手前の円ほど大きく、
/// 動きと逆の向きへ少し遅れてずらす（ばねで追わせるので、止まると少し行き過ぎてから戻る）。一番手前の面（UI_ring・ゲージ・アイコン）が一番大きくずれる。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class HudRingStack : MonoBehaviour, IHelmetHudSaveRestorable
{
    [Header("軸の向き")]
    [Tooltip("ONなら、付けた先の UI（親）ごと向きを変える。OFFならこの組だけ向きを変える")]
    [SerializeField] private bool _rotateParent = true;

    [Tooltip("中央を向く強さ（1で下の Center Focus の点をまっすぐ向く、0で画面と平行）。HUD 専用カメラで描いていないときは画面と平行")]
    [SerializeField, Range(0f, 1f)] private float _facing = 1f;

    [Tooltip("向く先の点の奥行き。画面中央の線上で、カメラ（0）から UI の面（1）までの割合。\n0：カメラ（目）の方を向く（見た目はほぼ平ら）。大きいほど中央へ回り込む（マスクの内側に貼ったように丸く見える）")]
    [SerializeField, Range(0f, 0.9f)] private float _centerFocus = 0.5f;

    [Tooltip("カメラの方向から、軸をずらす角度（度）。x：上下に倒す、y：左右に倒す。0でまっすぐこちらを向く")]
    [SerializeField] private Vector2 _tiltOffset = Vector2.zero;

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

    [Header("慣性のずれ（再生中だけ）")]
    [Tooltip("ONなら、カメラの動き・揺れに合わせて、手前の円ほど大きく遅れてずらす")]
    [SerializeField] private bool _parallaxEnabled = true;

    [Tooltip("ONなら、一番手前の面（付けた先の UI のほかの子：UI_ring・ゲージ・アイコンなど）もずらす。一番大きくずれる")]
    [SerializeField] private bool _moveFrontFace = true;

    [Tooltip("カメラが横・縦へ動く速さ（m/秒）1 あたり、一番手前の面をずらす量（Canvas の px）")]
    [SerializeField, Min(0f)] private float _moveGain = 0.8f;

    [Tooltip("カメラの向きが変わる速さ（度/秒）1 あたり、一番手前の面をずらす量（Canvas の px）")]
    [SerializeField, Min(0f)] private float _turnGain = 0.15f;

    [Tooltip("上下のずれの強さ（左右に対する倍率。0で上下にはずらさない）")]
    [SerializeField, Range(0f, 2f)] private float _verticalScale = 0.6f;

    [Tooltip("一番手前の面がずれる最大の量（Canvas の px）。これに近づくほど伸びにくくなる")]
    [SerializeField, Min(0f)] private float _maxOffset = 30f;

    [Tooltip("ずれが追いつく速さ（1秒あたりの往復の回数）。小さいほど遅れる")]
    [SerializeField, Range(0.2f, 10f)] private float _springFrequency = 2.5f;

    [Tooltip("ずれの収まり方。1で行き過ぎずに止まる、小さいほど行き過ぎて揺れが残る")]
    [SerializeField, Range(0.05f, 1f)] private float _springDamping = 0.45f;

    [Tooltip("奥から手前へのずれの増え方。1で奥行きに比例、大きいほど手前の円に寄せてずれる")]
    [SerializeField, Range(0.3f, 3f)] private float _depthCurve = 1f;

    [Header("時間")]
    [Tooltip("ONならポーズ中（Time.timeScale = 0）も揺らす")]
    [SerializeField] private bool _useUnscaledTime = false;

    private Transform _rotated;
    private Canvas _canvas;
    private Quaternion _originalRotation;
    private float _time;
    private bool _paused;
    private DrivenRectTransformTracker _tracker;

    // 慣性のずれ
    private readonly List<Transform> _parallaxTargets = new List<Transform>();
    private readonly List<Vector2> _parallaxBase = new List<Vector2>();
    private readonly List<float> _parallaxWeight = new List<float>();
    private int _parallaxParentChildCount = -1;
    private Transform _cameraTransform;
    private Vector3 _previousCameraPosition;
    private Quaternion _previousCameraRotation;
    private Vector2 _offset;
    private Vector2 _offsetVelocity;

    // 1フレームでこれ以上カメラが動いたら、ワープ（リトライ・カメラの切り替え）とみなして無視する（m）
    private const float CameraJumpDistance = 30f;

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
        _paused = false;
        _canvas = GetComponentInParent<Canvas>();
        HelmetHudSaveGuard.Register(this);
    }

    private void OnTransformParentChanged()
    {
        _canvas = GetComponentInParent<Canvas>();
    }

    private void OnDisable()
    {
        HelmetHudSaveGuard.Unregister(this);
        RestoreRotation();
        RestoreParallax();
    }

    void IHelmetHudSaveRestorable.BeforeSave()
    {
        RestoreRotation();
        RestoreParallax();
        _paused = true;
    }

    void IHelmetHudSaveRestorable.AfterSave()
    {
        _paused = false;
        ApplyRotation();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying)
        {
            float deltaTime = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            _time += deltaTime * _speedScale;
        }
        ApplyRotation();
        UpdateParallax();
    }

    /// <summary>カメラの動きから、手前の円をずらす量を決めて当てる（再生中だけ）</summary>
    private void UpdateParallax()
    {
        if (!Application.isPlaying || !_parallaxEnabled || _paused)
        {
            RestoreParallax();
            return;
        }

        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
        {
            return;
        }

        Vector2 target = Vector2.zero;
        Camera mainCamera = Camera.main;
        if (mainCamera != null)
        {
            Transform cameraTransform = mainCamera.transform;
            if (_cameraTransform != cameraTransform)
            {
                _cameraTransform = cameraTransform;
                _previousCameraPosition = cameraTransform.position;
                _previousCameraRotation = cameraTransform.rotation;
            }

            Vector3 move = cameraTransform.position - _previousCameraPosition;
            if (move.sqrMagnitude < CameraJumpDistance * CameraJumpDistance)
            {
                // カメラから見た横・縦の動き（m/秒）
                Vector3 localVelocity = Quaternion.Inverse(cameraTransform.rotation) * move / deltaTime;

                // 向きの変わり方（度/秒）。y：右へ向く、x：下へ向く
                Vector3 turn = (Quaternion.Inverse(_previousCameraRotation) * cameraTransform.rotation).eulerAngles;
                float yawRate = Mathf.DeltaAngle(0f, turn.y) / deltaTime;
                float pitchRate = Mathf.DeltaAngle(0f, turn.x) / deltaTime;

                // 右・上へ動いた（向いた）ら、円は左・下へ置いていかれる
                Vector2 motion = new Vector2(
                    localVelocity.x * _moveGain + yawRate * _turnGain,
                    (localVelocity.y * _moveGain - pitchRate * _turnGain) * _verticalScale);
                target = SoftClamp(-motion, _maxOffset);
            }

            _previousCameraPosition = cameraTransform.position;
            _previousCameraRotation = cameraTransform.rotation;
        }

        // ばね（行き過ぎてから戻る）。フレームが長いときは分けて計算する
        int steps = Mathf.Clamp(Mathf.CeilToInt(deltaTime * 120f), 1, 8);
        float step = deltaTime / steps;
        float omega = Mathf.PI * 2f * _springFrequency;
        for (int i = 0; i < steps; i++)
        {
            Vector2 acceleration = omega * omega * (target - _offset) - 2f * _springDamping * omega * _offsetVelocity;
            _offsetVelocity += acceleration * step;
            _offset += _offsetVelocity * step;
        }

        ApplyParallax();
    }

    /// <summary>大きさが limit に近づくほど伸びにくくする（limit を超えない）</summary>
    private static Vector2 SoftClamp(Vector2 value, float limit)
    {
        float length = value.magnitude;
        if (limit <= 0f || length < 1e-5f)
        {
            return limit <= 0f ? Vector2.zero : value;
        }
        return value * (limit * (float)System.Math.Tanh(length / limit) / length);
    }

    /// <summary>ずらす量を、奥行きに合わせて円と手前の面に当てる</summary>
    private void ApplyParallax()
    {
        Transform face = _moveFrontFace ? transform.parent : null;
        int childCount = face != null ? face.childCount : 0;
        if (_parallaxTargets.Count == 0 || childCount != _parallaxParentChildCount)
        {
            RestoreParallax();
            CollectParallaxTargets(face);
            _parallaxParentChildCount = childCount;
        }

        Canvas root = _canvas != null ? _canvas.rootCanvas : null;
        Transform canvasTransform = root != null ? root.transform : transform;
        Vector3 worldOffset = canvasTransform.TransformVector(new Vector3(_offset.x, _offset.y, 0f));

        for (int i = 0; i < _parallaxTargets.Count; i++)
        {
            Transform target = _parallaxTargets[i];
            if (target == null || target.parent == null)
            {
                continue;
            }
            // 画面の上で同じ向きにずれるよう、親の向き・左右反転を打ち消して、面に沿った量に直す
            Vector3 local = target.parent.InverseTransformVector(worldOffset * _parallaxWeight[i]);
            Vector3 position = target.localPosition;
            position.x = _parallaxBase[i].x + local.x;
            position.y = _parallaxBase[i].y + local.y;
            target.localPosition = position;
        }
    }

    /// <summary>ずらすもの（子の円と、手前の面）と、それぞれのずれの割合（一番奥 0 ～ 手前の面 1）を集める</summary>
    private void CollectParallaxTargets(Transform face)
    {
        HudRingLayer[] layers = GetComponentsInChildren<HudRingLayer>(true);
        float maxDepth = 0f;
        for (int i = 0; i < layers.Length; i++)
        {
            maxDepth = Mathf.Max(maxDepth, layers[i].Depth);
        }

        for (int i = 0; i < layers.Length; i++)
        {
            float ratio = maxDepth > 0f ? 1f - Mathf.Clamp01(layers[i].Depth / maxDepth) : 1f;
            AddParallaxTarget(layers[i].transform, Mathf.Pow(ratio, _depthCurve));
        }

        if (face != null)
        {
            for (int i = 0; i < face.childCount; i++)
            {
                Transform child = face.GetChild(i);
                if (child != transform)
                {
                    AddParallaxTarget(child, 1f);
                }
            }
        }
    }

    private void AddParallaxTarget(Transform target, float weight)
    {
        _parallaxTargets.Add(target);
        _parallaxBase.Add(target.localPosition);
        _parallaxWeight.Add(weight);
    }

    /// <summary>ずらした位置を元に戻す</summary>
    private void RestoreParallax()
    {
        for (int i = 0; i < _parallaxTargets.Count; i++)
        {
            Transform target = _parallaxTargets[i];
            if (target == null)
            {
                continue;
            }
            Vector3 position = target.localPosition;
            position.x = _parallaxBase[i].x;
            position.y = _parallaxBase[i].y;
            target.localPosition = position;
        }
        _parallaxTargets.Clear();
        _parallaxBase.Clear();
        _parallaxWeight.Clear();
        _parallaxParentChildCount = -1;
    }

    /// <summary>軸（付けた先の UI）の向きを決める</summary>
    private void ApplyRotation()
    {
        if (_paused)
        {
            return;
        }

        Transform target = _rotateParent && transform.parent != null ? transform.parent : transform;
        if (_rotated != target)
        {
            RestoreRotation();
            _rotated = target;
            _originalRotation = target.localRotation;

            // 向きは毎フレーム決めるので、保存・Prefab の変更として扱わない（Inspector では灰色になる）
            if (target is RectTransform rect)
            {
                _tracker.Add(this, rect, DrivenTransformProperties.Rotation);
            }
        }

        // 画面と平行な向き（付けた先の親の向き）
        Transform reference = target.parent;
        Quaternion flat = reference != null ? reference.rotation : Quaternion.identity;
        Vector3 up = reference != null ? reference.up : Vector3.up;

        // 画面中央の奥の点の方を向く向き（UI の正面は -Z 側なので、Z をその点から遠ざかる向きにそろえる）
        Quaternion facing = flat;
        Camera viewer = FindViewerCamera();
        if (viewer != null)
        {
            Transform eye = viewer.transform;
            float depth = Vector3.Dot(target.position - eye.position, eye.forward);
            Vector3 focus = eye.position + eye.forward * (depth * _centerFocus);
            Vector3 away = target.position - focus;
            if (away.sqrMagnitude > 1e-8f)
            {
                facing = Quaternion.Slerp(flat, Quaternion.LookRotation(away.normalized, up), _facing);
            }
        }

        // 左右反転しているときは、左右の傾きを反転する
        float side = transform.localScale.x < 0f ? -1f : 1f;
        // 編集中は揺らさない（Tilt Offset だけ）
        float wobble = Application.isPlaying ? 1f : 0f;
        float phase = _time * _wobbleSpeed * Mathf.PI * 2f;
        float tiltX = (_tiltOffset.x + _wobbleAmplitude.x * wobble * Mathf.Sin(phase)) * _gyroStrength;
        // y は周期を少しずらして、8の字のような揺れにする
        float tiltY = (_tiltOffset.y + _wobbleAmplitude.y * wobble * Mathf.Sin(phase * 1.37f + Mathf.PI * 0.5f)) * _gyroStrength * side;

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
        _tracker.Clear();
        if (_rotated != null)
        {
            _rotated.localRotation = _originalRotation;
            _rotated = null;
        }
    }
}
