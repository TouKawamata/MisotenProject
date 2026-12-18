using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 前方の敵の表示。RaceHUD の Canvas の下に、画面いっぱいの RectTransform として置く（HelmetHUD.prefab の RaceHUD の一番最初の子）。
/// ・ロックオン：ジャマー弾が飛んでいく相手（JammerLauncher.PeekRacerTarget と同じ決め方）に四角い照準（HudLockOnReticle）を出す。
///   リングを狙う弾を選んでいるときは、狙う加速リングに出す。前にいて画面の外なら、画面の端に三角を出す。
/// ・ほかの前方の敵：小さなカギ括弧（水色・薄め）を出す。
/// ・後ろ（カメラより後ろ）・Max Distance より遠い・ゴールした相手は出さない。Fade Start Distance から薄くする。
/// 表示はメインカメラで画面上の位置に変えて置く。慣性のずれ・中央を向く傾きはかけない（敵にぴったり重ねるため）。
/// 部品は再生中に作る（編集中は何も出ない）。レース中（Racing）で、自分がゴールしていないときだけ出す。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class HudTargetTracker : MonoBehaviour
{
    /// <summary>ほかの前方の敵の印の見た目</summary>
    [Serializable]
    public class MinorStyle
    {
        [Tooltip("ON：ほかの前方の敵にも印を出す")]
        public bool Show = true;
        [Tooltip("印の1辺（px、1920x1080基準）。近いときの大きさ")]
        [Min(4f)] public float Size = 28f;
        public Color Color = new Color(0.55f, 0.92f, 1f, 0.6f);
        [Tooltip("カギ括弧の太さ（px）と、1辺の長さ（割合）")]
        [Min(0.5f)] public float Thickness = 2f;
        [Range(0.05f, 0.5f)] public float CornerLength = 0.3f;
        [Tooltip("にじみの幅（px）と濃さ")]
        [Min(0f)] public float GlowWidth = 2f;
        [Range(0f, 1f)] public float GlowAlpha = 0.2f;
    }

    [Tooltip("未設定なら、シーンから探す")]
    [SerializeField] private RaceManager _raceManager;

    [Tooltip("位置を計算するカメラ。未設定なら Main Camera")]
    [SerializeField] private Camera _camera;

    [Tooltip("文字（LOCK・距離）のフォント。未設定なら TextMeshPro の既定のフォント")]
    [SerializeField] private TMP_FontAsset _font;

    [Header("狙う位置")]
    [Tooltip("敵の照準を、敵の原点（足もと）から敵の上向きにこれだけ上げた点に出す（m）。Player の本体の中心は約2m上。リングには使わない")]
    [SerializeField] private float _aimHeight = 2f;

    [Header("距離")]
    [Tooltip("これより遠い相手は出さない（m）")]
    [Min(1f)]
    [SerializeField] private float _maxDistance = 150f;

    [Tooltip("この距離（m）から薄くし始め、Max Distance で消える")]
    [Min(0f)]
    [SerializeField] private float _fadeStartDistance = 120f;

    [Tooltip("ほかの敵の印：この距離（m）より近いときは、普通の大きさ")]
    [Min(0f)]
    [SerializeField] private float _nearDistance = 20f;

    [Tooltip("ほかの敵の印：Max Distance のときの大きさの倍率（照準の大きさは Lock On の World Size で決まる）")]
    [Range(0.1f, 1f)]
    [SerializeField] private float _farScale = 0.6f;

    [Header("画面の外のとき")]
    [Tooltip("端の三角を、画面の端からどれだけ内側に置くか（px、1920x1080基準）")]
    [Min(0f)]
    [SerializeField] private float _edgePadding = 80f;

    [Header("見た目")]
    [SerializeField] private HudLockOnReticle.Style _lockOn = new HudLockOnReticle.Style();
    [SerializeField] private MinorStyle _others = new MinorStyle();

    private readonly List<HudSquareReticle> _minorMarkers = new List<HudSquareReticle>();

    private RectTransform _rectTransform;
    private RacerManagerBase _playerRacer;
    private HudLockOnReticle _lockOnReticle;
    private bool _styleDirty;

    private void Awake()
    {
        _rectTransform = (RectTransform)transform;
    }

    private void Start()
    {
        if (_raceManager == null)
        {
            _raceManager = HudReferenceResolver.FindRaceManager();
        }
        _playerRacer = HudReferenceResolver.FindPlayerComponent<RacerManagerBase>();

        TMP_FontAsset font = _font != null ? _font : TMP_Settings.defaultFontAsset;
        _lockOnReticle = HudLockOnReticle.Create(_rectTransform, _lockOn, font);
        // 小さな印は照準より奥に描く
        _lockOnReticle.transform.SetAsLastSibling();
    }

    private void OnValidate()
    {
        _styleDirty = true;
    }

    private void LateUpdate()
    {
        if (_lockOnReticle == null)
        {
            return;
        }
        if (_styleDirty)
        {
            _styleDirty = false;
            _lockOnReticle.ApplyStyle();
            foreach (HudSquareReticle marker in _minorMarkers)
            {
                ApplyMinorStyle(marker);
            }
        }

        Camera viewCamera = _camera != null ? _camera : Camera.main;
        IReadOnlyRacerData player = _raceManager != null ? _raceManager.PlayerData : null;
        bool active = viewCamera != null && player != null && player.Transform != null &&
                      !player.IsFinished && _raceManager.State == ERaceState.Racing;

        HudLockOnReticle.Frame frame = default;
        object lockKey = null;
        int minorCount = 0;

        if (active)
        {
            Vector3 playerPosition = player.Transform.position;
            Vector2 canvasSize = _rectTransform.rect.size;

            // ロックオンの相手（弾の種類で、レーサーかリングか）
            JammerLauncher launcher = _playerRacer != null ? _playerRacer.JammerLauncher : null;
            JammerTypeProfile type = launcher != null ? launcher.CurrentType : null;
            if (type != null)
            {
                Vector3 aimPosition = default;
                if (type.TargetsRing)
                {
                    IJammerTarget ring = JammerLauncher.PeekRingTarget(_playerRacer.Transform, _playerRacer.CourseGuide);
                    if (ring != null)
                    {
                        lockKey = ring;
                        aimPosition = ring.JammerAimPosition;
                        frame.IsRing = true;
                    }
                }
                else
                {
                    IReadOnlyRacerData target = JammerLauncher.PeekRacerTarget(player, _raceManager.Racers);
                    if (target != null && target.Transform != null)
                    {
                        lockKey = target;
                        aimPosition = GetAimPosition(target.Transform);
                    }
                }

                if (lockKey != null && TryProject(viewCamera, aimPosition, playerPosition, canvasSize,
                        out Vector2 position, out bool onScreen, out float distance, out float depth))
                {
                    frame.HasTarget = true;
                    frame.Key = lockKey;
                    frame.OnScreen = onScreen;
                    frame.Position = position;
                    frame.Distance = distance;
                    frame.Alpha = GetDistanceAlpha(distance);
                    frame.Size = GetLockOnSize(viewCamera, depth, canvasSize.y);
                    frame.IsFiring = launcher.IsFirePending;
                    if (!onScreen)
                    {
                        frame.ArrowPosition = ClampToEdge(position, canvasSize, out frame.ArrowAngle);
                    }
                }
            }

            // ほかの前方の敵
            if (_others.Show)
            {
                IReadOnlyList<IReadOnlyRacerData> racers = _raceManager.Racers;
                for (int i = 0; i < racers.Count; i++)
                {
                    IReadOnlyRacerData racer = racers[i];
                    if (racer == null || racer.RacerId == player.RacerId || racer.IsFinished || racer.Transform == null ||
                        (frame.HasTarget && ReferenceEquals(racer, lockKey)))
                    {
                        continue;
                    }
                    if (!TryProject(viewCamera, GetAimPosition(racer.Transform), playerPosition, canvasSize,
                            out Vector2 position, out bool onScreen, out float distance, out _) || !onScreen)
                    {
                        continue;
                    }

                    HudSquareReticle marker = GetMinorMarker(minorCount++);
                    marker.rectTransform.anchoredPosition = position;
                    marker.rectTransform.localScale = Vector3.one * GetDistanceScale(distance);
                    marker.canvasRenderer.SetAlpha(GetDistanceAlpha(distance));
                }
            }
        }

        _lockOnReticle.Tick(frame, Time.deltaTime);

        for (int i = 0; i < _minorMarkers.Count; i++)
        {
            bool show = i < minorCount;
            if (_minorMarkers[i].gameObject.activeSelf != show)
            {
                _minorMarkers[i].gameObject.SetActive(show);
            }
        }
    }

    /// <summary>
    /// ワールドの位置を、この RectTransform の中の位置（中央が 0）に変える。
    /// カメラより後ろ・Max Distance より遠いときは false。onScreen は画面の中か。depth はカメラの前向きの奥行き（m）。
    /// </summary>
    private bool TryProject(Camera viewCamera, Vector3 worldPosition, Vector3 playerPosition, Vector2 canvasSize,
        out Vector2 position, out bool onScreen, out float distance, out float depth)
    {
        position = default;
        onScreen = false;
        depth = 0f;
        distance = Vector3.Distance(playerPosition, worldPosition);
        if (distance > _maxDistance)
        {
            return false;
        }

        Vector3 viewport = viewCamera.WorldToViewportPoint(worldPosition);
        if (viewport.z <= 0f)
        {
            return false;
        }
        depth = viewport.z;

        onScreen = viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        position = new Vector2((viewport.x - 0.5f) * canvasSize.x, (viewport.y - 0.5f) * canvasSize.y);
        return true;
    }

    /// <summary>画面の外の位置を、中央から同じ向きのまま、画面の端（余白の内側）に寄せる。angle は向き（度。0 で右）</summary>
    private Vector2 ClampToEdge(Vector2 position, Vector2 canvasSize, out float angle)
    {
        angle = Mathf.Atan2(position.y, position.x) * Mathf.Rad2Deg;
        Vector2 half = new Vector2(
            Mathf.Max(1f, canvasSize.x * 0.5f - _edgePadding),
            Mathf.Max(1f, canvasSize.y * 0.5f - _edgePadding));
        float scaleX = Mathf.Abs(position.x) > 0.001f ? half.x / Mathf.Abs(position.x) : float.MaxValue;
        float scaleY = Mathf.Abs(position.y) > 0.001f ? half.y / Mathf.Abs(position.y) : float.MaxValue;
        return position * Mathf.Min(scaleX, scaleY);
    }

    /// <summary>敵の原点から、敵の上向きに Aim Height だけ上げた点</summary>
    private Vector3 GetAimPosition(Transform racer)
    {
        return racer.position + racer.up * _aimHeight;
    }

    /// <summary>World Size（m）の物が、この奥行きで画面にどれだけの大きさ（px）に見えるか。Min Size～Max Size に収める</summary>
    private float GetLockOnSize(Camera viewCamera, float depth, float canvasHeight)
    {
        float size;
        if (viewCamera.orthographic)
        {
            size = _lockOn.WorldSize / (viewCamera.orthographicSize * 2f) * canvasHeight;
        }
        else
        {
            float viewHeight = 2f * Mathf.Max(0.01f, depth) * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            size = _lockOn.WorldSize / viewHeight * canvasHeight;
        }
        return Mathf.Clamp(size, _lockOn.MinSize, Mathf.Max(_lockOn.MinSize, _lockOn.MaxSize));
    }

    private float GetDistanceAlpha(float distance)
    {
        if (_fadeStartDistance >= _maxDistance)
        {
            return 1f;
        }
        return 1f - Mathf.InverseLerp(_fadeStartDistance, _maxDistance, distance);
    }

    private float GetDistanceScale(float distance)
    {
        return Mathf.Lerp(1f, _farScale, Mathf.InverseLerp(_nearDistance, _maxDistance, distance));
    }

    private HudSquareReticle GetMinorMarker(int index)
    {
        while (_minorMarkers.Count <= index)
        {
            HudSquareReticle marker = CreateUiObject("Other", _rectTransform).AddComponent<HudSquareReticle>();
            marker.Shape = HudSquareReticle.EShape.Corners;
            marker.raycastTarget = false;
            marker.transform.SetAsFirstSibling(); // 照準より奥
            ApplyMinorStyle(marker);
            _minorMarkers.Add(marker);
        }
        return _minorMarkers[index];
    }

    private void ApplyMinorStyle(HudSquareReticle marker)
    {
        marker.rectTransform.sizeDelta = new Vector2(_others.Size, _others.Size);
        marker.Thickness = _others.Thickness;
        marker.CornerLength = _others.CornerLength;
        marker.SetGlow(_others.GlowWidth, _others.GlowAlpha);
        marker.color = _others.Color;
    }

    /// <summary>UI の部品を作る（真ん中に置く・親と同じ Layer。HUD 専用カメラに映すため）</summary>
    public static GameObject CreateUiObject(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        return go;
    }
}
