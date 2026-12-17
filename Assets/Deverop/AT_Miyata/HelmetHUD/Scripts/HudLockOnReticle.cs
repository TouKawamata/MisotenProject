using System;
using TMPro;
using UnityEngine;

/// <summary>
/// ロックオンの照準（ジャマー弾が飛んでいく相手に出す、四角い照準）。HudTargetTracker が作って、毎フレーム Tick を呼ぶ。
/// 形：四隅のカギ括弧・内側の細い四角・四辺の短い線・真ん中の点・LOCK（RING）の文字・距離。
/// 相手が前にいて画面の外のときは、画面の端に相手の方向を指す三角と距離を出す。
/// 動き：ロックしたとき（2倍・45度から縮んで決まり、一度白く光る）、相手が変わったとき（滑って移り、移った先でロックの動き）、
/// 弾を構えている間（赤で速く点滅、四隅が内側へ寄る）、相手がいなくなったとき（広がりながら消える）、内側の四角の呼吸。
/// </summary>
public class HudLockOnReticle : MonoBehaviour
{
    /// <summary>見た目の値（HudTargetTracker の Inspector で変える）</summary>
    [Serializable]
    public class Style
    {
        [Tooltip("照準で囲う大きさ（m）。敵がこの大きさに見える四角になる（Player の本体は直径約2.8m）")]
        [Min(0.1f)] public float WorldSize = 3.5f;
        [Tooltip("照準の1辺の、一番小さい大きさ・一番大きい大きさ（px、1920x1080基準）。遠いとき・すぐ近くのとき")]
        [Min(8f)] public float MinSize = 48f;
        [Min(8f)] public float MaxSize = 320f;
        [Tooltip("ふだんの色")]
        public Color Color = new Color(1f, 0.62f, 0.1f, 1f);
        [Tooltip("弾を構えている間の色")]
        public Color FiringColor = new Color(1f, 0.2f, 0.15f, 1f);
        [Tooltip("四隅のカギ括弧の太さ（px）")]
        [Min(0.5f)] public float CornerThickness = 3f;
        [Tooltip("内側の四角の大きさ（照準の1辺に対する割合）")]
        [Range(0.1f, 1f)] public float InnerScale = 0.42f;
        [Tooltip("内側の四角の濃さ")]
        [Range(0f, 1f)] public float InnerAlpha = 0.5f;
        [Tooltip("四辺の短い線を置く四角の大きさ（照準の1辺に対する割合）")]
        [Range(0.1f, 1f)] public float TickScale = 0.78f;
        [Tooltip("四辺の短い線の長さ（px）")]
        [Min(0f)] public float TickLength = 8f;
        [Tooltip("真ん中の点の大きさ（px）")]
        [Min(0f)] public float DotSize = 4f;
        [Tooltip("にじみの幅（px）と濃さ")]
        [Min(0f)] public float GlowWidth = 3f;
        [Range(0f, 1f)] public float GlowAlpha = 0.25f;
        [Tooltip("文字（LOCK・距離）の大きさ")]
        [Min(1f)] public float FontSize = 18f;

        [Header("動き")]
        [Tooltip("ロックしたとき、縮んで決まるまでの秒数")]
        [Min(0.01f)] public float AcquireDuration = 0.2f;
        [Tooltip("ロックしたとき、最初の大きさの倍率と傾き（度）")]
        [Min(1f)] public float AcquireStartScale = 2f;
        public float AcquireStartAngle = 45f;
        [Tooltip("決まった瞬間に白く光る時間（秒）")]
        [Min(0.01f)] public float FlashDuration = 0.15f;
        [Tooltip("相手が変わったとき、照準が滑って移る秒数")]
        [Min(0.01f)] public float SwitchDuration = 0.15f;
        [Tooltip("相手がいなくなったとき、消えるまでの秒数と、そのときに広がる倍率")]
        [Min(0.01f)] public float LostDuration = 0.15f;
        [Min(1f)] public float LostScale = 1.6f;
        [Tooltip("内側の四角の呼吸（大きさの揺れの割合と、1秒の回数）")]
        [Range(0f, 0.3f)] public float BreathAmount = 0.04f;
        [Min(0f)] public float BreathFrequency = 1f;
        [Tooltip("弾を構えている間の点滅（1秒の回数と、一番薄いときの濃さ）")]
        [Min(0f)] public float FiringBlinkFrequency = 6f;
        [Range(0f, 1f)] public float FiringBlinkMinAlpha = 0.35f;
        [Tooltip("弾を構えている間の四隅の大きさの倍率（内側へ寄る）")]
        [Range(0.5f, 1f)] public float FiringCornerScale = 0.85f;

        [Header("画面の外のとき（端の三角）")]
        [Tooltip("三角の大きさ（px）")]
        [Min(4f)] public float ArrowSize = 26f;
    }

    /// <summary>このフレームの相手の様子（HudTargetTracker が計算して渡す）</summary>
    public struct Frame
    {
        /// <summary>出す相手がいるか（前にいて、距離の内側）</summary>
        public bool HasTarget;
        /// <summary>相手を見分けるもの（変わったら「相手が変わった」とみなす）</summary>
        public object Key;
        /// <summary>画面の中か（外なら端の三角を出す）</summary>
        public bool OnScreen;
        /// <summary>画面の中の位置（照準の親の中の位置）</summary>
        public Vector2 Position;
        /// <summary>端の三角の位置と、指す向き（度。0 で右）</summary>
        public Vector2 ArrowPosition;
        public float ArrowAngle;
        /// <summary>自分からの距離（m）</summary>
        public float Distance;
        /// <summary>距離による濃さ（0～1）</summary>
        public float Alpha;
        /// <summary>照準の1辺（px）</summary>
        public float Size;
        /// <summary>リングを狙っているか（文字が RING になる）</summary>
        public bool IsRing;
        /// <summary>弾を構えているか</summary>
        public bool IsFiring;
    }

    private Style _style;

    private RectTransform _reticleRoot;
    private CanvasGroup _reticleGroup;
    private HudSquareReticle _corners;
    private HudSquareReticle _inner;
    private HudSquareReticle _ticks;
    private HudSquareReticle _dot;
    private TextMeshProUGUI _label;
    private TextMeshProUGUI _distanceText;

    private RectTransform _arrowRoot;
    private CanvasGroup _arrowGroup;
    private RectTransform _arrowTriangleRect;
    private HudSquareReticle _arrowTriangle;
    private TextMeshProUGUI _arrowDistanceText;

    private object _key;
    private bool _shown;
    private bool _wasOnScreen;
    private float _visibility;      // 0～1。いなくなったときに下がる
    private float _acquireT = 1f;   // 0～1。ロックの動きの進み
    private bool _acquireAfterSwitch;
    private float _flash;           // 1～0。白く光る
    private float _switchT = 1f;    // 0～1。相手が変わったときの滑り
    private Vector2 _switchFrom;
    private Vector2 _shownPosition;
    private float _firingBlend;     // 0～1。構えている間の色・寄り
    private float _breathTime;
    private float _blinkTime;
    private int _shownDistance = -1;
    private bool _shownIsRing;
    private float _shownSize = -1f;
    private float _appliedSize = -1f;
    private float _switchFromSize;
    private float _lastAlpha = 1f;

    /// <summary>照準を作る。parent は画面いっぱいの RectTransform（HudTargetTracker）</summary>
    public static HudLockOnReticle Create(RectTransform parent, Style style, TMP_FontAsset font)
    {
        GameObject root = HudTargetTracker.CreateUiObject("LockOn", parent);
        HudLockOnReticle reticle = root.AddComponent<HudLockOnReticle>();
        reticle.Build(style, font);
        return reticle;
    }

    private void Build(Style style, TMP_FontAsset font)
    {
        _style = style;
        RectTransform root = (RectTransform)transform;

        // 照準
        _reticleRoot = HudTargetTracker.CreateUiObject("Reticle", root).GetComponent<RectTransform>();
        _reticleGroup = _reticleRoot.gameObject.AddComponent<CanvasGroup>();
        _reticleGroup.blocksRaycasts = false;
        _reticleGroup.interactable = false;
        _inner = CreatePart("Inner", _reticleRoot, HudSquareReticle.EShape.Outline);
        _ticks = CreatePart("Ticks", _reticleRoot, HudSquareReticle.EShape.SideTicks);
        _dot = CreatePart("Dot", _reticleRoot, HudSquareReticle.EShape.Dot);
        _corners = CreatePart("Corners", _reticleRoot, HudSquareReticle.EShape.Corners);
        _label = CreateText("Label", _reticleRoot, font, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f));
        _distanceText = CreateText("Distance", _reticleRoot, font, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));

        // 画面の外のときの三角
        _arrowRoot = HudTargetTracker.CreateUiObject("Arrow", root).GetComponent<RectTransform>();
        _arrowGroup = _arrowRoot.gameObject.AddComponent<CanvasGroup>();
        _arrowGroup.blocksRaycasts = false;
        _arrowGroup.interactable = false;
        _arrowTriangle = CreatePart("Triangle", _arrowRoot, HudSquareReticle.EShape.Triangle);
        _arrowTriangleRect = _arrowTriangle.rectTransform;
        _arrowDistanceText = CreateText("Distance", _arrowRoot, font, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));

        ApplyStyle();
        SetVisible(false, false);
    }

    /// <summary>Style の値（大きさ・太さなど）を部品に写す。Inspector で変えたときにも呼ぶ</summary>
    public void ApplyStyle()
    {
        Style s = _style;
        _corners.Thickness = s.CornerThickness;
        _corners.SetGlow(s.GlowWidth, s.GlowAlpha);

        _inner.Thickness = 1f;
        _inner.SetGlow(s.GlowWidth * 0.5f, s.GlowAlpha);

        _ticks.Thickness = 2f;
        _ticks.TickLength = s.TickLength;
        _ticks.SetGlow(s.GlowWidth * 0.5f, s.GlowAlpha);

        _dot.rectTransform.sizeDelta = new Vector2(s.DotSize, s.DotSize);
        _dot.SetGlow(s.GlowWidth * 0.5f, s.GlowAlpha);

        _label.fontSize = s.FontSize;
        _distanceText.fontSize = s.FontSize;

        _arrowTriangleRect.sizeDelta = new Vector2(s.ArrowSize, s.ArrowSize);
        _arrowTriangle.SetGlow(s.GlowWidth, s.GlowAlpha);
        _arrowDistanceText.fontSize = s.FontSize;

        _appliedSize = -1f;
        ApplySize(_shownSize > 0f ? _shownSize : s.MinSize);
    }

    /// <summary>照準の大きさ（1辺 px）に合わせて、部品の大きさと文字の位置を決める。線の太さ・文字の大きさは変えない</summary>
    private void ApplySize(float size)
    {
        if (Mathf.Abs(size - _appliedSize) < 0.5f)
        {
            return;
        }
        _appliedSize = size;
        Style s = _style;
        _corners.rectTransform.sizeDelta = new Vector2(size, size);
        float inner = size * s.InnerScale;
        _inner.rectTransform.sizeDelta = new Vector2(inner, inner);
        float tick = size * s.TickScale;
        _ticks.rectTransform.sizeDelta = new Vector2(tick, tick);
        float half = size * 0.5f;
        _label.rectTransform.anchoredPosition = new Vector2(-half, half + 4f);
        _distanceText.rectTransform.anchoredPosition = new Vector2(half, -half - 4f);
    }

    public void Tick(in Frame frame, float deltaTime)
    {
        Style s = _style;

        if (frame.HasTarget)
        {
            if (!_shown || _key == null)
            {
                // 新しくロックした
                _key = frame.Key;
                _shownPosition = frame.Position;
                _shownSize = frame.Size;
                _switchT = 1f;
                StartAcquire();
            }
            else if (!ReferenceEquals(frame.Key, _key))
            {
                // 相手が変わった：前の位置から滑って移り、移った先でロックの動き
                _key = frame.Key;
                _switchFrom = _shownPosition;
                _switchFromSize = _shownSize;
                _switchT = 0f;
                _acquireAfterSwitch = true;
            }
            else if (frame.OnScreen && !_wasOnScreen)
            {
                // 端の三角から画面の中に入った
                _shownPosition = frame.Position;
                _switchT = 1f;
                StartAcquire();
            }

            _shown = true;
            _visibility = 1f;
            _wasOnScreen = frame.OnScreen;
        }
        else if (_shown)
        {
            // いなくなった：広がりながら消える
            _visibility = Mathf.MoveTowards(_visibility, 0f, deltaTime / s.LostDuration);
            if (_visibility <= 0f)
            {
                _shown = false;
                _key = null;
            }
        }

        if (!_shown)
        {
            SetVisible(false, false);
            return;
        }

        // 時間を進める
        if (_switchT < 1f)
        {
            _switchT = Mathf.MoveTowards(_switchT, 1f, deltaTime / s.SwitchDuration);
            if (_switchT >= 1f && _acquireAfterSwitch)
            {
                StartAcquire();
            }
        }
        if (_acquireT < 1f && !_acquireAfterSwitch)
        {
            _acquireT = Mathf.MoveTowards(_acquireT, 1f, deltaTime / s.AcquireDuration);
            if (_acquireT >= 1f)
            {
                _flash = 1f;
            }
        }
        else
        {
            _flash = Mathf.MoveTowards(_flash, 0f, deltaTime / s.FlashDuration);
        }
        _firingBlend = Mathf.MoveTowards(_firingBlend, frame.HasTarget && frame.IsFiring ? 1f : 0f, deltaTime / 0.08f);
        _breathTime += deltaTime;
        _blinkTime = _firingBlend > 0f ? _blinkTime + deltaTime : 0f;

        // 位置（いなくなる途中は最後の位置のまま）
        if (frame.HasTarget)
        {
            float slide = 1f - (1f - _switchT) * (1f - _switchT);
            _shownPosition = _switchT < 1f ? Vector2.LerpUnclamped(_switchFrom, frame.Position, slide) : frame.Position;
            _shownSize = _switchT < 1f ? Mathf.LerpUnclamped(_switchFromSize, frame.Size, slide) : frame.Size;
        }

        bool onScreen = !frame.HasTarget ? _wasOnScreen : frame.OnScreen;
        bool showArrow = !onScreen && _switchT >= 1f;
        SetVisible(!showArrow, showArrow);

        // 色：ふだん → 構えている間の色、決まった瞬間は白に寄せる
        Color baseColor = Color.Lerp(s.Color, s.FiringColor, _firingBlend);
        baseColor = Color.Lerp(baseColor, Color.white, _flash * 0.8f);

        float blink = 1f;
        if (_firingBlend > 0f && s.FiringBlinkFrequency > 0f)
        {
            float wave = 0.5f + 0.5f * Mathf.Cos(_blinkTime * s.FiringBlinkFrequency * Mathf.PI * 2f);
            blink = Mathf.Lerp(1f, Mathf.Lerp(s.FiringBlinkMinAlpha, 1f, wave), _firingBlend);
        }
        float alpha = (frame.HasTarget ? frame.Alpha : _lastAlpha) * _visibility * blink;
        if (frame.HasTarget)
        {
            _lastAlpha = frame.Alpha;
        }

        if (showArrow)
        {
            UpdateArrow(frame, baseColor, alpha);
        }
        else
        {
            UpdateReticle(frame, baseColor, alpha);
        }
    }

    private void UpdateReticle(in Frame frame, Color baseColor, float alpha)
    {
        Style s = _style;
        _reticleRoot.anchoredPosition = _shownPosition;
        ApplySize(_shownSize);
        _reticleGroup.alpha = alpha;

        // ロックの動き：大きく傾いた形から縮んで決まる（ease-out）。相手が変わって滑っている間は決まった形のまま
        float acquire = _acquireAfterSwitch ? 1f : 1f - Mathf.Pow(1f - _acquireT, 3f);
        float cornerScale = Mathf.Lerp(s.AcquireStartScale, 1f, acquire);
        cornerScale *= Mathf.Lerp(1f, s.FiringCornerScale, _firingBlend);
        cornerScale *= Mathf.Lerp(s.LostScale, 1f, _visibility);
        float cornerAngle = Mathf.Lerp(s.AcquireStartAngle, 0f, acquire);
        float partsAlpha = Mathf.Clamp01(acquire * 2f);

        _corners.rectTransform.localScale = Vector3.one * cornerScale;
        _corners.rectTransform.localRotation = Quaternion.Euler(0f, 0f, cornerAngle);
        _corners.color = WithAlpha(baseColor, Mathf.Max(0.3f, partsAlpha));

        float breath = 1f + s.BreathAmount * Mathf.Sin(_breathTime * s.BreathFrequency * Mathf.PI * 2f);
        _inner.rectTransform.localScale = Vector3.one * breath;
        _inner.color = WithAlpha(baseColor, s.InnerAlpha * partsAlpha);
        _ticks.color = WithAlpha(baseColor, partsAlpha);
        _dot.color = WithAlpha(baseColor, partsAlpha);

        if (frame.HasTarget)
        {
            _shownIsRing = frame.IsRing;
        }
        string label = _shownIsRing ? "RING" : "LOCK";
        if (_label.text != label)
        {
            _label.text = label;
        }
        _label.color = WithAlpha(baseColor, partsAlpha);
        SetDistanceText(_distanceText, frame);
        _distanceText.color = WithAlpha(baseColor, partsAlpha);
    }

    private void UpdateArrow(in Frame frame, Color baseColor, float alpha)
    {
        Style s = _style;
        if (frame.HasTarget)
        {
            _arrowRoot.anchoredPosition = frame.ArrowPosition;
            _arrowTriangleRect.localRotation = Quaternion.Euler(0f, 0f, frame.ArrowAngle);
            // 距離の文字は、三角から画面の中央側に置く
            float rad = frame.ArrowAngle * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            _arrowDistanceText.rectTransform.anchoredPosition = -direction * (s.ArrowSize + s.FontSize * 1.2f);
        }
        _arrowGroup.alpha = alpha;
        _arrowTriangle.color = baseColor;
        SetDistanceText(_arrowDistanceText, frame);
        _arrowDistanceText.color = baseColor;
    }

    private void SetDistanceText(TextMeshProUGUI text, in Frame frame)
    {
        if (!frame.HasTarget)
        {
            return;
        }
        int meters = Mathf.RoundToInt(frame.Distance);
        if (meters != _shownDistance || string.IsNullOrEmpty(text.text))
        {
            _shownDistance = meters;
            string value = meters + "m";
            _distanceText.text = value;
            _arrowDistanceText.text = value;
        }
    }

    private void StartAcquire()
    {
        _acquireT = 0f;
        _acquireAfterSwitch = false;
        _flash = 0f;
    }

    private void SetVisible(bool reticle, bool arrow)
    {
        if (_reticleRoot.gameObject.activeSelf != reticle)
        {
            _reticleRoot.gameObject.SetActive(reticle);
        }
        if (_arrowRoot.gameObject.activeSelf != arrow)
        {
            _arrowRoot.gameObject.SetActive(arrow);
        }
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }

    private static HudSquareReticle CreatePart(string name, RectTransform parent, HudSquareReticle.EShape shape)
    {
        HudSquareReticle part = HudTargetTracker.CreateUiObject(name, parent).AddComponent<HudSquareReticle>();
        part.Shape = shape;
        part.raycastTarget = false;
        return part;
    }

    /// <summary>文字を作る。pivot の点を、anchoredPosition で決めた位置に合わせる</summary>
    private static TextMeshProUGUI CreateText(string name, RectTransform parent, TMP_FontAsset font, TextAlignmentOptions alignment, Vector2 pivot)
    {
        TextMeshProUGUI text = HudTargetTracker.CreateUiObject(name, parent).AddComponent<TextMeshProUGUI>();
        if (font != null)
        {
            text.font = font;
        }
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.rectTransform.pivot = pivot;
        text.rectTransform.sizeDelta = new Vector2(120f, 30f);
        return text;
    }
}
