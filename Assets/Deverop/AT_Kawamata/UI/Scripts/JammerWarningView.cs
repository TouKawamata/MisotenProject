using System.Collections.Generic;
using UnityEngine;

// 妨害弾の警告のUI。Playerが狙われているとき、画面の下に吹き出しを出す。
// ・！：CPUがPlayerを狙って撃とうとしている間（CPUの発射台のWarning Durationの秒数）。撃つCPUの方向に出す
// ・妨害弾：Playerを狙う弾が、後ろから飛んできている間。弾の方向に出す
// 横の位置はRearRadarViewと同じ決め方（真後ろが中央、左後ろが左、右後ろが右。画面の横幅いっぱい）。
// オンラインでは、CPUはサーバーで動いていて撃つ前が分からないため、！は出ない（弾の警告は出る）。
public class JammerWarningView : MonoBehaviour
{
    // 横に並んだ相手で左右に振れすぎないよう、後ろへの距離をこれより短くしない（m）。
    private const float MinBackDistance = 2f;

    [Tooltip("未設定なら、シーンから探す")]
    [SerializeField] private RaceManager _raceManager;

    [Header("出すもの")]
    [Tooltip("ON：CPUが撃つ前に、！の吹き出しを出す")]
    [SerializeField] private bool _showExclamation = true;

    [Tooltip("ON：後ろから弾が来ている間、妨害弾の吹き出しを出す")]
    [SerializeField] private bool _showJammer = true;

    [Header("大きさ")]
    [Tooltip("吹き出しの大きさ（1920x1080基準）")]
    [Min(1f)]
    [SerializeField] private float _size = 190f;

    [Tooltip("相手が遠いときの大きさの割合。1なら、距離で大きさを変えない")]
    [Range(0.1f, 1f)]
    [SerializeField] private float _farScale = 0.6f;

    [Tooltip("この距離（m）で、遠いときの大きさになる")]
    [Min(1f)]
    [SerializeField] private float _farDistance = 100f;

    [Header("位置")]
    [Tooltip("画面の左右に空ける余白（RearRadarのHorizontal Paddingと同じ）")]
    [Min(0f)]
    [SerializeField] private float _horizontalPadding = 80f;

    [Tooltip("画面の下から、吹き出しの先までの高さ")]
    [SerializeField] private float _positionY = 130f;

    [Header("色・点滅")]
    [Tooltip("！の吹き出しの、枠と！の色")]
    [SerializeField] private Color _exclamationColor = new Color(1f, 0.62f, 0.1f, 1f);

    [Tooltip("妨害弾の吹き出しの、枠の色")]
    [SerializeField] private Color _jammerColor = new Color(1f, 0.25f, 0.2f, 1f);

    [Tooltip("吹き出しの中（背景）の色")]
    [SerializeField] private Color _backgroundColor = new Color(0.04f, 0.1f, 0.2f, 0.92f);

    [Tooltip("1秒間に点滅する回数。0なら点滅しない")]
    [Min(0f)]
    [SerializeField] private float _blinksPerSecond = 3f;

    [Tooltip("点滅で一番薄くなったときの濃さ")]
    [Range(0f, 1f)]
    [SerializeField] private float _blinkMinAlpha = 0.55f;

    [Header("部品")]
    [SerializeField] private JammerWarningMarker _markerTemplate;

    private readonly List<JammerWarningMarker> _markers = new List<JammerWarningMarker>();
    private RectTransform _rectTransform;
    private int _usedCount;

    private void Awake()
    {
        _rectTransform = (RectTransform)transform;
        if (_markerTemplate == null)
        {
            Debug.LogError("JammerWarningView: Marker Template が未設定です", this);
            enabled = false;
            return;
        }

        _markerTemplate.gameObject.SetActive(false);
    }

    private void Start()
    {
        if (_raceManager == null)
        {
            _raceManager = HudReferenceResolver.FindRaceManager();
        }
    }

    // 弾・レーサーが動いた後に、位置を合わせる。
    private void LateUpdate()
    {
        _usedCount = 0;

        IReadOnlyRacerData player = _raceManager != null ? _raceManager.PlayerData : null;
        if (player != null && !player.IsFinished && _raceManager.State == ERaceState.Racing)
        {
            if (_showJammer)
            {
                ShowJammers(player);
            }

            if (_showExclamation)
            {
                ShowExclamations(player);
            }
        }

        for (int i = _usedCount; i < _markers.Count; i++)
        {
            _markers[i].Hide();
        }
    }

    private void ShowJammers(IReadOnlyRacerData player)
    {
        foreach (JammerProjectile projectile in JammerProjectile.Active)
        {
            if (projectile.TargetRacer == null || projectile.TargetRacer.RacerId != player.RacerId)
            {
                continue;
            }

            Vector3 local = player.Transform.InverseTransformPoint(projectile.transform.position);
            if (local.z <= 0f)
            {
                ShowMarker(local, false);
            }
        }
    }

    private void ShowExclamations(IReadOnlyRacerData player)
    {
        foreach (IReadOnlyRacerData racer in _raceManager.Racers)
        {
            if (racer.RacerId == player.RacerId || racer.IsFinished || racer.Transform == null
                || !racer.Transform.TryGetComponent(out RacerManagerBase racerManager))
            {
                continue;
            }

            JammerLauncher launcher = racerManager.JammerLauncher;
            if (launcher == null || !launcher.IsFirePending || launcher.PendingTarget == null || launcher.PendingTarget.RacerId != player.RacerId)
            {
                continue;
            }

            ShowMarker(player.Transform.InverseTransformPoint(racer.Transform.position), true);
        }
    }

    // local：Playerから見た相手の位置。
    private void ShowMarker(Vector3 local, bool isExclamation)
    {
        if (_usedCount >= _markers.Count)
        {
            _markers.Add(Instantiate(_markerTemplate, _markerTemplate.transform.parent));
        }

        float angle = Mathf.Atan2(local.x, Mathf.Max(-local.z, MinBackDistance));
        float horizontal = Mathf.Clamp(angle / (Mathf.PI * 0.5f), -1f, 1f);
        float halfWidth = Mathf.Max(0f, _rectTransform.rect.width * 0.5f - _horizontalPadding);
        float size = _size * Mathf.Lerp(1f, _farScale, local.magnitude / _farDistance);

        _markers[_usedCount].Show(
            new Vector2(horizontal * halfWidth, _positionY),
            size,
            isExclamation,
            isExclamation ? _exclamationColor : _jammerColor,
            _backgroundColor,
            GetBlinkAlpha());
        _usedCount++;
    }

    private float GetBlinkAlpha()
    {
        if (_blinksPerSecond <= 0f)
        {
            return 1f;
        }

        float wave = 0.5f + 0.5f * Mathf.Cos(Time.time * _blinksPerSecond * Mathf.PI * 2f);
        return Mathf.Lerp(_blinkMinAlpha, 1f, wave);
    }
}
