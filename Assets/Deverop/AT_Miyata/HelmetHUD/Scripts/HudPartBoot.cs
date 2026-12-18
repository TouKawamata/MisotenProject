using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ヘルメットHUDの外にある UI（ミニマップ・妨害弾の残弾表示）の起動アニメ。HelmetHUD の Prefab の一番上に付ける。再生中だけ動く。
/// どちらもほかのメンバーのもの（ミニマップ：村山さんの CourseMinimapController、残弾：川俣さんの JammerAmmoView）なので、
/// 中身は変えずに、再生中にシーンから探して外からかける。
/// ・出るタイミング：それぞれが表示を始めたとき（スタートのカウントダウンの始め）。HUD 本体（HelmetHudBoot）が起動する前は隠しておく。
/// ・点滅しながら出る：自分で足した CanvasGroup で（残弾の CanvasGroup は JammerAmmoView が毎フレーム入れるので、その下の部品ごとに足す）。
/// ・大きさ・位置：残弾は少し大きいところから縮む。ミニマップは全画面の絵なので、大きさは変えず、横にずれたところから戻る。
/// ・横縞・色ずれ：起動のあいだだけ写しを3枚重ねる（赤・水色を左右にずらしたもの、横縞のシェーダーのもの）。終わったら消す。
/// ・文字：それぞれの近くに、自分で作った Overlay の Canvas に出す。
/// 確認用に、コンポーネントの右クリックメニュー「部品の起動アニメを再生」で、いつでも最初から再生できる。
/// </summary>
[DefaultExecutionOrder(1100)] // CourseMinimapController（1000）・JammerAmmoView より後に動かす
[DisallowMultipleComponent]
public class HudPartBoot : MonoBehaviour
{
    private enum EPhase
    {
        Waiting,
        Booting,
        Done,
    }

    private enum EKind
    {
        Ammo,
        Minimap,
    }

    /// <summary>起動のあいだだけ足した・借りた CanvasGroup（終わったら消す・元の濃さに戻す）</summary>
    private struct BorrowedGroup
    {
        public CanvasGroup Group;
        public bool Added;
        public float OriginalAlpha;
    }

    /// <summary>写し1枚（中身をまとめて動かす入れ物）</summary>
    private struct Ghost
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public bool IsScan;
        public float Side;
    }

    /// <summary>起動アニメをかける UI 1つ分</summary>
    private sealed class Part
    {
        public EKind Kind;
        public EPhase Phase = EPhase.Waiting;
        public float Time;
        public float Seed;

        public readonly List<BorrowedGroup> Borrowed = new List<BorrowedGroup>();
        public readonly HashSet<GameObject> BorrowedObjects = new HashSet<GameObject>();
        public readonly List<Ghost> Ghosts = new List<Ghost>();
        public readonly HashSet<Transform> GhostRoots = new HashSet<Transform>();

        // 動かすもの（残弾：JammerAmmoView の Transform の大きさ、ミニマップ：RawImage の位置）
        public Transform Moved;
        public Vector3 BaseScale;
        public Vector2 BasePosition;
        public Vector2 WrittenPosition;
        public bool HasWrittenPosition;
        public float MoveSide = 1f;

        public TextMeshProUGUI Label;
    }

    [Header("始めるきっかけ")]
    [Tooltip("HUD 本体の起動アニメ。空なら同じ GameObject のものを使う。ないときは、表示が始まったらすぐ起動する")]
    [SerializeField] private HelmetHudBoot _hudBoot;

    [Tooltip("HUD 本体が起動を始めてから、この秒数より前には始めない（演出がないシーンで、HUD より先に出ないように）")]
    [SerializeField, Min(0f)] private float _minDelayAfterHud = 0.3f;

    [Tooltip("ONなら残弾表示（JammerAmmoView）にかける")]
    [SerializeField] private bool _bootAmmo = true;

    [Tooltip("ONならミニマップ（CourseMinimapController）にかける")]
    [SerializeField] private bool _bootMinimap = true;

    [Header("点滅・動き")]
    [Tooltip("点滅しながら出るのにかける秒数")]
    [SerializeField, Min(0.01f)] private float _flickerDuration = 0.5f;

    [Tooltip("大きさ・位置が落ち着くまでの秒数")]
    [SerializeField, Min(0.01f)] private float _moveDuration = 0.45f;

    [Tooltip("残弾表示が出始めるときの大きさ（1で元の大きさ）")]
    [SerializeField, Min(0f)] private float _ammoStartScale = 1.2f;

    [Tooltip("ミニマップが出始めるときの横のずれ（画面の高さ 1080px のときの px）。画面の端の側へずらす")]
    [SerializeField] private float _minimapStartOffset = 40f;

    [Header("横縞・色ずれ")]
    [Tooltip("赤・水色の写しが消えるまでの秒数")]
    [SerializeField, Min(0.01f)] private float _ghostDuration = 0.4f;

    [Tooltip("赤・水色の写しの、最初のずれ（画面の高さ 1080px のときの px）")]
    [SerializeField, Min(0f)] private float _ghostOffset = 10f;

    [Tooltip("赤・水色の写しが、がたがた揺れる幅（px）")]
    [SerializeField, Min(0f)] private float _ghostJitter = 6f;

    [Tooltip("赤・水色の写しの濃さ")]
    [SerializeField, Range(0f, 1f)] private float _ghostAlpha = 0.6f;

    [SerializeField] private Color _ghostColorA = new Color(1f, 0.25f, 0.35f, 1f);
    [SerializeField] private Color _ghostColorB = new Color(0.25f, 0.9f, 1f, 1f);

    [Tooltip("横縞が消えるまでの秒数")]
    [SerializeField, Min(0.01f)] private float _scanDuration = 0.6f;

    [Tooltip("横縞の濃さ")]
    [SerializeField, Range(0f, 2f)] private float _scanAlpha = 1f;

    [SerializeField] private Color _scanColor = new Color(0.6f, 0.95f, 1f, 1f);

    [Tooltip("横縞のシェーダー（HelmetHud/PartScan）")]
    [SerializeField] private Shader _scanShader;

    [Header("文字")]
    [SerializeField] private bool _showText = true;

    [SerializeField] private string _ammoText = "WEAPON ONLINE";

    [Tooltip("残弾表示の上の端の真ん中からの位置（Canvas の px、1920x1080 基準）")]
    [SerializeField] private Vector2 _ammoTextOffset = new Vector2(0f, 16f);

    [SerializeField] private string _minimapText = "NAV ONLINE";

    [Tooltip("ミニマップの真ん中からの位置（Canvas の px、1920x1080 基準）。方式B（ホログラム）の真ん中は、Miniature Screen Offset からの目安")]
    [SerializeField] private Vector2 _minimapTextOffset = new Vector2(0f, 170f);

    [Tooltip("空なら TextMeshPro の既定のフォント")]
    [SerializeField] private TMP_FontAsset _font;

    [SerializeField, Min(1f)] private float _fontSize = 22f;

    [SerializeField] private float _characterSpacing = 16f;

    [SerializeField] private Color _textColor = new Color(0.6f, 0.95f, 1f, 1f);

    [Tooltip("文字を出す Canvas の描画順。残弾の JammerHUD（120）より手前、PauseMenu（200）より奥")]
    [SerializeField] private int _textSortingOrder = 125;

    [Tooltip("文字が出始める時刻（その UI の起動の始めからの秒数）")]
    [SerializeField, Min(0f)] private float _textStart = 0.15f;

    [SerializeField, Min(0f)] private float _charInterval = 0.03f;

    [SerializeField, Min(0f)] private float _scrambleDuration = 0.1f;

    [SerializeField, Min(0f)] private float _textHold = 0.8f;

    [SerializeField, Min(0.01f)] private float _textFadeDuration = 0.3f;

    private readonly Part _ammo = new Part { Kind = EKind.Ammo };
    private readonly Part _minimap = new Part { Kind = EKind.Minimap };
    private readonly StringBuilder _textBuilder = new StringBuilder();

    private JammerAmmoView _ammoView;
    private CanvasGroup _ammoViewGroup;
    private CourseMinimapController _minimapController;
    private float _searchTimer;
    private Material _scanMaterial;
    private Canvas _textCanvas;

    private void Start()
    {
        if (_hudBoot == null)
        {
            _hudBoot = GetComponent<HelmetHudBoot>();
        }
        if (_scanShader == null)
        {
            _scanShader = Shader.Find("HelmetHud/PartScan");
        }
        if (_scanShader != null)
        {
            _scanMaterial = new Material(_scanShader) { name = "HudPartScan (実行時)", hideFlags = HideFlags.DontSave };
            _scanMaterial.SetColor("_Color", _scanColor);
        }
    }

    private void OnDisable()
    {
        Restore(_ammo);
        Restore(_minimap);
    }

    private void OnDestroy()
    {
        if (_scanMaterial != null)
        {
            Destroy(_scanMaterial);
        }
        if (_textCanvas != null)
        {
            Destroy(_textCanvas.gameObject);
        }
    }

    /// <summary>確認用：ミニマップ・残弾表示の起動アニメを最初から再生する</summary>
    [ContextMenu("部品の起動アニメを再生")]
    public void PlayPartBoot()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[HudPartBoot] 起動アニメは再生中だけ動きます。", this);
            return;
        }
        Restore(_ammo);
        Restore(_minimap);
        _ammo.Phase = EPhase.Waiting;
        _minimap.Phase = EPhase.Waiting;
    }

    private void LateUpdate()
    {
        FindTargets();
        float hudElapsed = _hudBoot != null && _hudBoot.isActiveAndEnabled ? _hudBoot.Elapsed : float.PositiveInfinity;
        bool hudReady = hudElapsed >= _minDelayAfterHud;

        if (_bootAmmo)
        {
            UpdatePart(_ammo, hudReady);
        }
        if (_bootMinimap)
        {
            UpdatePart(_minimap, hudReady);
        }
    }

    // ───────── 探す ─────────

    private void FindTargets()
    {
        bool missing = (_bootAmmo && _ammoView == null) || (_bootMinimap && _minimapController == null);
        if (!missing)
        {
            return;
        }

        // 見つかるまで、0.5 秒ごとに探す
        _searchTimer -= Time.unscaledDeltaTime;
        if (_searchTimer > 0f)
        {
            return;
        }
        _searchTimer = 0.5f;

        if (_bootAmmo && _ammoView == null)
        {
            _ammoView = FindFirstObjectByType<JammerAmmoView>();
            _ammoViewGroup = _ammoView != null ? _ammoView.GetComponent<CanvasGroup>() : null;
        }
        if (_bootMinimap && _minimapController == null)
        {
            _minimapController = FindFirstObjectByType<CourseMinimapController>();
        }
    }

    private bool IsVisible(Part part)
    {
        if (part.Kind == EKind.Ammo)
        {
            return _ammoView != null && _ammoView.isActiveAndEnabled && _ammoViewGroup != null && _ammoViewGroup.alpha > 0.5f;
        }
        return _minimapController != null && _minimapController.isActiveAndEnabled && _minimapController.ShouldShowInCurrentRaceState();
    }

    /// <summary>ミニマップを描いている Canvas（方式A：Minimap_UICanvas、方式B：Minimap_ModeBOverlayCanvas）。メインカメラに直接描いているときは null</summary>
    private Canvas FindMinimapCanvas()
    {
        if (_minimapController == null)
        {
            return null;
        }
        string name = _minimapController.GetDisplayMode() == CourseMinimapController.MinimapDisplayMode.ModeA_RenderTexture
            ? "Minimap_UICanvas"
            : "Minimap_ModeBOverlayCanvas";
        Transform found = _minimapController.transform.Find(name);
        if (found == null || !found.gameObject.activeInHierarchy || !found.TryGetComponent(out Canvas canvas) || !canvas.enabled)
        {
            return null;
        }
        return canvas;
    }

    // ───────── 1つ分の流れ ─────────

    private void UpdatePart(Part part, bool hudReady)
    {
        switch (part.Phase)
        {
            case EPhase.Waiting:
                if (!IsVisible(part))
                {
                    return;
                }
                // 表示が始まったが、HUD 本体がまだ起動していない：隠しておく
                CollectFadeTargets(part);
                SetFadeAlpha(part, 0f);
                if (hudReady)
                {
                    Begin(part);
                }
                break;

            case EPhase.Booting:
                part.Time += Time.deltaTime;
                CollectFadeTargets(part);
                Apply(part, part.Time);
                if (part.Time >= TotalDuration(part))
                {
                    Restore(part);
                    part.Phase = EPhase.Done;
                }
                break;
        }
    }

    private void Begin(Part part)
    {
        part.Phase = EPhase.Booting;
        part.Time = 0f;
        part.Seed = Random.Range(0f, 100f);
        part.HasWrittenPosition = false;

        if (part.Kind == EKind.Ammo)
        {
            part.Moved = _ammoView.transform;
            part.BaseScale = part.Moved.localScale;
            CreateGhosts(part, (RectTransform)_ammoView.transform, GetAmmoSources());
        }
        else
        {
            Canvas canvas = FindMinimapCanvas();
            RawImage image = canvas != null ? canvas.GetComponentInChildren<RawImage>() : null;
            part.Moved = image != null ? image.transform : null;
            if (image != null)
            {
                Vector2 center = GetMinimapScreenCenter(image);
                part.MoveSide = center.x >= Screen.width * 0.5f ? 1f : -1f;
                CreateGhosts(part, (RectTransform)canvas.transform, new List<RectTransform> { image.rectTransform });
            }
        }

        if (_showText)
        {
            EnsureLabel(part, part.Kind == EKind.Ammo ? _ammoText : _minimapText);
        }
        Apply(part, 0f);
    }

    private float TotalDuration(Part part)
    {
        string text = part.Kind == EKind.Ammo ? _ammoText : _minimapText;
        float textEnd = _showText ? TextEnd(text) : 0f;
        return Mathf.Max(Mathf.Max(_flickerDuration, _moveDuration), Mathf.Max(Mathf.Max(_ghostDuration, _scanDuration), textEnd));
    }

    private float TextEnd(string text)
    {
        return _textStart + Mathf.Max(0, text.Length - 1) * _charInterval + _scrambleDuration + _textHold + _textFadeDuration;
    }

    private void Apply(Part part, float time)
    {
        SetFadeAlpha(part, HudBootUtil.FlickerIn(time / _flickerDuration));
        ApplyMove(part, HudBootUtil.EaseOutCubic(time / _moveDuration));
        ApplyGhosts(part, time);
        ApplyLabel(part, time);
    }

    // ───────── 点滅 ─────────

    /// <summary>濃さを変えるもの（残弾：JammerAmmoView の下の部品ごと、ミニマップ：描いている Canvas）に、CanvasGroup を用意する</summary>
    private void CollectFadeTargets(Part part)
    {
        if (part.Kind == EKind.Ammo)
        {
            if (_ammoView == null)
            {
                return;
            }
            // 残弾のアイコンは、あとから増えることがある
            Transform root = _ammoView.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (!part.GhostRoots.Contains(child))
                {
                    Borrow(part, child.gameObject);
                }
            }
        }
        else
        {
            Canvas canvas = FindMinimapCanvas();
            if (canvas != null)
            {
                Borrow(part, canvas.gameObject);
            }
        }
    }

    private static void Borrow(Part part, GameObject target)
    {
        if (part.BorrowedObjects.Contains(target))
        {
            return;
        }
        bool added = !target.TryGetComponent(out CanvasGroup group);
        if (added)
        {
            group = target.AddComponent<CanvasGroup>();
        }
        part.Borrowed.Add(new BorrowedGroup { Group = group, Added = added, OriginalAlpha = group.alpha });
        part.BorrowedObjects.Add(target);
    }

    private static void SetFadeAlpha(Part part, float alpha)
    {
        for (int i = 0; i < part.Borrowed.Count; i++)
        {
            if (part.Borrowed[i].Group != null)
            {
                part.Borrowed[i].Group.alpha = part.Borrowed[i].OriginalAlpha * alpha;
            }
        }
    }

    // ───────── 大きさ・位置 ─────────

    private void ApplyMove(Part part, float eased)
    {
        if (part.Moved == null)
        {
            return;
        }

        if (part.Kind == EKind.Ammo)
        {
            part.Moved.localScale = part.BaseScale * Mathf.LerpUnclamped(_ammoStartScale, 1f, eased);
            return;
        }

        // ミニマップの位置は村山さんのスクリプトが入れ直すことがあるので、入れ直されたらそれを元にする
        RectTransform rect = (RectTransform)part.Moved;
        Vector2 current = rect.anchoredPosition;
        if (!part.HasWrittenPosition || current != part.WrittenPosition)
        {
            part.BasePosition = current;
        }
        float offset = _minimapStartOffset * PixelScale(rect) * part.MoveSide * (1f - eased);
        rect.anchoredPosition = part.BasePosition + new Vector2(offset, 0f);
        part.WrittenPosition = rect.anchoredPosition;
        part.HasWrittenPosition = true;
    }

    /// <summary>画面の高さ 1080px のときの px を、その RectTransform の Canvas の単位に直す倍率</summary>
    private static float PixelScale(RectTransform rect)
    {
        Canvas canvas = rect.GetComponentInParent<Canvas>();
        float scaleFactor = canvas != null ? canvas.rootCanvas.scaleFactor : 1f;
        return Screen.height / 1080f / Mathf.Max(scaleFactor, 1e-4f);
    }

    // ───────── 横縞・色ずれ（写し） ─────────

    private List<RectTransform> GetAmmoSources()
    {
        List<RectTransform> sources = new List<RectTransform>();
        Transform root = _ammoView.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            if (root.GetChild(i) is RectTransform child && child.gameObject.activeSelf)
            {
                sources.Add(child);
            }
        }
        return sources;
    }

    /// <summary>赤・水色・横縞の写しを作る。parent と同じ大きさの入れ物に、sources を同じ位置関係で写す</summary>
    private void CreateGhosts(Part part, RectTransform parent, List<RectTransform> sources)
    {
        CreateGhost(part, parent, sources, "BootGhost_A", _ghostColorA, false, -1f);
        CreateGhost(part, parent, sources, "BootGhost_B", _ghostColorB, false, 1f);
        if (_scanMaterial != null)
        {
            CreateGhost(part, parent, sources, "BootGhost_Scan", _scanColor, true, 0f);
        }
    }

    private void CreateGhost(Part part, RectTransform parent, List<RectTransform> sources, string name, Color color, bool isScan, float side)
    {
        GameObject rootObject = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        rootObject.layer = parent.gameObject.layer;
        RectTransform root = (RectTransform)rootObject.transform;
        root.SetParent(parent, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        root.SetAsLastSibling();
        CanvasGroup group = rootObject.GetComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;

        for (int i = 0; i < sources.Count; i++)
        {
            if (sources[i] == null)
            {
                continue;
            }
            RectTransform copy = Instantiate(sources[i], root, false);
            copy.anchoredPosition = sources[i].anchoredPosition;
            copy.localRotation = sources[i].localRotation;
            copy.localScale = sources[i].localScale;
            PrepareGhostCopy(copy.gameObject, color, isScan);
        }

        part.Ghosts.Add(new Ghost { Root = root, Group = group, IsScan = isScan, Side = side });
        part.GhostRoots.Add(root);
    }

    /// <summary>写しの動きのスクリプトを止め、色（または横縞のマテリアル）を入れる。
    /// スクリプトは消さずに OFF にするだけ（RequireComponent で消せないものがあるため。写しは起動の後に丸ごと消す）</summary>
    private void PrepareGhostCopy(GameObject copy, Color color, bool isScan)
    {
        MonoBehaviour[] behaviours = copy.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (!(behaviours[i] is Graphic))
            {
                behaviours[i].enabled = false;
            }
        }

        // 写しには、元に足した CanvasGroup も一緒に写るので、濃さを 1 にする（入れ物の CanvasGroup で決める）
        CanvasGroup[] groups = copy.GetComponentsInChildren<CanvasGroup>(true);
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i].alpha = 1f;
            groups[i].blocksRaycasts = false;
        }

        Graphic[] graphics = copy.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            Graphic graphic = graphics[i];
            graphic.raycastTarget = false;
            if (isScan)
            {
                // 文字は専用のマテリアルで描くので、横縞にしない
                if (graphic is TMP_Text || graphic is TMP_SubMeshUI)
                {
                    graphic.enabled = false;
                    continue;
                }
                graphic.material = _scanMaterial;
                graphic.color = Color.white;
            }
            else
            {
                graphic.color = new Color(color.r, color.g, color.b, graphic.color.a * color.a);
            }
        }
    }

    private void ApplyGhosts(Part part, float time)
    {
        if (part.Ghosts.Count == 0)
        {
            return;
        }

        int step = Mathf.FloorToInt(time * 30f);
        float pixel = PixelScale(part.Ghosts[0].Root);
        for (int i = 0; i < part.Ghosts.Count; i++)
        {
            Ghost ghost = part.Ghosts[i];
            if (ghost.Root == null)
            {
                continue;
            }

            if (ghost.IsScan)
            {
                ghost.Group.alpha = Mathf.Clamp01(_scanAlpha * (1f - time / _scanDuration));
                ghost.Root.anchoredPosition = Vector2.zero;
                continue;
            }

            float remain = Mathf.Clamp01(1f - time / _ghostDuration);
            // ときどき強く出る・がたがた揺れる
            float flicker = HudBootUtil.Hash(step + i * 97, part.Seed) > 0.3f ? 1f : 0.2f;
            float jitter = (HudBootUtil.Hash(step * 3 + i * 13, part.Seed) - 0.5f) * 2f * _ghostJitter;
            ghost.Group.alpha = _ghostAlpha * remain * flicker;
            ghost.Root.anchoredPosition = new Vector2((ghost.Side * _ghostOffset * remain + jitter * remain) * pixel, 0f);
        }
    }

    private static void DestroyGhosts(Part part)
    {
        for (int i = 0; i < part.Ghosts.Count; i++)
        {
            if (part.Ghosts[i].Root != null)
            {
                Destroy(part.Ghosts[i].Root.gameObject);
            }
        }
        part.Ghosts.Clear();
        part.GhostRoots.Clear();
    }

    // ───────── 文字 ─────────

    private void EnsureLabel(Part part, string text)
    {
        if (_textCanvas == null)
        {
            GameObject canvasObject = new GameObject("HelmetHud_PartBootCanvas", typeof(RectTransform));
            canvasObject.layer = LayerMask.NameToLayer("UI");
            canvasObject.transform.SetParent(transform, false);
            _textCanvas = canvasObject.AddComponent<Canvas>();
            _textCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _textCanvas.sortingOrder = _textSortingOrder;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
        }

        if (part.Label == null)
        {
            part.Label = HudTargetTracker.CreateUiObject(part.Kind == EKind.Ammo ? "AmmoBootText" : "MinimapBootText", _textCanvas.transform).AddComponent<TextMeshProUGUI>();
            part.Label.font = _font != null ? _font : TMP_Settings.defaultFontAsset;
            part.Label.alignment = part.Kind == EKind.Ammo ? TextAlignmentOptions.Bottom : TextAlignmentOptions.Center;
            part.Label.textWrappingMode = TextWrappingModes.NoWrap;
            part.Label.richText = true;
            part.Label.raycastTarget = false;
            part.Label.rectTransform.sizeDelta = new Vector2(600f, 40f);
            part.Label.rectTransform.pivot = part.Kind == EKind.Ammo ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0.5f);
        }
        part.Label.fontSize = _fontSize;
        part.Label.characterSpacing = _characterSpacing;
        part.Label.text = string.Empty;
        part.Label.gameObject.SetActive(true);
    }

    private void ApplyLabel(Part part, float time)
    {
        if (part.Label == null || !_showText)
        {
            return;
        }

        string text = part.Kind == EKind.Ammo ? _ammoText : _minimapText;
        int scrambleStep = Mathf.FloorToInt(time / 0.03f);
        HudBootUtil.BuildScrambledText(_textBuilder, text, time - _textStart, _charInterval, _scrambleDuration, scrambleStep, part.Seed);
        part.Label.SetText(_textBuilder);

        // 置き場所（画面の位置 → 文字の Canvas の位置）
        if (TryGetLabelScreenPosition(part, out Vector2 screen, out Vector2 offset) &&
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_textCanvas.transform, screen, null, out Vector2 local))
        {
            part.Label.rectTransform.anchoredPosition = local + offset;
        }

        float fadeStart = TextEnd(text) - _textFadeDuration;
        float alpha = 1f;
        if (time > fadeStart)
        {
            float fade = Mathf.Clamp01((time - fadeStart) / _textFadeDuration);
            alpha = (1f - fade) * (HudBootUtil.Hash(scrambleStep + 3000, part.Seed) > fade ? 1f : 0.3f);
        }
        Color color = _textColor;
        color.a *= alpha;
        part.Label.color = color;
    }

    private bool TryGetLabelScreenPosition(Part part, out Vector2 screen, out Vector2 offset)
    {
        if (part.Kind == EKind.Ammo)
        {
            offset = _ammoTextOffset;
            return TryGetAmmoTopCenter(out screen);
        }

        offset = _minimapTextOffset;
        Canvas canvas = FindMinimapCanvas();
        RawImage image = canvas != null ? canvas.GetComponentInChildren<RawImage>() : null;
        screen = GetMinimapScreenCenter(image);
        return true;
    }

    /// <summary>残弾表示（いま出ている部品すべて）の、画面上の上の端の真ん中</summary>
    private bool TryGetAmmoTopCenter(out Vector2 screen)
    {
        screen = Vector2.zero;
        if (_ammoView == null)
        {
            return false;
        }

        Vector3[] corners = new Vector3[4];
        bool found = false;
        Vector2 min = Vector2.zero;
        Vector2 max = Vector2.zero;
        Transform root = _ammoView.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            if (!(root.GetChild(i) is RectTransform child) || !child.gameObject.activeInHierarchy || _ammo.GhostRoots.Contains(child))
            {
                continue;
            }
            child.GetWorldCorners(corners);
            for (int c = 0; c < 4; c++)
            {
                Vector2 point = RectTransformUtility.WorldToScreenPoint(null, corners[c]);
                min = found ? Vector2.Min(min, point) : point;
                max = found ? Vector2.Max(max, point) : point;
                found = true;
            }
        }
        screen = new Vector2((min.x + max.x) * 0.5f, max.y);
        return found;
    }

    /// <summary>ミニマップの画面上の真ん中（方式A：RawImage の真ん中、方式B：Miniature Screen Offset から計算した目安）</summary>
    private Vector2 GetMinimapScreenCenter(RawImage image)
    {
        if (_minimapController != null && _minimapController.GetDisplayMode() == CourseMinimapController.MinimapDisplayMode.ModeA_RenderTexture && image != null)
        {
            Vector3[] corners = new Vector3[4];
            image.rectTransform.GetWorldCorners(corners);
            return RectTransformUtility.WorldToScreenPoint(null, (corners[0] + corners[2]) * 0.5f);
        }

        Camera mainCamera = Camera.main;
        if (_minimapController == null || mainCamera == null)
        {
            return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        }

        // ホログラムはメインカメラの前の、カメラから見た位置（右・上・前）に置かれる
        Vector3 offset = _minimapController.MiniatureScreenOffset;
        float fov = _minimapController.GetModeBOverlayRenderFov(mainCamera);
        float tan = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad);
        float depth = Mathf.Max(offset.z, 1e-3f);
        float ndcX = offset.x / (depth * tan * Mathf.Max(mainCamera.aspect, 1e-3f));
        float ndcY = offset.y / (depth * tan);
        return new Vector2((ndcX * 0.5f + 0.5f) * Screen.width, (ndcY * 0.5f + 0.5f) * Screen.height);
    }

    // ───────── 後片付け ─────────

    private void Restore(Part part)
    {
        DestroyGhosts(part);

        for (int i = 0; i < part.Borrowed.Count; i++)
        {
            BorrowedGroup borrowed = part.Borrowed[i];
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
        part.Borrowed.Clear();
        part.BorrowedObjects.Clear();

        if (part.Moved != null)
        {
            if (part.Kind == EKind.Ammo)
            {
                part.Moved.localScale = part.BaseScale;
            }
            else if (part.HasWrittenPosition && part.Moved is RectTransform rect && rect.anchoredPosition == part.WrittenPosition)
            {
                rect.anchoredPosition = part.BasePosition;
            }
        }
        part.Moved = null;
        part.HasWrittenPosition = false;

        if (part.Label != null)
        {
            part.Label.gameObject.SetActive(false);
        }
    }
}
