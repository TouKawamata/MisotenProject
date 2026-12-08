using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using VContainer.Unity;

// レース全体（スタートグリッドへの配置 → スタートの演出（IRaceIntro、任意）→ カウントダウン → 走行 → ゴール → レース終了）を統括する。
// 状態遷移と「いつ何をするか」の指示だけを持ち、配置の計算はStartGrid、進行度・順位・ゴール判定はRaceProgressTracker、
// 通常の接触（ブーストなし）の食い込みの押し戻しはRacerContactResolverへ任せる。
// 各RacerのTickはここから呼ぶ（カウントダウン中はTickを呼ばないことで移動不可にする）。
// UI・演出は直接触らず、イベントを出すだけにする。Initialize/Start/Tick/DisposeはGameLifetimeScope（VContainer）から呼び出される。
public class RaceManager : MonoBehaviour, IInitializable, IStartable, ITickable, IDisposable
{
    private const int PlayerRacerId = 0;
    private const string PlayerDisplayName = "Player";

	[SerializeField] private PlayerManager _playerManager;
    [SerializeField] private CourseSpline _courseSpline;

    [Tooltip("分岐のあるコースにするときに入れる（本線はCourse Splineと同じものにする）。参加者ごとにルートを作って渡す。未設定なら、Course Splineの1本道で走る")]
    [SerializeField] private CourseNetwork _courseNetwork;

    [SerializeField] private RaceSettings _settings;

    [Header("CPU")]
    [Tooltip("Player以外の参加者（IRacerを実装したコンポーネントを持つGameObject）。Playerのグリッド番号を飛ばして、空いているグリッドに上から順に並べる")]
    [SerializeField] private GameObject[] _cpuRacers;

    [Header("通常の接触")]
    [Tooltip("ブーストなしの接触で、レーサーどうしの食い込みを押し戻す設定。未設定なら押し戻さない（重なったまま走る）")]
    [SerializeField] private RacerContactProfile _contactProfile;

    [Header("スタートの演出")]
    [Tooltip("配置の後・カウントダウンの前に再生する演出（IRaceIntroを実装したコンポーネント）。未設定なら、すぐカウントダウンを始める")]
    [SerializeField] private MonoBehaviour _intro;

    [Header("デバッグ")]
    [SerializeField] private bool _showDebugLogs = true;

    private readonly List<RacerEntry> _entries = new List<RacerEntry>();
    private readonly List<IReadOnlyRacerData> _racerDataList = new List<IReadOnlyRacerData>();
    private readonly List<RacerData> _newlyFinished = new List<RacerData>();

    private StartGrid _startGrid;
    private RaceProgressTracker _progressTracker;
    private RacerContactResolver _contactResolver;
    private RacerEntry _playerEntry;
    private int _playerGridIndex; // RaceSettingsのPlacePlayerLastを反映した、実際のPlayerのグリッド番号
    private IRaceIntro _raceIntro;
    private CancellationTokenSource _cancellationTokenSource;

    // 再開のカウントダウンだけを止めるためのもの（_cancellationTokenSourceとつないであり、シーンを捨てたときも止まる）。動いていないときはnull。
    private CancellationTokenSource _resumeCountdownCancellationTokenSource;
    private bool _isInitialized;
    private int _lastPlayerRank;

    // OverrideParticipantsで決めたPlayerのグリッド番号。-1なら、RaceSettingsの設定を使う。
    private int _playerGridIndexOverride = -1;

    // OverrideParticipantsでPlayerのグリッド番号に負の数を渡したとき：Playerなしで動かす（オンライン対戦のサーバー用）。
    private bool _isPlayerless;

    // SetPlayerFinishGateで決めた、Playerのゴールを通知してよいかの条件。nullなら、ゴールしたらすぐ通知する。
    private Func<bool> _playerFinishGate;

    // ゴールしたが、まだ通知していないPlayer（条件がそろうのを待っている間だけ入る）。
    private RacerData _pendingPlayerFinish;

    // カウントが変わったとき（3, 2, 1, …）。0はGO。レースの途中から再開するときのカウントダウンでも出る。
    public event Action<int> CountdownChanged;

    // GOの瞬間。
    public event Action RaceStarted;

    // 各Racerがゴールしたとき。
    public event Action<IReadOnlyRacerData> RacerFinished;

    // レース終了（全員ゴール、またはPlayerのゴールから一定時間後）。
    public event Action RaceFinished;

    public ERaceState State { get; private set; } = ERaceState.Ready;

    // GOからの経過時間（秒）。Time.timeではなく自前で積み上げる（将来ポーズを入れてもズレないように）。
    public float ElapsedTime { get; private set; }

    // レースの途中から再開するカウントダウンの最中か。ポーズメニューは、この間にEscで開かないようにする。
    public bool IsResumeCountdownRunning => _resumeCountdownCancellationTokenSource != null;

    public float GoalDistance =>_progressTracker != null ? _progressTracker.GoalDistance : 0f;

    public IReadOnlyList<IReadOnlyRacerData> Racers => _racerDataList;

    // Initialize前はnull。
    public IReadOnlyRacerData PlayerData => _playerEntry?.Data;

    public void Initialize()
    {
        if ((!_isPlayerless && _playerManager == null) || _courseSpline == null || _settings == null)
        {
            Debug.LogError("RaceManager: PlayerManager / CourseSpline / RaceSettings が未設定です", this);
            return;
        }

        // 全員のRacerDataのリストを先に渡す（同じリストなので、この後に加わる参加者も見える。妨害弾の標的探しに使う）。
        if (!_isPlayerless)
        {
            _playerManager.SetRacers(_racerDataList);
            _playerManager.Initialize();
        }

        _entries.Clear();
        _racerDataList.Clear();
        if (_isPlayerless)
        {
            _playerGridIndex = -1;
        }
        else if (_playerGridIndexOverride >= 0)
        {
            _playerGridIndex = _playerGridIndexOverride;
        }
        else
        {
            _playerGridIndex = _settings.PlacePlayerLast ? CountJoinableCpus() : _settings.PlayerGridIndex;
        }
        if (_isPlayerless)
        {
            _playerEntry = null;
        }
        else
        {
            _playerEntry = new RacerEntry(_playerManager, new RacerData(PlayerRacerId, true, PlayerDisplayName, _playerManager.Transform), _playerGridIndex);
            AddEntry(_playerEntry);
        }
        AddCpuEntries();
        SetupCourseRoutes();

        _startGrid = new StartGrid(_courseSpline, _settings);
        _progressTracker = new RaceProgressTracker(_courseSpline);
        SetupContactResolver();
        SetupIntro();
        _cancellationTokenSource = new CancellationTokenSource();
        State = ERaceState.Ready;
        _isInitialized = true;
    }

    // オンライン対戦用（AT_Miyata/Network の NetworkRaceBootstrapper から呼ぶ）。Initializeの前に、Playerのグリッド番号と、
    // CPUの欄（Player以外の参加者。オンラインでは相手のプレイヤー）を差し替える。呼ばなければ、RaceSettings・Inspectorの設定のまま。
    // playerGridIndexに負の数を渡すと、Playerなしで動かす（サーバー用）：PlayerのInitializeを呼ばず、PlayerDataはnull、
    // CPUの欄の参加者は0番のグリッドから順に並び、レースは全員がゴールしたら終わる。
    public void OverrideParticipants(int playerGridIndex, GameObject[] otherRacers)
    {
        if (_isInitialized)
        {
            Debug.LogError("RaceManager: OverrideParticipants はInitializeの前に呼んでください（反映されません）", this);
            return;
        }

        _isPlayerless = playerGridIndex < 0;
        _playerGridIndexOverride = _isPlayerless ? -1 : playerGridIndex;
        _cpuRacers = otherRacers;
    }

    // オンライン対戦用（AT_Miyata/Network の NetworkRaceBootstrapper が、シーンの物を自分で探すために読む）。
    public PlayerManager PlayerManager => _playerManager;

    public IReadOnlyList<GameObject> CpuRacers => _cpuRacers ?? Array.Empty<GameObject>();

    public MonoBehaviour Intro => _intro;

    // オンライン対戦用。Initializeの前に、スタートの演出を差し替える（NetworkRaceStartGate。元の演出はその中から再生する）。
    public void OverrideIntro(MonoBehaviour intro)
    {
        if (_isInitialized)
        {
            Debug.LogError("RaceManager: OverrideIntro はInitializeの前に呼んでください（反映されません）", this);
            return;
        }

        _intro = intro;
    }

    // オンライン対戦用。Playerがゴールしても、canAnnounceがtrueを返すまでRacerFinished（ゴールの演出・記録）を出さない。
    // 相手の画面上の位置は通信の分だけ遅れているので、僅差のときは、サーバーが順位を確定するまで待つ。nullを渡すと待たない。
    public void SetPlayerFinishGate(Func<bool> canAnnounce)
    {
        _playerFinishGate = canAnnounce;
    }

    // オンライン対戦用。racerObjectの参加者を、finishTime（GOからの秒数）でゴールしたことにする。順位はタイム順に並べ直す。
    // まだゴールしていなければRacerFinishedを出す。ゴール済みならタイムだけ直す（画面上のゴールは通信の分だけ遅れて見えるため）。
    public void ConfirmRacerFinish(GameObject racerObject, float finishTime)
    {
        if (!_isInitialized || racerObject == null)
        {
            return;
        }

        foreach (RacerEntry entry in _entries)
        {
            if (!(entry.Racer is Component component) || component.gameObject != racerObject)
            {
                continue;
            }

            RacerData data = entry.Data;
            bool wasFinished = data.IsFinished;
            data.IsFinished = true;
            data.FinishTime = finishTime;
            data.CourseProgress = 1f;
            _progressTracker.UpdateRanking(_entries);

            if (!wasFinished)
            {
                RacerFinished?.Invoke(data);
            }

            Log($"ゴールを確定 {data.DisplayName} {data.CurrentRank}位 タイム {finishTime:F2}秒");
            return;
        }

        Debug.LogWarning($"RaceManager: ConfirmRacerFinish：{racerObject.name} は参加者ではありません", racerObject);
    }

    // InitializeはLifetimeScopeのAwake内で呼ばれ、CourseSplineの距離テーブルがまだ無い可能性があるため、
    // 配置とカウントダウンは全Awakeが終わった後のStartから始める。
    // MonoBehaviourのStartメッセージとして二重に呼ばれないよう、明示的なインターフェイス実装にする。
    void IStartable.Start()
    {
        if (!_isInitialized)
        {
            return;
        }

        StartSequenceAsync(_cancellationTokenSource.Token).Forget();
    }

    public void Tick()
    {
        if (!_isInitialized)
        {
            return;
        }

        float dt = Time.deltaTime;
        switch (State)
        {
            case ERaceState.Racing:
                ElapsedTime += dt;
                UpdateGoalStop(dt);
                TickRacers(dt);
                _contactResolver?.Resolve(dt);
                _progressTracker.UpdateProgress(_entries);
                CheckFinish();
                LogPlayerRankChange();
                CheckRaceEnd();
                break;

            case ERaceState.Finished:
                // ゴール後の停止までの区間。順位・タイムは確定済みなので動かすだけ。
                UpdateGoalStop(dt);
                TickRacers(dt);
                _contactResolver?.Resolve(dt);
                break;
        }
    }

    public void Dispose()
    {
        if (_cancellationTokenSource == null)
        {
            return;
        }

        _cancellationTokenSource.Cancel();
        _cancellationTokenSource.Dispose();
        _cancellationTokenSource = null;
    }

    private void AddEntry(RacerEntry entry)
    {
        _entries.Add(entry);
        _racerDataList.Add(entry.Data);
    }

    // 参加できるCPU（未設定でなく、IRacerを持つ）の数。Playerを一番後ろに置くとき、そのグリッド番号に使う。
    // 判定はAddCpuEntriesと同じにする（ずれるとPlayerの後ろに空きができる）。ログはAddCpuEntries側で出す。
    private int CountJoinableCpus()
    {
        if (_cpuRacers == null)
        {
            return 0;
        }

        int count = 0;
        foreach (GameObject cpuObject in _cpuRacers)
        {
            if (cpuObject != null && cpuObject.TryGetComponent(out IRacer _))
            {
                count++;
            }
        }

        return count;
    }

    // CPUはPlayerのグリッド番号を飛ばして、0番から順に空いているグリッドへ割り当てる。RacerIdは1から振る。
    // CPUManagerは、Playerと同じくここで初期化する（DummyRacerは自分のStartで初期化するので呼ばない）。
    private void AddCpuEntries()
    {
        if (_cpuRacers == null)
        {
            return;
        }

        int gridIndex = 0;
        int racerId = PlayerRacerId + 1;
        foreach (GameObject cpuObject in _cpuRacers)
        {
            if (cpuObject == null)
            {
                Debug.LogWarning("RaceManager: CPUの欄に未設定の要素があるため、飛ばします", this);
                continue;
            }

            if (!cpuObject.TryGetComponent(out IRacer racer))
            {
                Debug.LogError($"RaceManager: {cpuObject.name} にIRacerを実装したコンポーネントが無いため、参加させません", cpuObject);
                continue;
            }

            // 全員のRacerDataのリストを先に渡す（同じリストなので、この後に加わる参加者も見える）。
            if (racer is CPUManager cpu)
            {
                cpu.SetRacers(_racerDataList);
                cpu.Initialize();
            }

            if (gridIndex == _playerGridIndex)
            {
                gridIndex++;
            }

            AddEntry(new RacerEntry(racer, new RacerData(racerId, false, cpuObject.name, racer.Transform), gridIndex));
            gridIndex++;
            racerId++;
        }
    }

    // 分岐のあるコースなら、参加者（PlayerManager・CPUManager）ごとにルートを作って渡す。DummyRacerなどは本線のまま。
    private void SetupCourseRoutes()
    {
        if (_courseNetwork == null)
        {
            return;
        }

        if (_courseNetwork.MainSpline != _courseSpline)
        {
            Debug.LogError("RaceManager: Course Network の Main Spline が Course Spline と違うため、分岐を使いません（1本道で走ります）", this);
            return;
        }

        foreach (RacerEntry entry in _entries)
        {
            if (entry.Racer is RacerManagerBase racer)
            {
                racer.SetCourseRoute(_courseNetwork.CreateRoute());
            }
        }
    }

    // IRacerContactBodyを実装している参加者だけを、通常の接触の押し戻しの対象にする。
    private void SetupContactResolver()
    {
        _contactResolver = null;
        if (_contactProfile == null)
        {
            Debug.LogWarning("RaceManager: Contact Profile が未設定のため、通常の接触の押し戻しは行いません", this);
            return;
        }

        _contactResolver = new RacerContactResolver(_courseSpline, _contactProfile);
        foreach (RacerEntry entry in _entries)
        {
            if (entry.Racer is IRacerContactBody body)
            {
                _contactResolver.Add(body);
            }
        }
    }

    // Unityはインターフェイスを直接Inspectorに出せないため、MonoBehaviourで受けてIRaceIntroか確かめる。
    private void SetupIntro()
    {
        _raceIntro = null;
        if (_intro == null)
        {
            return;
        }

        _raceIntro = _intro as IRaceIntro;
        if (_raceIntro == null)
        {
            Debug.LogError($"RaceManager: Intro（{_intro.GetType().Name}）がIRaceIntroを実装していないため、スタートの演出は再生しません", this);
        }
    }

    private async UniTaskVoid StartSequenceAsync(CancellationToken token)
    {
        SetupGoalDistance();
        PlaceRacers();

        // スタートの演出。終わるまでStateはReadyのまま（RacerのTickを呼ばないので、配置された位置から動かない）。
        if (_raceIntro != null)
        {
            Log("スタートの演出を再生");
            bool isIntroCanceled = await _raceIntro.PlayAsync(token).SuppressCancellationThrow();
            if (isIntroCanceled)
            {
                return;
            }
        }

        State = ERaceState.Countdown;

        bool isCountdownCanceled = await CountdownAsync(token);
        if (isCountdownCanceled)
        {
            return;
        }

        ElapsedTime = 0f;
        State = ERaceState.Racing;
        RaceStarted?.Invoke();
        Log("GO");
    }

    // ポーズから、その場でカウントダウンしてからレースに戻す（カメラ接続が切れてキャリブレーションした後など）。
    // カウントダウンの間はゲームの時間を止める（Time.timeScale = 0）。Racerだけでなく、妨害弾・ギミックなども止まったまま待つ。
    // カウントは実時間で数え、GOでTime.timeScaleを1に戻して走行に戻す。ポーズメニューはtimeScaleを0のままにして呼べばよい。
    // 走行中に呼ばれたときだけ動く。カウントダウンの間はStateをCountdownにする（RacerのTickも呼ばない）。
    // ElapsedTimeは止めている間は進まない。RaceStartedは出さない（レースの最初ではないため）。
    // スタートの演出・最初のカウントダウンの途中・ゴール後・カウントダウン中に呼ばれたときは、何もしない。
    public async UniTask ResumeWithCountdownAsync()
    {
        // Dispose後（シーンを捨てている途中）は_cancellationTokenSourceがnullなので、何もしない。
        if (!_isInitialized || _cancellationTokenSource == null || IsResumeCountdownRunning || State != ERaceState.Racing)
        {
            return;
        }

        var resumeCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_cancellationTokenSource.Token);
        _resumeCountdownCancellationTokenSource = resumeCancellationTokenSource;
        Time.timeScale = 0f;
        State = ERaceState.Countdown;
        Log("レースの途中から再開するカウントダウン");

        try
        {
            bool isCanceled = await CountdownAsync(resumeCancellationTokenSource.Token, true);
            if (isCanceled)
            {
                // CancelResumeCountdownで止めたとき：走行中に戻すが、timeScaleは0のまま（ポーズしたまま）にする。
                // シーンを捨てたときもここに来るが、そのときはStateを戻しても害はない。
                State = ERaceState.Racing;
                Log("再開のカウントダウンを中止");
                return;
            }

            Time.timeScale = 1f;
            State = ERaceState.Racing;
            Log("再開");
        }
        finally
        {
            _resumeCountdownCancellationTokenSource = null;
            resumeCancellationTokenSource.Dispose();
        }
    }

    // 再開のカウントダウンの途中で止める（カウントダウン中にまたカメラ接続が切れて、ポーズメニューを開き直すときなど）。
    // ゲームの時間は止めたまま（timeScale = 0）で走行中の状態に戻すので、もう一度ResumeWithCountdownAsyncを呼べる。
    public void CancelResumeCountdown()
    {
        _resumeCountdownCancellationTokenSource?.Cancel();
    }

    // ポーズメニューができるまでの動作確認用。再生中にInspectorの右クリックメニューから呼ぶ。
    [ContextMenu("Resume With Countdown (Play Mode)")]
    private void ResumeWithCountdownFromContextMenu()
    {
        ResumeWithCountdownAsync().Forget();
    }

    // 動作確認用。中止するとtimeScaleが0のまま止まるので、もう一度Resume With Countdownを選ぶと再開する。
    [ContextMenu("Cancel Resume Countdown (Play Mode)")]
    private void CancelResumeCountdownFromContextMenu()
    {
        CancelResumeCountdown();
    }

    // CountdownSecondsから1まで1秒ごとに数え、最後に0（GO）を出す。キャンセルされたらtrueを返す。
    // isRealtimeがfalseなら通常の時間で数える（Time.timeScaleが0の間は止まる）。trueなら実時間で数える（timeScaleが0でも進む）。
    private async UniTask<bool> CountdownAsync(CancellationToken token, bool isRealtime = false)
    {
        for (int count = _settings.CountdownSeconds; count > 0; count--)
        {
            CountdownChanged?.Invoke(count);
            Log($"カウントダウン {count}");

            bool isCanceled = await UniTask.Delay(TimeSpan.FromSeconds(1), ignoreTimeScale: isRealtime, cancellationToken: token).SuppressCancellationThrow();
            if (isCanceled)
            {
                return true;
            }
        }

        CountdownChanged?.Invoke(0);
        return false;
    }

    private void SetupGoalDistance()
    {
        float goalDistance = _courseSpline.TotalLength - _settings.GoalDistanceFromEnd;
        if (goalDistance <= _settings.StartDistance)
        {
            Debug.LogWarning($"RaceManager: ゴール距離（{goalDistance:F1}m）がスタート距離（{_settings.StartDistance:F1}m）以下です。コース長（{_courseSpline.TotalLength:F1}m）とRaceSettingsを見直してください", this);
        }

        _progressTracker.SetGoalDistance(goalDistance);
        WarnBranchesBeyondGoal(goalDistance);
    }

    // 合流点がゴールより先にある分岐は、分岐を走るとゴールの判定が本線と合わなくなるので知らせる。
    private void WarnBranchesBeyondGoal(float goalDistance)
    {
        if (_courseNetwork == null || _courseNetwork.MainSpline != _courseSpline)
        {
            return;
        }

        _courseNetwork.EnsureBuilt();
        foreach (CourseBranch branch in _courseNetwork.Branches)
        {
            if (branch.MergeDistance >= goalDistance)
            {
                Debug.LogWarning($"RaceManager: 分岐 {branch.name} の合流点（{branch.MergeDistance:F1}m）がゴール（{goalDistance:F1}m）より先にあります。ゴールより手前で本線に合流させてください", branch);
            }
        }
    }

    private void PlaceRacers()
    {
        foreach (RacerEntry entry in _entries)
        {
            _startGrid.GetPose(entry.GridIndex, out Vector3 position, out Quaternion rotation);
            entry.Racer.PlaceAt(position, rotation);
            entry.Data.ResetProgress();
            Log($"配置 {entry.Data.DisplayName} グリッド{entry.GridIndex}");
        }

        // カウントダウン中のDebug HUD・UI用に、配置直後の進行度と順位を出しておく。
        _progressTracker.UpdateProgress(_entries);
        _progressTracker.UpdateRanking(_entries);
        _lastPlayerRank = _playerEntry != null ? _playerEntry.Data.CurrentRank : 0;
    }

    // ゴール済みのRacerに、停止用の速度の倍率を渡す（実際の停止はRacer側が行う）。
    private void UpdateGoalStop(float dt)
    {
        foreach (RacerEntry entry in _entries)
        {
            RacerData data = entry.Data;
            if (!data.IsFinished)
            {
                continue;
            }

            data.TimeSinceFinish += dt;
            data.SpeedMultiplier = _settings.EvaluateGoalStopSpeedMultiplier(data.TimeSinceFinish);
        }
    }

    // Tickの後に、Racerの状態（ブースト中など）をRacerDataへ写す。
    private void TickRacers(float dt)
    {
        foreach (RacerEntry entry in _entries)
        {
            entry.Racer.Tick(dt, entry.Data);

            RacerData data = entry.Data;
            data.IsBoosting = entry.Racer.IsBoosting;
            data.IsShielding = entry.Racer.IsShielding;
            data.IsStunned = entry.Racer.IsStunned;
        }
    }

    // ゴール判定 → 順位更新 → ゴールの通知の順にし、RacerFinishedを受け取る側で確定した順位を読めるようにする。
    // Playerのゴールの通知を待たせる条件（SetPlayerFinishGate）があれば、Playerの通知だけ、条件がそろうまで後回しにする。
    private void CheckFinish()
    {
        _newlyFinished.Clear();
        _progressTracker.CheckFinish(_entries, ElapsedTime, _newlyFinished);
        _progressTracker.UpdateRanking(_entries);

        foreach (RacerData data in _newlyFinished)
        {
            if (data.IsPlayer && _playerFinishGate != null)
            {
                _pendingPlayerFinish = data;
                Log($"ゴール {data.DisplayName} タイム {data.FinishTime:F2}秒（順位の確定を待つ）");
                continue;
            }

            RacerFinished?.Invoke(data);
            Log($"ゴール {data.DisplayName} {data.CurrentRank}位 タイム {data.FinishTime:F2}秒");
        }

        AnnouncePendingPlayerFinish();
    }

    // 後回しにしたPlayerのゴールを、条件がそろったら通知する（その前に、ConfirmRacerFinishで直されたタイムで順位を並べ直す）。
    private void AnnouncePendingPlayerFinish()
    {
        if (_pendingPlayerFinish == null || (_playerFinishGate != null && !_playerFinishGate()))
        {
            return;
        }

        RacerData data = _pendingPlayerFinish;
        _pendingPlayerFinish = null;
        _progressTracker.UpdateRanking(_entries);
        RacerFinished?.Invoke(data);
        Log($"ゴール {data.DisplayName} {data.CurrentRank}位 タイム {data.FinishTime:F2}秒（確定）");
    }

    // DummyRacerなどとの順位の入れ替わりを確認するためのログ。
    private void LogPlayerRankChange()
    {
        if (_playerEntry == null)
        {
            return;
        }

        int rank = _playerEntry.Data.CurrentRank;
        if (rank == _lastPlayerRank)
        {
            return;
        }

        _lastPlayerRank = rank;
        Log($"Playerの順位 {rank}位 / {_entries.Count}人");
    }

    private void CheckRaceEnd()
    {
        // Playerのゴールを通知する前には終えない（ゴールの演出より先にレース終了が出ないように）。
        if (_pendingPlayerFinish != null)
        {
            return;
        }

        bool isAllFinished = true;
        foreach (RacerEntry entry in _entries)
        {
            if (!entry.Data.IsFinished)
            {
                isAllFinished = false;
                break;
            }
        }

        // Playerなし（サーバー）のときは、全員がゴールしたらだけ終える。
        RacerData playerData = _playerEntry?.Data;
        bool isPlayerFinishDelayElapsed = playerData != null && playerData.IsFinished && ElapsedTime - playerData.FinishTime >= _settings.FinishDelayAfterPlayerGoal;

        if (!isAllFinished && !isPlayerFinishDelayElapsed)
        {
            return;
        }

        State = ERaceState.Finished;
        RaceFinished?.Invoke();
        Log("レース終了");
    }

    private void Log(string message)
    {
        if (_showDebugLogs)
        {
            Debug.Log($"RaceManager: {message}", this);
        }
    }
}
