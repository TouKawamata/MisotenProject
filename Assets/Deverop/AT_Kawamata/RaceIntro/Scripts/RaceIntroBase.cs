using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

// スタートの演出（全員がスタジアムの床から上昇し、Playerが最後にスタート位置へ着く）の共通部分。
// Player以外（CPU・オンラインの相手）は、床に立っているところから、1人ずつ時間をずらしてflyの姿勢で上昇する。
// スタート位置に着いたら、全員が待機の姿勢（Set upの最後の姿勢）になり、GOでTake off → flyに移る。
// Playerの動きとカメラは、継承先（RearViewRaceIntro・FrontViewRaceIntro）が決める。
// 動かすのは見た目だけ（RacerLaunchMotion）。終了・スキップ・シーンの破棄のどれでも、最後に見た目とカメラを元に戻す。
// Mainカメラの位置を決めるCameraControllerより後に動かす（同じフレームのMainカメラの位置に合わせるため）。
[DefaultExecutionOrder(300)]
public abstract class RaceIntroBase : MonoBehaviour, IRaceIntro
{
    private enum ELaunchOrder
    {
        [InspectorName("グリッド順（前から）")]
        Grid,

        [InspectorName("ばらばら")]
        Random
    }

    // Player以外の1人分の予定。
    private sealed class OtherLaunch
    {
        public RacerLaunchMotion Motion;
        public float DepartureTime;
        public bool HasDeparted;
        public bool HasStartedLanding;
    }

    // 読み込み直後などの長いフレームで、演出が飛ばないようにする上限（秒）。
    private const float MaxDeltaTime = 0.1f;

    // 到着の間隔に対する、ゆらぎの最大の割合（0.5以上だと、順番が入れ替わることがある）。
    private const float MaxJitterRate = 0.45f;

    [Header("参照")]
    [SerializeField] private RaceManager _raceManager;

    [Tooltip("演出用のカメラ。雲を映すため、タグはCinematicCameraにする")]
    [SerializeField] private Camera _introCamera;

    [Tooltip("レース中のカメラ（PlayerのMainカメラ）")]
    [SerializeField] private Camera _gameplayCamera;

    [Header("開始位置")]
    [Tooltip("スタジアムの床の高さ（ワールド座標のY）")]
    [SerializeField] private float _floorHeight;

    [Tooltip("Player以外が、スタート位置の真下からどれだけ後ろで待つか（m）。大きいほど、斜めに飛んで上がってくる")]
    [Min(0f)]
    [SerializeField] private float _otherBackDistance = 3f;

    [Header("Player以外の上昇")]
    [SerializeField] private ELaunchOrder _launchOrder = ELaunchOrder.Random;

    [Tooltip("最初の1人が上がり始める時刻（秒）")]
    [Min(0f)]
    [SerializeField] private float _otherFirstDeparture = 0.6f;

    [Tooltip("1人が床からスタート位置に着くまでの秒数")]
    [Min(0.1f)]
    [SerializeField] private float _otherAscentSeconds = 2.8f;

    [Tooltip("到着の間隔のゆらぎ（0＝等間隔、1＝最大）")]
    [Range(0f, 1f)]
    [SerializeField] private float _otherTimingJitter = 0.7f;

    [Tooltip("Player以外の全員が、Playerの到着より何秒以上前に着くか（Playerが必ず最後になる）")]
    [Min(0f)]
    [SerializeField] private float _playerLastMargin = 0.5f;

    [Tooltip("上昇中に機首を上げる角度（度）")]
    [SerializeField] private float _otherPitchAngle = 35f;

    [Header("Playerの上昇")]
    [Tooltip("床で立っている秒数")]
    [Min(0f)]
    [SerializeField] private float _idleSeconds = 1f;

    [Tooltip("床から上がり終わるまでの秒数")]
    [Min(0.1f)]
    [SerializeField] private float _ascentSeconds = 4.5f;

    [Tooltip("上昇の進み方（横＝時間、縦＝高さの割合）")]
    [SerializeField] private AnimationCurve _ascentCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Tooltip("上昇中に左右へふらつく幅（m）。空中に慣れていない感じを出す。0なら、まっすぐ上がる")]
    [Min(0f)]
    [SerializeField] private float _swayWidth = 0.9f;

    [Tooltip("上昇中に左右へふらつく回数")]
    [Min(0f)]
    [SerializeField] private float _swayCount = 2f;

    [Tooltip("ふらつくときに体が傾く角度（度）")]
    [SerializeField] private float _swayTiltAngle = 8f;

    [Header("Playerの上昇中のモーション（Set up）")]
    [Tooltip("上がり始めてから、腕を開くまでの秒数")]
    [Min(0.01f)]
    [SerializeField] private float _armsOpenSeconds = 1.1f;

    [Tooltip("腕を開いてふらつく間、開いている区間を片道何秒で往復するか（目安。上昇の秒数に合わせて少し変わる）")]
    [Min(0.1f)]
    [SerializeField] private float _wobbleSeconds = 0.8f;

    [Tooltip("腕を下ろすのにかける秒数")]
    [Min(0.01f)]
    [SerializeField] private float _armsCloseSeconds = 0.9f;

    [Tooltip("上がり終わる何秒前に、腕を下ろし終えるか")]
    [Min(0f)]
    [SerializeField] private float _stableSeconds = 0.3f;

    [Tooltip("Set upの中で、腕を開いている区間（0＝最初、1＝最後）。ここを往復して、上昇の終わり近くまで延ばす")]
    [SerializeField] private Vector2 _armsOpenRange = new Vector2(0.27f, 0.51f);

    [Tooltip("Set upの中で、腕を下ろし終える位置（0＝最初、1＝最後）")]
    [Range(0f, 1f)]
    [SerializeField] private float _armsClosedRate = 0.7f;

    [Header("姿勢の切り替え")]
    [Tooltip("床に立っている間、足裏の炎を消す（全員）")]
    [SerializeField] private bool _hideFlamesWhileIdle = true;

    [Tooltip("立ち姿からflyの姿勢に移る秒数")]
    [Min(0f)]
    [SerializeField] private float _flyFadeSeconds = 0.4f;

    [Tooltip("flyの姿勢から待機の姿勢に移る秒数。スタート位置に着くときに、ちょうど移り終わる")]
    [Min(0f)]
    [SerializeField] private float _landingFadeSeconds = 0.5f;

    [Header("スキップ")]
    [SerializeField] private bool _skipWithSpace = true;

    private readonly List<OtherLaunch> _others = new List<OtherLaunch>();

    private RacerLaunchMotion _player;
    private ScreenTransition _openingTransition;
    private float _time;
    private bool _isPlaying;
    private bool _isFinished;
    private bool _isSkipRequested;
    private bool _hasPlayerLaunched;
    private bool _isGameplayViewPending;

    // 演出の途中でMainカメラ（一人称）に切り替えたとき。スキップ・シーンの破棄で切り替えたときも、再生ごとに1回だけ呼ぶ。
    public event System.Action GameplayViewShown;

    // 演出全体の長さ（秒）。
    protected abstract float Duration { get; }

    // Playerがスタート位置に着く時刻（秒）。他の全員は、これより前に着く。
    protected abstract float PlayerArrivalTime { get; }

    // Playerが上がり終わる位置（スタート位置、またはその手前）。
    protected abstract Vector3 PlayerAscentEndPosition { get; }

    protected RacerLaunchMotion Player => _player;

    protected Camera IntroCamera => _introCamera;

    protected Camera GameplayCamera => _gameplayCamera;

    protected float FlyFadeSeconds => _flyFadeSeconds;

    protected float LandingFadeSeconds => _landingFadeSeconds;

    protected float AscentStartTime => _idleSeconds;

    protected float AscentEndTime => _idleSeconds + _ascentSeconds;

    // 演出の始めに1回呼ぶ。
    protected abstract void OnIntroStarted();

    // 毎フレーム、上昇の更新の後に呼ぶ。timeは演出の始めからの秒数。
    protected abstract void UpdateIntro(float time, float deltaTime);

    // 演出の終わり（スキップ・シーンの破棄でも呼ぶ）。
    protected virtual void OnIntroEnded()
    {
    }

    // UIのボタンからも呼べる。
    public void Skip()
    {
        if (_isPlaying)
        {
            _isSkipRequested = true;
        }
    }

    public async UniTask PlayAsync(CancellationToken token)
    {
        if (_isPlaying || !Prepare())
        {
            return;
        }

        token.ThrowIfCancellationRequested();

        _time = 0f;
        _isFinished = false;
        _isSkipRequested = false;
        _hasPlayerLaunched = false;
        _isGameplayViewPending = true;
        _isPlaying = true;

        // 前のシーンからの画面トランジションが明けるまでは、時間を進めない（床に立っているところが隠れないように）。
        _openingTransition = ScreenTransition.FindBeforeReveal();

        try
        {
            _player.PlayStand();
            _player.SetFlamesHidden(_hideFlamesWhileIdle);
            foreach (OtherLaunch other in _others)
            {
                other.Motion.PlayStand();
                other.Motion.SetFlamesHidden(_hideFlamesWhileIdle);
            }

            OnIntroStarted();
            UpdateAll(0f);
            ShowIntroCamera(true);

            await UniTask.WaitUntil(() => _isFinished || _isSkipRequested, cancellationToken: token);

            // 途中でスキップしても、全員を待機の姿勢にする。
            _player.PlaySetUpEnd();
            foreach (OtherLaunch other in _others)
            {
                other.Motion.PlaySetUpEnd();
            }
        }
        finally
        {
            _isPlaying = false;
            _player.Restore();
            foreach (OtherLaunch other in _others)
            {
                other.Motion.Restore();
            }

            ShowIntroCamera(false);
            OnIntroEnded();
        }
    }

    protected virtual void Awake()
    {
        SetCameraEnabled(_introCamera, false);
    }

    private void Update()
    {
        // ポーズ中のSpaceでは、スキップしない。
        if (_isPlaying && _skipWithSpace && Time.timeScale > 0f && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            Skip();
        }
    }

    private void LateUpdate()
    {
        if (!_isPlaying || _isFinished)
        {
            return;
        }

        float deltaTime = IsWaitingForScreen() ? 0f : Mathf.Min(Time.deltaTime, MaxDeltaTime);
        _time += deltaTime;
        UpdateAll(deltaTime);
        _isFinished = _time >= Duration;
    }

    // 演出用のカメラとMainカメラを切り替える。AudioListenerが2つ同時に有効にならないように、先に片方を切る。
    protected void ShowIntroCamera(bool isIntro)
    {
        SetCameraEnabled(isIntro ? _gameplayCamera : _introCamera, false);
        SetCameraEnabled(isIntro ? _introCamera : _gameplayCamera, true);

        if (!isIntro && _isGameplayViewPending)
        {
            _isGameplayViewPending = false;
            GameplayViewShown?.Invoke();
        }
    }

    // スタート位置の向きを水平にしたもの（床に立っているときの向き）。
    protected Quaternion GetLevelRotation(RacerLaunchMotion motion)
    {
        Vector3 forward = Vector3.ProjectOnPlane(motion.GridRotation * Vector3.forward, Vector3.up);
        return forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward, Vector3.up) : motion.GridRotation;
    }

    protected static float Ease(float rate)
    {
        return Mathf.SmoothStep(0f, 1f, rate);
    }

    private bool Prepare()
    {
        if (_raceManager == null || _introCamera == null || _gameplayCamera == null || _introCamera == _gameplayCamera)
        {
            Debug.LogError($"{GetType().Name}: Race Manager / Intro Camera / Gameplay Camera を確認してください。スタートの演出は再生しません", this);
            return false;
        }

        _player = null;
        var others = new List<RacerLaunchMotion>();
        foreach (IReadOnlyRacerData racer in _raceManager.Racers)
        {
            RacerLaunchMotion motion = RacerLaunchMotion.Create(racer.Transform);
            if (motion == null)
            {
                continue;
            }

            if (racer.IsPlayer)
            {
                _player = motion;
            }
            else
            {
                others.Add(motion);
            }
        }

        if (_player == null)
        {
            Debug.LogError($"{GetType().Name}: Playerのキャラクターモデルが見つからないため、スタートの演出は再生しません", this);
            return false;
        }

        ScheduleOthers(others);
        return true;
    }

    // Player以外の到着の時刻を決める。Racersの並びは、Player以外はグリッドの前から順。
    private void ScheduleOthers(List<RacerLaunchMotion> motions)
    {
        _others.Clear();
        if (_launchOrder == ELaunchOrder.Random)
        {
            for (int i = motions.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (motions[i], motions[j]) = (motions[j], motions[i]);
            }
        }

        float lastArrival = Mathf.Max(0f, PlayerArrivalTime - _playerLastMargin);
        float firstArrival = Mathf.Min(_otherFirstDeparture + _otherAscentSeconds, lastArrival);
        float interval = motions.Count > 1 ? (lastArrival - firstArrival) / (motions.Count - 1) : 0f;
        for (int i = 0; i < motions.Count; i++)
        {
            float jitter = Random.Range(-MaxJitterRate, MaxJitterRate) * _otherTimingJitter * interval;
            float arrival = Mathf.Clamp(firstArrival + interval * i + jitter, firstArrival, lastArrival);
            _others.Add(new OtherLaunch { Motion = motions[i], DepartureTime = arrival - _otherAscentSeconds });
        }
    }

    private bool IsWaitingForScreen()
    {
        if (_openingTransition == null)
        {
            return false;
        }

        if (_openingTransition.State != ScreenTransition.TransitionState.Idle)
        {
            return true;
        }

        _openingTransition = null;
        return false;
    }

    private void UpdateAll(float deltaTime)
    {
        foreach (OtherLaunch other in _others)
        {
            UpdateOther(other);
        }

        if (_time <= AscentEndTime)
        {
            UpdatePlayerAscent();
        }

        UpdateIntro(_time, deltaTime);
    }

    private void UpdateOther(OtherLaunch other)
    {
        if (!other.HasDeparted && _time >= other.DepartureTime)
        {
            other.HasDeparted = true;
            other.Motion.FadeToFly(_flyFadeSeconds);
            other.Motion.SetFlamesHidden(false);
        }

        if (!other.HasStartedLanding && _time >= other.DepartureTime + _otherAscentSeconds - _landingFadeSeconds)
        {
            other.HasStartedLanding = true;
            other.Motion.FadeToSetUpEnd(_landingFadeSeconds);
        }

        float rate = Mathf.Clamp01((_time - other.DepartureTime) / _otherAscentSeconds);
        Quaternion levelRotation = GetLevelRotation(other.Motion);
        Vector3 end = other.Motion.GridPosition;
        Vector3 start = end - levelRotation * Vector3.forward * _otherBackDistance;
        start.y = _floorHeight;

        // 機首は、上がる勢いに合わせて上げ、着くときに戻す。
        float pitch = -_otherPitchAngle * Mathf.Sin(rate * Mathf.PI);
        Quaternion rotation = Quaternion.Slerp(levelRotation, other.Motion.GridRotation, rate) * Quaternion.AngleAxis(pitch, Vector3.right);
        other.Motion.SetPose(Vector3.Lerp(start, end, Ease(rate)), rotation);
    }

    // 床に立つ → ふらつきながら上がる。
    private void UpdatePlayerAscent()
    {
        if (!_hasPlayerLaunched && _time >= AscentStartTime)
        {
            _hasPlayerLaunched = true;
            _player.SetFlamesHidden(false);
        }

        _player.SetSetUpPose(GetSetUpRate(Mathf.Max(0f, _time - AscentStartTime)));

        float rate = Mathf.Clamp01((_time - AscentStartTime) / _ascentSeconds);
        Vector3 end = PlayerAscentEndPosition;
        Vector3 start = new Vector3(end.x, _floorHeight, end.z);
        Quaternion levelRotation = GetLevelRotation(_player);

        // ふらつきは、上がり始めと終わりで0になるようにする。
        float sway = Mathf.Sin(rate * Mathf.PI * 2f * _swayCount) * Mathf.Sin(rate * Mathf.PI);
        Vector3 position = Vector3.Lerp(start, end, _ascentCurve.Evaluate(rate)) + levelRotation * Vector3.right * (sway * _swayWidth);
        Quaternion rotation = Quaternion.Slerp(levelRotation, _player.GridRotation, rate) * Quaternion.AngleAxis(-sway * _swayTiltAngle, Vector3.forward);
        _player.SetPose(position, rotation);
    }

    // 上がり始めてからの秒数を、Set upの再生位置（0〜1）に直す。
    // 腕を開く → 開いている区間を往復する → 腕を下ろす → 安定。つなぎ目で速さが0になるので、動きは飛ばない。
    private float GetSetUpRate(float elapsed)
    {
        // 上昇が短くて全部入らないときは、同じ割合で速める。
        float minSeconds = _armsOpenSeconds + _wobbleSeconds + _armsCloseSeconds + _stableSeconds;
        float scale = Mathf.Min(1f, _ascentSeconds / minSeconds);
        float openSeconds = _armsOpenSeconds * scale;
        float closeSeconds = _armsCloseSeconds * scale;
        float closeStart = _ascentSeconds - _stableSeconds * scale - closeSeconds;

        if (elapsed < openSeconds)
        {
            return Mathf.Lerp(0f, _armsOpenRange.x, Ease(elapsed / openSeconds));
        }

        if (elapsed < closeStart)
        {
            // 最後に区間の終わりで止まるように、片道の回数は奇数にする。
            float holdSeconds = closeStart - openSeconds;
            int passCount = Mathf.Max(0, Mathf.RoundToInt((holdSeconds / (_wobbleSeconds * scale) - 1f) * 0.5f)) * 2 + 1;
            float pass = Mathf.PingPong((elapsed - openSeconds) / holdSeconds * passCount, 1f);
            return Mathf.Lerp(_armsOpenRange.x, _armsOpenRange.y, Ease(pass));
        }

        // 腕を下ろし終えた後の姿勢は、Set upの最後とほぼ同じ。
        return Mathf.Lerp(_armsOpenRange.y, _armsClosedRate, Ease((elapsed - closeStart) / closeSeconds));
    }

    private static void SetCameraEnabled(Camera targetCamera, bool isEnabled)
    {
        // シーンの破棄で、先に無くなっていることがある。
        if (targetCamera == null)
        {
            return;
        }

        targetCamera.enabled = isEnabled;
        if (targetCamera.TryGetComponent(out AudioListener listener))
        {
            listener.enabled = isEnabled;
        }
    }
}
