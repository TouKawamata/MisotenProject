using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// ヘルメットHUDの起動アニメ。HelmetHUD の Prefab の一番上（HelmetHudRig と同じ GameObject）に付ける。再生中だけ動く。
/// ・スタートの演出（三人称）のあいだは HUD を隠しておき、一人称のカメラが ON になったら起動を始める
///  （演出のまばたきが閉じきった瞬間に切り替わるので、目が開くのに合わせて HUD が立ち上がる）。スキップしても同じ。
///  演出がないシーンでは、画面トランジションが明けてから始める。
/// ・起動の流れ：
///   1. 電源が入る：画面の真ん中に横の光の線が伸び、上下に開いて HUD が見える（合成シェーダー）
///   2. ちらつき・ノイズ：数回明滅し、帯のずれ・色ずれ・横縞が入ってから安定する（合成シェーダー）
///   3. 円の飾りが奥から順に、速く回りながら出て落ち着く。最後に手前の面（UI_ring・ゲージ・アイコン）が出て、ゲージが 0 から満ちる
///   4. 起動の文字（SYSTEM ONLINE）が1文字ずつ出て、少し残してから消える
/// HelmetHudRig を OFF にしている（RT を使っていない）ときは、1・2 の代わりに HUD 全体の濃さだけを変える。
/// 確認用に、コンポーネントの右クリックメニュー「起動アニメを再生」で、いつでも最初から再生できる。
/// </summary>
[DefaultExecutionOrder(1000)] // ChargeGaugeView（ゲージの量）より後に動かして、量に掛ける
[DisallowMultipleComponent]
public class HelmetHudBoot : MonoBehaviour
{
    private enum EPhase
    {
        Waiting,
        Booting,
        Done,
    }

    /// <summary>円の組1つ分（奥から順に並べた円と、手前の面）</summary>
    private sealed class RingGroup
    {
        public readonly List<HudRingLayer> Layers = new List<HudRingLayer>();
        public readonly List<Vector3> LayerScales = new List<Vector3>();
        public readonly List<CanvasGroup> Faces = new List<CanvasGroup>();
    }

    /// <summary>起動のあいだだけ足した・借りた CanvasGroup（終わったら消す・元の濃さに戻す）</summary>
    private struct BorrowedGroup
    {
        public CanvasGroup Group;
        public bool Added;
        public float OriginalAlpha;
    }

    private static readonly int OpenId = Shader.PropertyToID("_BootOpen");
    private static readonly int LineWidthId = Shader.PropertyToID("_BootLineWidth");
    private static readonly int LineId = Shader.PropertyToID("_BootLine");
    private static readonly int LineThicknessId = Shader.PropertyToID("_BootLineThickness");
    private static readonly int LineColorId = Shader.PropertyToID("_BootLineColor");
    private static readonly int AlphaId = Shader.PropertyToID("_BootAlpha");
    private static readonly int GlitchId = Shader.PropertyToID("_BootGlitch");
    private static readonly int ScanId = Shader.PropertyToID("_BootScan");
    private static readonly int SeedId = Shader.PropertyToID("_BootSeed");

    [Header("始めるきっかけ")]
    [Tooltip("一人称のカメラ（スタートの演出が終わると ON になるもの）。空なら MainCamera のタグで探す")]
    [SerializeField] private Camera _gameplayCamera;

    [Tooltip("一人称のカメラが ON になってから、起動を始めるまでの秒数")]
    [SerializeField, Min(0f)] private float _startDelay = 0.05f;

    [Tooltip("スタートの演出がないシーンで、画面トランジションが明けてから起動を始めるまでの秒数")]
    [SerializeField, Min(0f)] private float _noIntroDelay = 0.3f;

    [Header("1. 電源が入る（横の光の線）")]
    [Tooltip("光の線が、真ん中から横いっぱいに伸びる秒数")]
    [SerializeField, Min(0.01f)] private float _lineGrowDuration = 0.12f;

    [Tooltip("線が上下に開いて、HUD が全部見えるまでの秒数")]
    [SerializeField, Min(0.01f)] private float _openDuration = 0.22f;

    [Tooltip("開ききってから、光の線が消えるまでの秒数")]
    [SerializeField, Min(0.01f)] private float _lineFadeDuration = 0.3f;

    [Tooltip("光の線の明るさ")]
    [SerializeField, Min(0f)] private float _lineBrightness = 2.5f;

    [Tooltip("光の線の太さ（画面の高さ 1080px のときの px）")]
    [SerializeField, Min(0.5f)] private float _lineThickness = 3f;

    [SerializeField] private Color _lineColor = new Color(0.6f, 0.95f, 1f, 1f);

    [Header("2. ちらつき・ノイズ")]
    [Tooltip("明滅が続く秒数（だんだん減る）")]
    [SerializeField, Min(0f)] private float _flickerDuration = 0.8f;

    [Tooltip("明滅の細かさ（1秒あたりの切り替わりの回数）")]
    [SerializeField, Min(1f)] private float _flickerRate = 24f;

    [Tooltip("明滅で暗くなるときの濃さ（一番暗いとき）")]
    [SerializeField, Range(0f, 1f)] private float _flickerMinAlpha = 0.15f;

    [Tooltip("帯のずれ・色ずれが続く秒数")]
    [SerializeField, Min(0f)] private float _glitchDuration = 0.6f;

    [Tooltip("帯のずれ・色ずれの強さ")]
    [SerializeField, Range(0f, 1f)] private float _glitchStrength = 1f;

    [Tooltip("横縞が消えるまでの秒数")]
    [SerializeField, Min(0f)] private float _scanlineDuration = 1f;

    [Tooltip("横縞の濃さ")]
    [SerializeField, Range(0f, 1f)] private float _scanlineStrength = 0.35f;

    [Header("3. 円・ゲージが立ち上がる")]
    [Tooltip("一番奥の円が出始める時刻（起動の始めからの秒数）")]
    [SerializeField, Min(0f)] private float _ringStart = 0.2f;

    [Tooltip("次の円が出始めるまでの間隔（秒）")]
    [SerializeField, Min(0f)] private float _ringInterval = 0.08f;

    [Tooltip("円1枚が出て落ち着くまでの秒数")]
    [SerializeField, Min(0.01f)] private float _ringDuration = 0.45f;

    [Tooltip("円が出始めるときの大きさ（1で元の大きさ）")]
    [SerializeField, Min(0f)] private float _ringStartScale = 1.3f;

    [Tooltip("円が出るときに、ふだんの回転に足して回す角度（度）。速く回ってから、ふだんの速さに落ち着く")]
    [SerializeField] private float _ringSpinBoost = 240f;

    [Tooltip("手前の面（UI_ring・ゲージ・アイコン）が出るのにかける秒数。一番手前の円の次に出る")]
    [SerializeField, Min(0.01f)] private float _faceDuration = 0.3f;

    [Tooltip("ゲージが 0 から満ち始める時刻（起動の始めからの秒数）")]
    [SerializeField, Min(0f)] private float _gaugeStart = 0.6f;

    [Tooltip("ゲージが今の量まで満ちる秒数")]
    [SerializeField, Min(0.01f)] private float _gaugeDuration = 0.5f;

    [Header("4. 起動の文字")]
    [SerializeField] private bool _showText = true;

    [SerializeField] private string _text = "SYSTEM ONLINE";

    [Tooltip("空なら TextMeshPro の既定のフォント")]
    [SerializeField] private TMP_FontAsset _font;

    [SerializeField, Min(1f)] private float _fontSize = 30f;

    [Tooltip("文字の間隔（TextMeshPro の Character Spacing）")]
    [SerializeField] private float _characterSpacing = 20f;

    [SerializeField] private Color _textColor = new Color(0.6f, 0.95f, 1f, 1f);

    [Tooltip("文字の位置（画面の真ん中から、Canvas の px）。カウントダウンの数字と重ならないように、真ん中から外す")]
    [SerializeField] private Vector2 _textPosition = new Vector2(0f, -240f);

    [Tooltip("文字が出始める時刻（起動の始めからの秒数）")]
    [SerializeField, Min(0f)] private float _textStart = 0.35f;

    [Tooltip("次の文字が出るまでの間隔（秒）")]
    [SerializeField, Min(0f)] private float _charInterval = 0.035f;

    [Tooltip("1文字が、でたらめな文字から決まるまでの秒数")]
    [SerializeField, Min(0f)] private float _scrambleDuration = 0.12f;

    [Tooltip("全部出てから残しておく秒数")]
    [SerializeField, Min(0f)] private float _textHold = 0.7f;

    [Tooltip("消えるのにかける秒数（ちらつきながら消える）")]
    [SerializeField, Min(0.01f)] private float _textFadeDuration = 0.3f;

    private readonly List<RingGroup> _ringGroups = new List<RingGroup>();
    private readonly List<BorrowedGroup> _borrowedGroups = new List<BorrowedGroup>();
    private readonly List<CanvasGroup> _wholeGroups = new List<CanvasGroup>();
    private readonly List<RingGaugeGraphic> _gauges = new List<RingGaugeGraphic>();
    private readonly List<float> _gaugeSource = new List<float>();
    private readonly List<float> _gaugeWritten = new List<float>();
    private readonly StringBuilder _textBuilder = new StringBuilder();

    private HelmetHudRig _rig;
    private RaceManager _raceManager;
    private bool _hasIntro;
    private bool _sawCameraOff;
    private float _waitTimer = -1f;
    private EPhase _phase = EPhase.Waiting;
    private float _time;
    private float _seed;
    private TextMeshProUGUI _label;
    private bool _collected;

    /// <summary>起動アニメが終わったか</summary>
    public bool IsBooted => _phase == EPhase.Done;

    /// <summary>起動を始めてからの秒数。始める前は -1、終わった後は無限大（HudPartBoot がこれに合わせて動く）</summary>
    public float Elapsed => _phase == EPhase.Waiting ? -1f : _phase == EPhase.Booting ? _time : float.PositiveInfinity;

    private void Start()
    {
        _rig = GetComponent<HelmetHudRig>();
        _raceManager = HudReferenceResolver.FindRaceManager();
        if (_gameplayCamera == null)
        {
            _gameplayCamera = FindGameplayCamera();
        }
        _hasIntro = _raceManager != null && _raceManager.Intro != null && _raceManager.Intro.isActiveAndEnabled;

        Collect();
        _phase = EPhase.Waiting;
        ApplyHidden();
    }

    private void OnDisable()
    {
        RestoreAll();
        _phase = EPhase.Done;
    }

    private void OnDestroy()
    {
        if (_label != null)
        {
            Destroy(_label.gameObject);
        }
    }

    /// <summary>確認用：いつでも最初から起動アニメを再生する</summary>
    [ContextMenu("起動アニメを再生")]
    public void PlayBoot()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[HelmetHudBoot] 起動アニメは再生中だけ動きます。", this);
            return;
        }
        RestoreAll();
        Collect();
        BeginBoot();

        // ミニマップ・残弾表示も、HUD 本体に続けて再生し直す
        if (TryGetComponent(out HudPartBoot parts))
        {
            parts.PlayPartBoot();
        }
    }

    private void LateUpdate()
    {
        switch (_phase)
        {
            case EPhase.Waiting:
                ApplyHidden();
                if (ShouldStart())
                {
                    BeginBoot();
                }
                break;

            case EPhase.Booting:
                _time += Time.deltaTime;
                ApplyBoot(_time);
                if (_time >= TotalDuration)
                {
                    RestoreAll();
                    _phase = EPhase.Done;
                }
                break;
        }
    }

    // ───────── 始めるきっかけ ─────────

    /// <summary>起動を始めてよいか（待つ時間も含めて）</summary>
    private bool ShouldStart()
    {
        if (_waitTimer >= 0f)
        {
            _waitTimer -= Time.deltaTime;
            return _waitTimer <= 0f;
        }

        if (IsReadyToStart())
        {
            _waitTimer = _hasIntro ? _startDelay : _noIntroDelay;
            if (_waitTimer <= 0f)
            {
                return true;
            }
        }
        return false;
    }

    private bool IsReadyToStart()
    {
        // 演出が失敗した・飛ばされたときも、カウントダウンが始まったら起動する
        if (_raceManager != null && _raceManager.State != ERaceState.Ready)
        {
            return true;
        }

        if (_hasIntro)
        {
            // 演出が一人称のカメラを OFF にしてから、また ON にした瞬間（一人称に切り替わった）
            if (_gameplayCamera == null)
            {
                return false;
            }
            if (!_gameplayCamera.isActiveAndEnabled)
            {
                _sawCameraOff = true;
                return false;
            }
            return _sawCameraOff;
        }

        // 演出がない：前のシーンからの画面トランジションが明けるのを待つ
        return ScreenTransition.FindBeforeReveal() == null;
    }

    private static Camera FindGameplayCamera()
    {
        GameObject[] cameras = GameObject.FindGameObjectsWithTag("MainCamera");
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i].TryGetComponent(out Camera found))
            {
                return found;
            }
        }
        return null;
    }

    // ───────── 準備・後片付け ─────────

    /// <summary>動かすもの（円の組・手前の面・ゲージ・文字）を集める</summary>
    private void Collect()
    {
        if (_collected)
        {
            return;
        }
        _collected = true;

        _ringGroups.Clear();
        _borrowedGroups.Clear();
        _wholeGroups.Clear();
        _gauges.Clear();

        if (_rig == null)
        {
            return;
        }

        IReadOnlyList<Canvas> targets = _rig.Targets;
        for (int t = 0; t < targets.Count; t++)
        {
            Canvas canvas = targets[t];
            if (canvas == null)
            {
                continue;
            }

            // RT を使わないときに、HUD 全体の濃さを変えるため
            _wholeGroups.Add(Borrow(canvas.gameObject));

            HudRingStack[] stacks = canvas.GetComponentsInChildren<HudRingStack>(true);
            for (int s = 0; s < stacks.Length; s++)
            {
                RingGroup group = new RingGroup();
                group.Layers.AddRange(stacks[s].GetComponentsInChildren<HudRingLayer>(true));
                // 奥から順に出す
                group.Layers.Sort((a, b) => b.Depth.CompareTo(a.Depth));
                for (int i = 0; i < group.Layers.Count; i++)
                {
                    group.LayerScales.Add(group.Layers[i].transform.localScale);
                }

                Transform face = stacks[s].transform.parent;
                if (face != null)
                {
                    for (int i = 0; i < face.childCount; i++)
                    {
                        Transform child = face.GetChild(i);
                        if (child != stacks[s].transform)
                        {
                            group.Faces.Add(Borrow(child.gameObject));
                        }
                    }
                }
                _ringGroups.Add(group);
            }

            _gauges.AddRange(canvas.GetComponentsInChildren<RingGaugeGraphic>(true));
        }

        if (_showText && targets.Count > 0 && targets[0] != null)
        {
            CreateLabel((RectTransform)targets[0].transform);
        }
    }

    /// <summary>濃さを変えるための CanvasGroup を借りる（なければ足す）</summary>
    private CanvasGroup Borrow(GameObject target)
    {
        bool added = !target.TryGetComponent(out CanvasGroup group);
        if (added)
        {
            group = target.AddComponent<CanvasGroup>();
            group.interactable = true;
            group.blocksRaycasts = true;
        }
        _borrowedGroups.Add(new BorrowedGroup { Group = group, Added = added, OriginalAlpha = group.alpha });
        return group;
    }

    private void CreateLabel(RectTransform parent)
    {
        if (_label == null)
        {
            _label = HudTargetTracker.CreateUiObject("HelmetHud_BootText", parent).AddComponent<TextMeshProUGUI>();
            _label.font = _font != null ? _font : TMP_Settings.defaultFontAsset;
            _label.alignment = TextAlignmentOptions.Center;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.richText = true;
            _label.raycastTarget = false;
            _label.rectTransform.sizeDelta = new Vector2(1200f, 80f);
        }
        _label.transform.SetAsLastSibling();
        _label.gameObject.layer = parent.gameObject.layer;
        _label.fontSize = _fontSize;
        _label.characterSpacing = _characterSpacing;
        _label.color = _textColor;
        _label.rectTransform.anchoredPosition = _textPosition;
        _label.text = string.Empty;
        _label.gameObject.SetActive(false);
    }

    /// <summary>すべてを元の姿に戻す（HUD 全体の加工も外す）</summary>
    private void RestoreAll()
    {
        Material material = _rig != null ? _rig.CompositeMaterial : null;
        if (material != null)
        {
            SetComposite(material, 1f, 1f, 0f, 1f, 0f, 0f);
        }

        for (int g = 0; g < _ringGroups.Count; g++)
        {
            RingGroup group = _ringGroups[g];
            for (int i = 0; i < group.Layers.Count; i++)
            {
                HudRingLayer layer = group.Layers[i];
                if (layer == null)
                {
                    continue;
                }
                layer.BootAlpha = 1f;
                layer.BootSpinOffset = 0f;
                layer.transform.localScale = group.LayerScales[i];
            }
        }

        for (int i = 0; i < _gauges.Count && i < _gaugeSource.Count; i++)
        {
            // ChargeGaugeView が更新していなければ、元の量に戻す
            if (_gauges[i] != null && Mathf.Approximately(_gauges[i].Progress, _gaugeWritten[i]))
            {
                _gauges[i].Progress = _gaugeSource[i];
            }
        }
        _gaugeSource.Clear();
        _gaugeWritten.Clear();

        for (int i = 0; i < _borrowedGroups.Count; i++)
        {
            BorrowedGroup borrowed = _borrowedGroups[i];
            if (borrowed.Group == null)
            {
                continue;
            }
            if (borrowed.Added)
            {
                Destroy(borrowed.Group);
            }
            else
            {
                borrowed.Group.alpha = borrowed.OriginalAlpha;
            }
        }
        _borrowedGroups.Clear();
        _wholeGroups.Clear();
        _ringGroups.Clear();
        _gauges.Clear();
        _collected = false;

        if (_label != null)
        {
            _label.gameObject.SetActive(false);
        }
    }

    // ───────── 起動 ─────────

    private void BeginBoot()
    {
        _phase = EPhase.Booting;
        _time = 0f;
        _waitTimer = -1f;
        _seed = Random.Range(0f, 100f);

        _gaugeSource.Clear();
        _gaugeWritten.Clear();
        for (int i = 0; i < _gauges.Count; i++)
        {
            float progress = _gauges[i] != null ? _gauges[i].Progress : 0f;
            _gaugeSource.Add(progress);
            _gaugeWritten.Add(-1f);
        }

        if (_label != null)
        {
            _label.gameObject.SetActive(_showText);
        }
        ApplyBoot(0f);
    }

    /// <summary>起動アニメ全体の長さ（秒）</summary>
    private float TotalDuration
    {
        get
        {
            float power = _lineGrowDuration + _openDuration + _lineFadeDuration;
            int maxRings = 0;
            for (int i = 0; i < _ringGroups.Count; i++)
            {
                maxRings = Mathf.Max(maxRings, _ringGroups[i].Layers.Count);
            }
            float rings = _ringStart + Mathf.Max(0, maxRings - 1) * _ringInterval + _ringDuration;
            float face = FaceStart(maxRings) + _faceDuration;
            float gauge = _gaugeStart + _gaugeDuration;
            float text = _showText ? TextEnd : 0f;
            float result = Mathf.Max(power, _flickerDuration, _glitchDuration, _scanlineDuration);
            return Mathf.Max(result, rings, face, gauge, text);
        }
    }

    private float FaceStart(int ringCount)
    {
        return _ringStart + ringCount * _ringInterval;
    }

    private float TextEnd => _textStart + Mathf.Max(0, _text.Length - 1) * _charInterval + _scrambleDuration + _textHold + _textFadeDuration;

    /// <summary>起動前：HUD を隠す</summary>
    private void ApplyHidden()
    {
        Material material = _rig != null ? _rig.CompositeMaterial : null;
        if (material != null)
        {
            SetComposite(material, 0f, 0f, 0f, 0f, 0f, 0f);
            SetWholeAlpha(1f);
        }
        else
        {
            SetWholeAlpha(0f);
        }
    }

    private void ApplyBoot(float time)
    {
        ApplyPower(time);
        ApplyRings(time);
        ApplyGauges(time);
        ApplyText(time);
    }

    /// <summary>1・2：電源が入る・ちらつき・ノイズ（HUD 全体）</summary>
    private void ApplyPower(float time)
    {
        float lineWidth = HudBootUtil.EaseOutCubic(time / _lineGrowDuration);
        float open = HudBootUtil.EaseOutCubic((time - _lineGrowDuration) / _openDuration);
        float openedTime = _lineGrowDuration + _openDuration;
        float line = _lineBrightness * (time < openedTime ? 1f : 1f - Mathf.Clamp01((time - openedTime) / _lineFadeDuration));

        // 明滅：細かく区切って、ときどき暗くする。だんだん減る
        int step = Mathf.FloorToInt(time * _flickerRate);
        float alpha = 1f;
        if (_flickerDuration > 0f && time < _flickerDuration)
        {
            float remain = 1f - time / _flickerDuration;
            if (Hash(step) < 0.55f * remain)
            {
                alpha = Mathf.Lerp(_flickerMinAlpha, 1f, Hash(step + 1000));
            }
        }

        // ずれ・色ずれ：ときどき強く出る。だんだん減る
        float glitch = 0f;
        if (_glitchDuration > 0f && time < _glitchDuration)
        {
            float remain = 1f - time / _glitchDuration;
            glitch = _glitchStrength * remain * remain * (Hash(step + 2000) > 0.5f ? 1f : 0.25f);
        }

        float scan = _scanlineDuration > 0f ? _scanlineStrength * (1f - Mathf.Clamp01(time / _scanlineDuration)) : 0f;

        Material material = _rig != null ? _rig.CompositeMaterial : null;
        if (material != null)
        {
            SetComposite(material, open, lineWidth, line, alpha, glitch, scan);
            material.SetFloat(LineThicknessId, _lineThickness / 1080f);
            material.SetColor(LineColorId, _lineColor);
            material.SetFloat(SeedId, step + _seed);
            SetWholeAlpha(1f);
        }
        else
        {
            // RT を使っていないときは、濃さだけ
            SetWholeAlpha(open * alpha);
        }
    }

    /// <summary>3：円が奥から順に出て、手前の面が出る</summary>
    private void ApplyRings(float time)
    {
        for (int g = 0; g < _ringGroups.Count; g++)
        {
            RingGroup group = _ringGroups[g];
            for (int i = 0; i < group.Layers.Count; i++)
            {
                HudRingLayer layer = group.Layers[i];
                if (layer == null)
                {
                    continue;
                }
                float local = (time - (_ringStart + i * _ringInterval)) / _ringDuration;
                float rate = Mathf.Clamp01(local);
                float eased = HudBootUtil.EaseOutCubic(rate);

                layer.BootAlpha = HudBootUtil.FlickerIn(local);
                layer.transform.localScale = group.LayerScales[i] * Mathf.LerpUnclamped(_ringStartScale, 1f, eased);

                // 速く回ってから、ふだんの回転に落ち着く（終わりで 0 になるので、つなぎ目で飛ばない）
                float direction = layer.SpinSpeed != 0f ? Mathf.Sign(layer.SpinSpeed) : (i % 2 == 0 ? 1f : -1f);
                float remain = 1f - rate;
                layer.BootSpinOffset = -direction * _ringSpinBoost * remain * remain * remain;
            }

            float faceLocal = (time - FaceStart(group.Layers.Count)) / _faceDuration;
            float faceAlpha = HudBootUtil.FlickerIn(faceLocal);
            for (int i = 0; i < group.Faces.Count; i++)
            {
                if (group.Faces[i] != null)
                {
                    group.Faces[i].alpha = faceAlpha;
                }
            }
        }
    }

    /// <summary>3：ゲージが 0 から今の量まで満ちる</summary>
    private void ApplyGauges(float time)
    {
        float fill = HudBootUtil.EaseOutCubic((time - _gaugeStart) / _gaugeDuration);
        for (int i = 0; i < _gauges.Count; i++)
        {
            RingGaugeGraphic gauge = _gauges[i];
            if (gauge == null)
            {
                continue;
            }
            // ChargeGaugeView が今のフレームに入れた量を元にする（入れていなければ、前の量のまま）
            if (!Mathf.Approximately(gauge.Progress, _gaugeWritten[i]))
            {
                _gaugeSource[i] = gauge.Progress;
            }
            gauge.Progress = _gaugeSource[i] * fill;
            _gaugeWritten[i] = gauge.Progress;
        }
    }

    /// <summary>4：起動の文字。1文字ずつ、でたらめな文字から決まっていく</summary>
    private void ApplyText(float time)
    {
        if (_label == null || !_showText)
        {
            return;
        }

        float local = time - _textStart;
        if (local < 0f)
        {
            _label.text = string.Empty;
            return;
        }

        // でたらめな文字は 0.03 秒ごとに変える
        int scrambleStep = Mathf.FloorToInt(time / 0.03f);
        HudBootUtil.BuildScrambledText(_textBuilder, _text, local, _charInterval, _scrambleDuration, scrambleStep, _seed);
        _label.SetText(_textBuilder);

        // 残してから、ちらつきながら消える
        float fadeStart = TextEnd - _textFadeDuration;
        float alpha = 1f;
        if (time > fadeStart)
        {
            float fade = Mathf.Clamp01((time - fadeStart) / _textFadeDuration);
            alpha = (1f - fade) * (Hash(scrambleStep + 3000) > fade ? 1f : 0.3f);
        }
        Color color = _textColor;
        color.a *= alpha;
        _label.color = color;
    }

    // ───────── 小物 ─────────

    private static void SetComposite(Material material, float open, float lineWidth, float line, float alpha, float glitch, float scan)
    {
        material.SetFloat(OpenId, open);
        material.SetFloat(LineWidthId, lineWidth);
        material.SetFloat(LineId, line);
        material.SetFloat(AlphaId, alpha);
        material.SetFloat(GlitchId, glitch);
        material.SetFloat(ScanId, scan);
    }

    private void SetWholeAlpha(float alpha)
    {
        for (int i = 0; i < _wholeGroups.Count; i++)
        {
            if (_wholeGroups[i] != null)
            {
                _wholeGroups[i].alpha = alpha;
            }
        }
    }

    /// <summary>0～1 のでたらめな数（同じ番号なら同じ値）</summary>
    private float Hash(int n)
    {
        return HudBootUtil.Hash(n, _seed);
    }
}
