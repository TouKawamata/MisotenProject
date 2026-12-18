using System.Collections.Generic;
using TMPro;
using UnityEngine;

// Playerの妨害弾の残弾のUI。撃った弾は灰色になり、回復に合わせて下から色がついていく。
// 見た目はDisplay Styleで切り替える（再生中も可）。スタートのカウントダウンからレース中まで表示する（再開のカウントダウン中は出さない）。
[RequireComponent(typeof(CanvasGroup))]
public class JammerAmmoView : MonoBehaviour
{
    private enum EDisplayStyle
    {
        [InspectorName("弾の数だけ並べる")]
        Icons,

        [InspectorName("画像1つ＋×数字")]
        IconAndNumber
    }

    [Tooltip("未設定なら、シーンから探す")]
    [SerializeField] private RaceManager _raceManager;

    [Header("表示")]
    [Tooltip("弾の数だけ並べる：1発ずつアイコンを出す。画像1つ＋×数字：アイコンは次の1発の回復、数字は残弾")]
    [SerializeField] private EDisplayStyle _displayStyle = EDisplayStyle.Icons;

    [Tooltip("アイコンの大きさ（1920x1080基準）")]
    [Min(1f)]
    [SerializeField] private float _iconSize = 80f;

    [Tooltip("アイコン同士・アイコンと数字の間隔")]
    [SerializeField] private float _spacing = 44f;

    [Header("色")]
    [Tooltip("撃てる弾の色")]
    [SerializeField] private Color _readyColor = Color.white;

    [Tooltip("回復中の、色がついてきた部分の色")]
    [SerializeField] private Color _reloadingColor = new Color(1f, 1f, 1f, 0.85f);

    [Tooltip("使った弾（灰色の画像）の色")]
    [SerializeField] private Color _emptyColor = Color.white;

    [Header("HUDの飾り")]
    [Tooltip("ON：アイコンの後ろに、HUD風のパネルと輪を出す")]
    [SerializeField] private bool _showDecoration = true;

    [Tooltip("撃てる弾の輪の色")]
    [SerializeField] private Color _ringReadyColor = Color.white;

    [Tooltip("使った弾の輪の色（回復に合わせて、撃てる弾の色に近づく）")]
    [SerializeField] private Color _ringEmptyColor = new Color(0.75f, 0.85f, 0.9f, 0.4f);

    [Tooltip("アイコンの端からパネルの端までの余白（横・縦）")]
    [SerializeField] private Vector2 _panelPadding = new Vector2(48f, 38f);

    [Header("部品")]
    [Tooltip("後ろのパネル。中身の数に合わせて大きさが変わる")]
    [SerializeField] private RectTransform _panel;

    [SerializeField] private JammerAmmoIcon _iconTemplate;
    [SerializeField] private TMP_Text _numberText;

    private readonly List<JammerAmmoIcon> _icons = new List<JammerAmmoIcon>();
    private CanvasGroup _canvasGroup;
    private int _shownNumber = -1;

    private void Awake()
    {
        _canvasGroup = GetComponent<CanvasGroup>();
        _canvasGroup.alpha = 0f;

        if (_iconTemplate == null || _numberText == null || _panel == null)
        {
            Debug.LogError("JammerAmmoView: Panel / Icon Template / Number Text が未設定です", this);
            enabled = false;
            return;
        }

        _iconTemplate.gameObject.SetActive(false);
    }

    private void Start()
    {
        if (_raceManager == null)
        {
            _raceManager = HudReferenceResolver.FindRaceManager();
        }
    }

    private void LateUpdate()
    {
        JammerLauncher launcher = GetLauncher();
        _canvasGroup.alpha = launcher != null ? 1f : 0f;
        if (launcher != null)
        {
            Refresh(launcher);
        }
    }

    // レース中（スタートのカウントダウンを含む）の、Playerの発射台。出さないとき（スタートの演出中・再開のカウントダウン中・ゴール後・発射台が無い）はnull。
    private JammerLauncher GetLauncher()
    {
        // スタートのカウントダウン中も出す（ヘルメットHUDの起動アニメに合わせるため）。再開のカウントダウン中は今までどおり出さない。
        bool isShownState = _raceManager != null && (_raceManager.State == ERaceState.Racing
            || (_raceManager.State == ERaceState.Countdown && !_raceManager.IsResumeCountdownRunning));
        if (!isShownState || _raceManager.PlayerManager == null)
        {
            return null;
        }

        IReadOnlyRacerData player = _raceManager.PlayerData;
        return player != null && !player.IsFinished ? _raceManager.PlayerManager.JammerLauncher : null;
    }

    private void Refresh(JammerLauncher launcher)
    {
        bool showsNumber = _displayStyle == EDisplayStyle.IconAndNumber;
        int iconCount = showsNumber ? 1 : launcher.MaxAmmo;

        while (_icons.Count < iconCount)
        {
            _icons.Add(Instantiate(_iconTemplate, _iconTemplate.transform.parent));
        }

        for (int i = 0; i < _icons.Count; i++)
        {
            bool isUsed = i < iconCount;
            if (_icons[i].gameObject.activeSelf != isUsed)
            {
                _icons[i].gameObject.SetActive(isUsed);
            }

            if (isUsed)
            {
                Vector2 position = new Vector2(i * (_iconSize + _spacing), 0f);
                float fill = showsNumber ? GetNextFill(launcher) : GetFill(launcher, i);
                _icons[i].Apply(position, _iconSize, fill, _readyColor, _reloadingColor, _emptyColor);
                _icons[i].ApplyRings(_showDecoration, Color.Lerp(_ringEmptyColor, _ringReadyColor, fill >= 1f ? 1f : fill * 0.7f));
            }
        }

        RefreshNumber(launcher, showsNumber);
        RefreshPanel(showsNumber ? _iconSize + _spacing + GetNumberWidth() : iconCount * (_iconSize + _spacing) - _spacing);
    }

    // ×と数字の幅の目安。
    private float GetNumberWidth()
    {
        return _iconSize * 1.1f;
    }

    private void RefreshPanel(float contentWidth)
    {
        if (_panel.gameObject.activeSelf != _showDecoration)
        {
            _panel.gameObject.SetActive(_showDecoration);
        }

        _panel.anchoredPosition = new Vector2(-_panelPadding.x, 0f);
        _panel.sizeDelta = new Vector2(contentWidth, _iconSize) + _panelPadding * 2f;
    }

    // 残弾の分は1、次に回復する1発は回復の進み、その後は0。
    private static float GetFill(JammerLauncher launcher, int index)
    {
        if (index < launcher.Ammo)
        {
            return 1f;
        }

        return index == launcher.Ammo ? launcher.ReloadProgress : 0f;
    }

    private static float GetNextFill(JammerLauncher launcher)
    {
        return launcher.Ammo >= launcher.MaxAmmo ? 1f : launcher.ReloadProgress;
    }

    private void RefreshNumber(JammerLauncher launcher, bool isShown)
    {
        if (_numberText.gameObject.activeSelf != isShown)
        {
            _numberText.gameObject.SetActive(isShown);
        }

        if (!isShown)
        {
            return;
        }

        RectTransform rect = _numberText.rectTransform;
        rect.anchoredPosition = new Vector2(_iconSize + _spacing, 0f);
        rect.sizeDelta = new Vector2(GetNumberWidth(), _iconSize);
        _numberText.fontSize = _iconSize * 0.8f;

        if (_shownNumber != launcher.Ammo)
        {
            _shownNumber = launcher.Ammo;
            _numberText.SetText("×{0}", _shownNumber);
        }
    }
}
