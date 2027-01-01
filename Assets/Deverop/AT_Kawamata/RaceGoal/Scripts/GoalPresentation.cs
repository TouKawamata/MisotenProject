using System;
using System.Collections;
using System.Collections.Generic;
using AT_Murayama.PlayerStatusUI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

// ゴール後の演出の窓口。ゴールしたレーサーを着地点へ降ろし、自分のカメラ・UIを切り替え、終わったらリザルトへ移る。
// ・人が操作しているレーサー：順位に合ったアニメーションで喜ぶ。着地点は、人どうしで順位が上の方がPosition1。
// ・CPU：CPUごとに決まった着地点に降り、起き上がったら立つ。遷移はCPUを待たない。
// ポーズ用のカメラに切り替わったら、CPUを隠し、Playerにピントを合わせて背景をぼかす。
// カメラと遷移の基準は、いつもこの画面のPlayer。オンライン対戦のサーバー（Playerがいない）では何もしない。
// CameraController・RacerAnimationControllerより後に動かす。
[DefaultExecutionOrder(310)]
public sealed class GoalPresentation : MonoBehaviour
{
    [Serializable]
    private struct RankAnimation
    {
        [Tooltip("この順位まで使う")]
        [Min(1)]
        public int MaxRank;

        public GoalAnimationProfile Profile;
    }

    // ゴールしたが、まだ降ろしていないレーサー。
    private struct WaitingRacer
    {
        public IReadOnlyRacerData Data;
        public Vector3 Velocity;
    }

    // 読み込み直後などの長いフレームで、演出が飛ばないようにする上限（秒）。
    private const float MaxDeltaTime = 0.1f;

    // Playerの見た目を動かせないときに、リザルトへ移るまでの秒数。
    private const float FallbackSeconds = 3f;

    [Header("参照")]
    [SerializeField] private RaceManager _raceManager;

    [Tooltip("レース中のカメラ（PlayerのMainカメラ）")]
    [SerializeField] private Camera _gameplayCamera;

    [Header("アニメーション")]
    [Tooltip("順位ごとのアニメーション。上から見て、最初に「この順位まで」に入ったものを使う（どれにも入らなければ最後のもの）")]
    [SerializeField] private RankAnimation[] _rankAnimations;

    [Tooltip("CPUの落下・着地に使うアニメーション。起き上がったら立ち姿に移る")]
    [SerializeField] private GoalAnimationProfile _cpuAnimation;

    [Header("着地点")]
    [Tooltip("人が操作しているレーサーの着地点。順位が上の人から順に使う（1つ目がPosition1）")]
    [SerializeField] private GoalLandingPoint[] _playerPoints;

    [Tooltip("CPUの着地点。RaceManagerのCPUの並び順に使う")]
    [SerializeField] private GoalLandingPoint[] _cpuPoints;

    [Header("落下")]
    [SerializeField] private RacerGoalMotion.Settings _fallSettings = new RacerGoalMotion.Settings();

    [Header("カメラ")]
    [Tooltip("カメラワーク。入れると、どの順位でもこれを使う。空なら、順位ごとのアニメーションの設定（Goal Animation Profile）のものを使う")]
    [FormerlySerializedAs("_previewPattern")]
    [SerializeField] private GoalCameraPattern _cameraPattern;

    [SerializeField] private GoalCameraWork.Settings _cameraSettings = new GoalCameraWork.Settings();

    [Tooltip("カメラワーク（Goal Camera Pattern）を使わず、カメラのFBXを使うときに、着地の何秒後に切り替えるか")]
    [Min(0f)]
    [SerializeField] private float _cameraSwitchDelay = 0.35f;

    [Header("ポーズ中の見せ方")]
    [Tooltip("ON：着地のポーズ中、CPUのモデルを見えなくする")]
    [SerializeField] private bool _hideCpuDuringPose = true;

    [SerializeField] private GoalBackgroundBlur.Settings _backgroundBlur = new GoalBackgroundBlur.Settings();

    [Header("確認用")]
    [Tooltip("右クリックメニューの「ゴール演出を再生」で使う順位")]
    [Min(1)]
    [SerializeField] private int _previewRank = 1;

    private readonly Dictionary<IReadOnlyRacerData, RacerGoalMotion> _motions = new Dictionary<IReadOnlyRacerData, RacerGoalMotion>();
    private readonly List<WaitingRacer> _waitingHumans = new List<WaitingRacer>();
    private readonly List<Canvas> _hiddenCanvases = new List<Canvas>();
    private readonly List<Renderer> _hiddenCpuRenderers = new List<Renderer>();
    private readonly List<Canvas> _hiddenCpuCanvases = new List<Canvas>();
    private readonly List<GameObject> _hiddenObjects = new List<GameObject>();
    private readonly List<MonoBehaviour> _stoppedBehaviours = new List<MonoBehaviour>();

    private RacerGoalMotion _playerMotion;
    private GoalCameraWork _cameraWork;
    private GoalBackgroundBlur _blur;
    private bool _hasPlayerStarted;
    private bool _isUiHidden;
    private bool _isCpuHidden;
    private bool _hasPlayerLanded;
    private bool _hasPoseCameraShown;
    private Coroutine _exitCoroutine;

    // Playerが着地点に着いたとき（1回だけ）。
    public event Action PlayerLanded;

    // ポーズ用のカメラに切り替わったとき（1回だけ。UIを消し、CPUを隠し始めるのも同じとき）。
    public event Action PoseCameraShown;

    // 演出が終わり、画面を閉じてリザルトへ移り始めるとき（BGMのフェードアウトなど）。
    public event Action Exiting;

    private void OnEnable()
    {
        if (_raceManager == null)
        {
            Debug.LogError("GoalPresentation: Race Manager が未設定です", this);
            return;
        }

        _raceManager.RacerFinished += OnRacerFinished;
    }

    private void OnDisable()
    {
        if (_raceManager != null)
        {
            _raceManager.RacerFinished -= OnRacerFinished;
        }

        ResetPresentation();
    }

    private void Update()
    {
        float deltaTime = Mathf.Min(Time.deltaTime, MaxDeltaTime);
        foreach (RacerGoalMotion motion in _motions.Values)
        {
            motion?.Tick(deltaTime);
        }
    }

    private void LateUpdate()
    {
        foreach (RacerGoalMotion motion in _motions.Values)
        {
            motion?.ApplyPose();
        }

        if (_playerMotion == null)
        {
            return;
        }

        _cameraWork?.Apply(_playerMotion);
        if (!_hasPlayerLanded && _playerMotion.SecondsFromLanding >= 0f)
        {
            _hasPlayerLanded = true;
            PlayerLanded?.Invoke();
        }

        if (_playerMotion.SecondsFromLanding >= (_cameraWork?.SwitchSeconds ?? _cameraSwitchDelay))
        {
            if (!_hasPoseCameraShown)
            {
                _hasPoseCameraShown = true;
                PoseCameraShown?.Invoke();
            }

            HideGameUi();
            if (_hideCpuDuringPose)
            {
                HideCpuRacers();
            }

            ApplyBackgroundBlur();
        }

        if (_playerMotion.SecondsFromEnd >= (_cameraWork?.EndHoldSeconds ?? 0f) && _exitCoroutine == null)
        {
            _exitCoroutine = StartCoroutine(ExitToResult(0f));
        }
    }

    private void OnRacerFinished(IReadOnlyRacerData data)
    {
        if (_raceManager.PlayerData == null)
        {
            return;
        }

        // 次のフレームで本体が止まる（速度が0になる）ので、ゴールした瞬間の速度を取っておく。
        Vector3 velocity = GetVelocity(data);
        if (data.IsPlayer)
        {
            StartPlayer(data, data.CurrentRank, velocity);
            return;
        }

        if (!IsHuman(data))
        {
            StartCpu(data, velocity);
            return;
        }

        // 僅差だと、自分がゴールするまで相手の順位が変わることがあるので、自分の順位が決まってから降ろす。
        if (_hasPlayerStarted)
        {
            StartHuman(data, data.CurrentRank, velocity);
        }
        else
        {
            _waitingHumans.Add(new WaitingRacer { Data = data, Velocity = velocity });
        }
    }

    private void StartPlayer(IReadOnlyRacerData data, int rank, Vector3 velocity)
    {
        if (_hasPlayerStarted)
        {
            return;
        }

        _hasPlayerStarted = true;
        StopScreenEffects(data.Transform);
        _playerMotion = StartHuman(data, rank, velocity);
        if (_playerMotion == null)
        {
            Debug.LogError("GoalPresentation: Playerの見た目・アニメーション・着地点のどれかが無いため、演出をせずにリザルトへ移ります", this);
            _exitCoroutine = StartCoroutine(ExitToResult(FallbackSeconds));
        }
        else if (_gameplayCamera != null)
        {
            GoalAnimationProfile profile = SelectAnimation(rank);
            _cameraWork = new GoalCameraWork(
                _gameplayCamera,
                _cameraSettings,
                profile,
                _cameraPattern != null ? _cameraPattern : profile.CameraPattern,
                _cameraSwitchDelay,
                _playerMotion.LandingPosition,
                _playerMotion.LandingRotation);
        }
        else
        {
            Debug.LogError("GoalPresentation: Gameplay Camera が未設定のため、カメラを動かしません", this);
        }

        foreach (WaitingRacer waiting in _waitingHumans)
        {
            StartHuman(waiting.Data, waiting.Data.CurrentRank, waiting.Velocity);
        }

        _waitingHumans.Clear();
    }

    private RacerGoalMotion StartHuman(IReadOnlyRacerData data, int rank, Vector3 velocity)
    {
        var otherRanks = new List<int>();
        foreach (IReadOnlyRacerData racer in _raceManager.Racers)
        {
            if (racer != data && IsHuman(racer))
            {
                otherRanks.Add(racer.CurrentRank);
            }
        }

        int index = GoalLandingSlots.GetHumanIndex(rank, otherRanks);
        return StartMotion(data, SelectAnimation(rank), _playerPoints, index, velocity, standsUp: false);
    }

    private void StartCpu(IReadOnlyRacerData data, Vector3 velocity)
    {
        int index = 0;
        foreach (IReadOnlyRacerData racer in _raceManager.Racers)
        {
            if (racer == data)
            {
                break;
            }

            if (!IsHuman(racer))
            {
                index++;
            }
        }

        StartMotion(data, _cpuAnimation, _cpuPoints, index, velocity, standsUp: true);
    }

    private RacerGoalMotion StartMotion(
        IReadOnlyRacerData data,
        GoalAnimationProfile profile,
        GoalLandingPoint[] points,
        int index,
        Vector3 velocity,
        bool standsUp)
    {
        if (_motions.TryGetValue(data, out RacerGoalMotion started))
        {
            return started;
        }

        if (!GoalLandingSlots.TryGetPose(points, index, out Vector3 position, out Quaternion rotation))
        {
            Debug.LogWarning($"GoalPresentation: {data.DisplayName} の着地点がありません", this);
            return null;
        }

        if (index >= points.Length)
        {
            Debug.LogWarning($"GoalPresentation: 着地点が足りないため、{data.DisplayName} は最後の着地点の横に降ろします", this);
        }

        RacerGoalMotion motion = RacerGoalMotion.Create(data.Transform, profile, position, rotation, velocity, _fallSettings, standsUp);
        if (motion == null)
        {
            Debug.LogWarning($"GoalPresentation: {data.DisplayName} は見た目を動かせないため、ゴール演出をしません", this);
        }

        // 動かせなかった場合も入れておき、同じレーサーを2回始めないようにする。
        _motions.Add(data, motion);
        return motion;
    }

    private GoalAnimationProfile SelectAnimation(int rank)
    {
        if (_rankAnimations == null || _rankAnimations.Length == 0)
        {
            return null;
        }

        foreach (RankAnimation entry in _rankAnimations)
        {
            if (rank <= entry.MaxRank)
            {
                return entry.Profile;
            }
        }

        return _rankAnimations[_rankAnimations.Length - 1].Profile;
    }

    private static bool IsHuman(IReadOnlyRacerData data)
    {
        return data.IsPlayer ||
            (data.Transform != null && data.Transform.TryGetComponent(out ICpuHumanRacer human) && human.IsHumanRacer);
    }

    private static Vector3 GetVelocity(IReadOnlyRacerData data)
    {
        return data.Transform != null && data.Transform.TryGetComponent(out IRacerContactBody body) ? body.Velocity : Vector3.zero;
    }

    // 受けたままゴールした妨害弾・リングの画面の効果と視界反転が、演出に残らないようにする（ブースト・スタンは自分で終わる）。
    private void StopScreenEffects(Transform player)
    {
        StopBehaviour(player.GetComponentInChildren<JammerHitPresentation>());
        StopBehaviour(player.GetComponentInChildren<SpeedRingPresentation>());
        StopBehaviour(player.GetComponentInChildren<ViewFlipPresentation>());
    }

    private void StopBehaviour(MonoBehaviour behaviour)
    {
        if (behaviour != null && behaviour.enabled)
        {
            behaviour.enabled = false;
            _stoppedBehaviours.Add(behaviour);
        }
    }

    // 画面に重ねて出すCanvas、Mainカメラの前に3Dで置くミニマップ・姿勢の表示、OnGUIで描くオンラインの表示をすべて消す。世界に置いた看板など（World Space）は残す。
    // 一度消した後に他のスクリプトが出し直しても消えたままになるように、毎フレーム呼ぶ。
    private void HideGameUi()
    {
        if (!_isUiHidden)
        {
            _isUiHidden = true;
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (canvas.isRootCanvas && canvas.enabled && canvas.renderMode != RenderMode.WorldSpace)
                {
                    _hiddenCanvases.Add(canvas);
                }
            }

            foreach (NetworkRaceHud hud in FindObjectsByType<NetworkRaceHud>(FindObjectsSortMode.None))
            {
                StopBehaviour(hud);
            }

            HideObject(FindFirstObjectByType<CourseMinimapController>());
            HideObject(FindFirstObjectByType<PlayerPoseStatusUIController>());
        }

        SetCanvasesEnabled(_hiddenCanvases, false);
    }

    private void ShowGameUi()
    {
        SetCanvasesEnabled(_hiddenCanvases, true);
        _hiddenCanvases.Clear();
        foreach (GameObject hidden in _hiddenObjects)
        {
            if (hidden != null)
            {
                hidden.SetActive(true);
            }
        }

        _hiddenObjects.Clear();
        _isUiHidden = false;
    }

    private void HideObject(Component component)
    {
        if (component != null)
        {
            _hiddenObjects.Add(component.gameObject);
            component.gameObject.SetActive(false);
        }
    }

    private static void SetCanvasesEnabled(List<Canvas> canvases, bool isEnabled)
    {
        foreach (Canvas canvas in canvases)
        {
            if (canvas != null && canvas.enabled != isEnabled)
            {
                canvas.enabled = isEnabled;
            }
        }
    }

    // CPUの動きは止めず、点滅などで表示が戻っても毎フレーム隠す。
    private void HideCpuRacers()
    {
        if (!_isCpuHidden)
        {
            _isCpuHidden = true;
            foreach (IReadOnlyRacerData racer in _raceManager.Racers)
            {
                if (IsHuman(racer) || racer.Transform == null)
                {
                    continue;
                }

                foreach (Renderer renderer in racer.Transform.GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.enabled)
                    {
                        _hiddenCpuRenderers.Add(renderer);
                    }
                }

                foreach (Canvas canvas in racer.Transform.GetComponentsInChildren<Canvas>(true))
                {
                    if (canvas.enabled)
                    {
                        _hiddenCpuCanvases.Add(canvas);
                    }
                }
            }
        }

        SetCpuVisible(false);
    }

    private void SetCpuVisible(bool isVisible)
    {
        foreach (Renderer renderer in _hiddenCpuRenderers)
        {
            if (renderer != null && renderer.enabled != isVisible)
            {
                renderer.enabled = isVisible;
            }
        }

        SetCanvasesEnabled(_hiddenCpuCanvases, isVisible);
    }

    private void ApplyBackgroundBlur()
    {
        if (_gameplayCamera != null && _backgroundBlur.Enabled && _blur == null)
        {
            _blur = new GoalBackgroundBlur(_gameplayCamera, _backgroundBlur);
        }

        _blur?.Apply(_playerMotion.HipPosition, Mathf.Min(Time.deltaTime, MaxDeltaTime));
    }

    private IEnumerator ExitToResult(float delay)
    {
        if (delay > 0f)
        {
            yield return new WaitForSeconds(delay);
        }

        Exiting?.Invoke();

        // 画面を閉じる演出。最後のポーズとカメラは、シーンが変わるまで保たれる。
        var transition = FindFirstObjectByType<RaceResultTransition>();
        if (transition != null)
        {
            yield return transition.PlayExit();
        }

        SceneManager.LoadScene(SceneNames.Result);
    }

    // 見た目・カメラ・UIを元に戻す。
    private void ResetPresentation()
    {
        if (_exitCoroutine != null)
        {
            StopCoroutine(_exitCoroutine);
            _exitCoroutine = null;
        }

        foreach (RacerGoalMotion motion in _motions.Values)
        {
            motion?.Restore();
        }

        _motions.Clear();
        _waitingHumans.Clear();
        _cameraWork?.Restore();
        _cameraWork = null;
        _blur?.Restore();
        _blur = null;
        _playerMotion = null;
        _hasPlayerStarted = false;
        _hasPlayerLanded = false;
        _hasPoseCameraShown = false;
        ShowGameUi();
        SetCpuVisible(true);
        _hiddenCpuRenderers.Clear();
        _hiddenCpuCanvases.Clear();
        _isCpuHidden = false;

        foreach (MonoBehaviour behaviour in _stoppedBehaviours)
        {
            if (behaviour != null)
            {
                behaviour.enabled = true;
            }
        }

        _stoppedBehaviours.Clear();
    }

    [ContextMenu("ゴール演出を再生（Preview Rankの順位で）")]
    private void Preview()
    {
        if (!Application.isPlaying || _raceManager == null || _raceManager.PlayerData == null)
        {
            Debug.LogWarning("GoalPresentation: レースのシーンを再生してから実行してください", this);
            return;
        }

        if (_hasPlayerStarted)
        {
            Debug.LogWarning("GoalPresentation: もうゴール演出が始まっています。再生し直してから、ゴールする前に実行してください", this);
            return;
        }

        IReadOnlyRacerData player = _raceManager.PlayerData;
        StartPlayer(player, _previewRank, GetVelocity(player));
        foreach (IReadOnlyRacerData racer in _raceManager.Racers)
        {
            if (!IsHuman(racer))
            {
                StartCpu(racer, GetVelocity(racer));
            }
        }
    }
}
