using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// Playerを狙う妨害弾が後ろにある間、画面の下に弾の方向を示す吹き出しを出す。
// 弾が遠いときはオレンジ、近いときは赤に枠の色を変える。
// 横の位置はRearRadarViewと同じ決め方（真後ろが中央、左後ろが左、右後ろが右。画面の横幅いっぱい）。
public class JammerWarningView : MonoBehaviour
{
    // 横に並んだ弾で左右に振れすぎないよう、後ろへの距離をこれより短くしない（m）。
    private const float MinBackDistance = 2f;

    [Tooltip("未設定なら、シーンから探す")]
    [SerializeField] private RaceManager _raceManager;

    [Header("大きさ")]
    [Tooltip("吹き出しの大きさ（1920x1080基準）")]
    [Min(1f)]
    [SerializeField] private float _size = 190f;

    [Tooltip("弾が遠いときの大きさの割合。1なら、距離で大きさを変えない")]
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
    [Tooltip("弾が遠いときの枠の色")]
    [FormerlySerializedAs("_exclamationColor")]
    [SerializeField] private Color _farColor = new Color(1f, 0.62f, 0.1f, 1f);

    [Tooltip("弾が近いときの枠の色")]
    [FormerlySerializedAs("_jammerColor")]
    [SerializeField] private Color _nearColor = new Color(1f, 0.25f, 0.2f, 1f);

    [Tooltip("弾までの距離（m）がこれ以下なら、近いときの色にする")]
    [Min(0f)]
    [SerializeField] private float _nearDistance = 40f;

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
            ShowJammers(player);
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
                ShowMarker(local);
            }
        }
    }

    // local：Playerから見た弾の位置。
    private void ShowMarker(Vector3 local)
    {
        if (_usedCount >= _markers.Count)
        {
            _markers.Add(Instantiate(_markerTemplate, _markerTemplate.transform.parent));
        }

        float angle = Mathf.Atan2(local.x, Mathf.Max(-local.z, MinBackDistance));
        float horizontal = Mathf.Clamp(angle / (Mathf.PI * 0.5f), -1f, 1f);
        float halfWidth = Mathf.Max(0f, _rectTransform.rect.width * 0.5f - _horizontalPadding);
        float distance = local.magnitude;
        float size = _size * Mathf.Lerp(1f, _farScale, distance / _farDistance);

        _markers[_usedCount].Show(
            new Vector2(horizontal * halfWidth, _positionY),
            size,
            distance <= _nearDistance ? _nearColor : _farColor,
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
