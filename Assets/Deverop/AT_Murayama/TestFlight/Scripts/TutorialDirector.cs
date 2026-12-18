using System;
using System.Collections.Generic;
using System.Threading;
using AT_Murayama.PauseMenu;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using PauseMenuComponent = AT_Murayama.PauseMenu.PauseMenu;

namespace AT_Murayama.TestFlight
{
    // テストフライト（チュートリアル）の進行役。区間（TutorialSection）を順に進め、成功・失敗に応じて暗転・置き直し・説明・再開をする。
    //
    // 既存のレース進行（RaceManager）はそのまま使い、公開されている口だけを外から使う（他メンバーのコードは変更しない）。
    //  ・最初の区間の説明：RaceManager の Intro 枠（IRaceIntro）に自分を入れる。説明が終わると、RaceManager が3カウントして走り出す
    //  ・2区間目以降・やり直し：Time.timeScale = 0 で止めて説明し、RaceManager.ResumeWithCountdownAsync() で3カウントして再開する
    //  ・置き直し：IRacer.PlaceAt（ブースト・シールドのゲージが満タンに戻る点に注意）
    //  ・区間ごとの能力の制限：Player の RaceInputProvider の入力を TutorialInputGate で包む
    // 区間のゴールは、RaceManager が出すプレイヤーのコース上の距離（PlayerData.DistanceOnCourse）で判定する。
    // 失敗の判定：移動区間は、障害物（TutorialObstaclePlacer の子）にプレイヤーが正面から当たったら失敗（暗転するパターンのとき）。
    //   暗転しないパターンのときは、障害物がノックバックをかけるだけで失敗にしない（障害物が体を止めるので、ゴールに着いたら成功）。
    //   NPCの区間（ブースト・妨害弾・シールド）は、NPC（TutorialNpc）がプレイヤーより先に区間のゴール距離に着いたら失敗。
    //   NPCは1体を使い回し、NPCの区間ではスタートからの相対位置に置いて走らせ、それ以外の区間ではプレイヤーの後ろに止めて見えなくする。
    //   妨害弾の区間では、プレイヤーのブーストゲージを空にして自動回復を止める（RacerManagerBase.SetBoostGauge／IsBoostAutoRecoveryEnabled）。
    //   NPCが妨害弾を撃つ区間（シールド）は、プレイヤーに妨害弾が当たった数でも失敗にする（1発で失敗／1発までは許す を切り替えられる）。
    //   妨害弾の警告は TutorialJammerWarningBase を通して出す（今は仮の警告。正式な警告UIができたら、つなぎ役に差し替える：チーム確認 T5）。
    // Update では距離を比べるだけで、メモリを確保しない。暗転・説明などの流れは UniTask で1本ずつ動かす。
    // ポーズメニュー（AT_Murayama/PauseMenu）とは IPauseMenuContext でつなぐ：説明で止めている間はポーズを閉じても時間を止めたまま、
    // 暗転中・完了後は Esc でポーズを開かせない、「リスタート」はこのシーンを読み直す。説明・暗転の待ち時間は、ポーズの間は進めない（TutorialRealtime）。
    public sealed class TutorialDirector : MonoBehaviour, IRaceIntro, IPauseMenuContext
    {
        // 進行の段階。
        public enum EPhase
        {
            // まだ始まっていない（RaceManagerのIntroを待っている）
            NotStarted,

            // 説明を出している（時間を止めているか、RaceManagerのIntroの中）
            Explaining,

            // 3カウント中
            Countdown,

            // 区間を走っている（成功・失敗を見ている）
            Playing,

            // 一本道モードで、次の区間のスタートまで飛んでいる
            Cruising,

            // 暗転・置き直しなどの途中
            Transitioning,

            // 全区間が終わった
            Completed
        }

        [Header("参照（②④のボタンでつなぐ。未設定ならシーンから探す）")]
        [SerializeField] private RaceManager _raceManager;
        [SerializeField] private PlayerManager _player;
        [SerializeField] private CourseSpline _courseSpline;
        [SerializeField] private TutorialInstructionUI _instructionUI;
        [SerializeField] private TutorialScreenFader _fader;

        [Tooltip("細かい説明の読み上げを鳴らすAudioSource（任意）")]
        [SerializeField] private AudioSource _voiceSource;

        [Tooltip("ブースト・妨害弾・シールドの区間で使うNPC（⑥のボタンで置く）。未設定ならシーンから探す。無ければNPCの区間はNPCなしで進む")]
        [SerializeField] private TutorialNpc _npc;

        [Header("NPC")]
        [Tooltip("NPCを使わない区間で、NPCを止めておく位置（プレイヤーの区間のスタートから何m後ろ。コースの始点より前にはならない）")]
        [SerializeField, Min(0f)] private float _npcParkBehindDistance = 200f;

        [Tooltip("ONなら、妨害弾の区間でプレイヤーのブーストゲージを空（0）にし、時間での自動回復を止める（区間を出たら戻す）。" +
                 "ブーストのボタン自体は、区間の能力の設定で使えなくしている。妨害弾を当てたときの回復は止めない")]
        [FormerlySerializedAs("_lockBoostInJammerSection")]
        [SerializeField] private bool _emptyBoostGaugeInJammerSection = true;

        [Header("妨害弾（シールドの区間）")]
        [Tooltip("プレイヤーに妨害弾が当たったときの扱い（1発で失敗／1発までは許す）。再生中に切り替えると、次に当たったときから使う")]
        [SerializeField] private ETutorialJammerHitRule _jammerHitRule = ETutorialJammerHitRule.FailOnFirstHit;

        [Tooltip("妨害弾の警告（未設定なら、子から探す。無ければ仮の警告を付ける）。正式な警告UIができたら、つなぎ役をここに入れる")]
        [SerializeField] private TutorialJammerWarningBase _jammerWarning;

        [Tooltip("ONなら、シールドの区間の細かい説明の間、妨害弾の警告を見本として強調表示する")]
        [SerializeField] private bool _highlightWarningInShieldExplanation = true;

        [Header("モード")]
        [Tooltip("区間と区間のつなぎ方（暗転して置き直す／一本道をそのまま飛ぶ）")]
        [SerializeField] private ETutorialTransitionMode _transitionMode = ETutorialTransitionMode.Blackout;

        [Tooltip("移動の区間で障害物に当たったときの扱い（障害物は後の工程で作る）")]
        [SerializeField] private ETutorialFailureMode _movementFailureMode = ETutorialFailureMode.BlackoutRestart;

        [Tooltip("ONなら、今の区間の障害物だけを出し、ほかの区間の障害物は隠す（コースが一直線なので、先の区間の障害物が遠くに見えないようにする）")]
        [SerializeField] private bool _showOnlyCurrentSectionObstacles = true;

        [Header("説明")]
        [Tooltip("細かい説明を出す秒数（実時間）。読み上げがあるときは、読み上げの長さ以上にする")]
        [SerializeField, Min(0.5f)] private float _detailedDuration = 5f;

        [Tooltip("ONなら、細かい説明をボタン（ブースト・シールド・妨害弾のどれか）で飛ばせる")]
        [SerializeField] private bool _allowSkipDetailed;

        [Tooltip("細かい説明を出してから、飛ばせるようになるまでの秒数（出た瞬間に誤って飛ばさないように）")]
        [SerializeField, Min(0f)] private float _skipEnableDelay = 1.5f;

        [Tooltip("簡単な説明を出してから、3カウントを始めるまでの秒数（実時間）")]
        [SerializeField, Min(0f)] private float _shortLeadDuration = 1f;

        [Header("暗転（実時間）")]
        [SerializeField, Min(0f)] private float _fadeOutDuration = 0.4f;
        [SerializeField, Min(0f)] private float _blackHoldDuration = 0.2f;
        [SerializeField, Min(0f)] private float _fadeInDuration = 0.4f;

        [Header("完了")]
        [SerializeField, TextArea(2, 4)] private string _completeText = "テストフライト完了！\nいよいよ本番のレースです";

        [Tooltip("完了の文字を出しておく秒数（実時間）")]
        [SerializeField, Min(0f)] private float _completeDuration = 3f;

        [Tooltip("ONなら、完了の後に暗転して次のシーンへ移る。OFFなら移らない（確認用）")]
        [SerializeField] private bool _loadNextSceneOnComplete = true;

        [Tooltip("完了の後に移るシーン（Build Settings に入っている必要がある）")]
        [SerializeField] private string _nextSceneName = "GameScene";

        [Tooltip("完了の後に使う画面トランジション（Entry から GameScene へ移るときと同じもの。④ のボタンで付ける）。未設定なら、自前の暗転で移る")]
        [SerializeField] private ScreenTransition _screenTransition;

        [Header("ポーズメニュー")]
        [Tooltip("連携するポーズメニュー（未設定ならシーンから探す）。説明で止めている間は、ポーズを閉じても時間を止めたままにし、説明の続きから再開する")]
        [SerializeField] private PauseMenuComponent _pauseMenu;

        [Tooltip("ONなら、ポーズメニューの「リスタート」でテストフライトを最初からやり直す（このシーンを読み直す。Build Settings に入っている必要がある）。" +
                 "OFFなら、今までどおりゲーム本編を読み直す")]
        [SerializeField] private bool _pauseRestartReloadsThisScene = true;

        [Header("区間（コースの始点からの距離で決める）")]
        [SerializeField] private List<TutorialSection> _sections = CreateDefaultSections();

        [Header("デバッグ")]
        [SerializeField] private bool _showDebugLogs = true;

        private TutorialInputGate _inputGate;
        private RaceInputProvider _inputProvider;
        private CancellationToken _destroyToken;
        private bool _isInitialized;
        private bool _isFlowRunning;
        private bool _isTimeFrozenByTutorial;
        private int _currentIndex = -1;
        private int _pendingIndex = -1;
        private readonly List<TutorialObstaclePlacer> _obstaclePlacers = new List<TutorialObstaclePlacer>();
        private ETutorialFailureMode _appliedFailureMode;
        private bool _hasAppliedFailureMode;
        private IReadOnlyRacerData _npcData;
        private int _jammerHitCount;
        private bool _isBoostAutoRecoveryStoppedByTutorial;

        // 区間が始まったとき（細かい説明を出す前）。引数は区間の番号。後の工程で、障害物・NPCの準備をつなぐ。
        public event Action<int> SectionStarted;

        // やり直しで、置き直した直後（説明を出す前）。引数は区間の番号。
        public event Action<int> SectionRestarted;

        // 区間に成功したとき。
        public event Action<int> SectionSucceeded;

        // 区間に失敗したとき（やり直しの前）。
        public event Action<int> SectionFailed;

        // 全区間が終わったとき。
        public event Action TutorialCompleted;

        public EPhase Phase { get; private set; } = EPhase.NotStarted;

        public int CurrentSectionIndex => _currentIndex;

        public TutorialSection CurrentSection => IsValidIndex(_currentIndex) ? _sections[_currentIndex] : null;

        public IReadOnlyList<TutorialSection> Sections => _sections;

        public ETutorialTransitionMode TransitionMode => _transitionMode;

        public ETutorialFailureMode MovementFailureMode => _movementFailureMode;

        public bool IsFlowRunning => _isFlowRunning;

        public TutorialInputGate InputGate => _inputGate;

        public RaceManager RaceManager => _raceManager;

        public PlayerManager Player => _player;

        public CourseSpline CourseSpline => _courseSpline;

        public TutorialNpc Npc => _npc;

        public TutorialJammerWarningBase JammerWarning => _jammerWarning;

        // 今の区間で、プレイヤーに妨害弾が当たった数。
        public int JammerHitCount => _jammerHitCount;

        // 失敗にならずに当たってよい数。
        public int AllowedJammerHits => _jammerHitRule == ETutorialJammerHitRule.AllowOneHit ? 1 : 0;

        public ETutorialJammerHitRule JammerHitRule
        {
            get => _jammerHitRule;
            set => _jammerHitRule = value;
        }

        // NPCのコース上の距離（m）。NPCがいなければ負の値。
        public float NpcDistance => _npc != null ? GetCourseDistance(_npc.transform) : -1f;

        // プレイヤーのコース上の距離（m）。RaceManagerの値（PlayerData.DistanceOnCourse）は置き直した直後に古いことがあるので、
        // 今の位置からコースの最寄り点を求める（分岐の無い直線コースが前提）。
        public float PlayerDistance => GetCourseDistance(_player != null ? _player.transform : null);

        private void Awake()
        {
            _destroyToken = this.GetCancellationTokenOnDestroy();
        }

        private void Update()
        {
            if (!_isInitialized)
            {
                return;
            }

            EnsureInputGateWrapped();

            // 再生中にインスペクターで失敗の扱いを変えたら、障害物のノックバックも合わせる。
            if (!_hasAppliedFailureMode || _appliedFailureMode != _movementFailureMode)
            {
                ApplyFailureModeToObstacles();
            }

            if (_raceManager == null || _raceManager.State != ERaceState.Racing || _isFlowRunning)
            {
                return;
            }

            switch (Phase)
            {
                case EPhase.Countdown:
                    // 最初の区間：RaceManagerの3カウントが終わって走り出した。
                    Phase = EPhase.Playing;
                    break;

                case EPhase.Playing:
                    TutorialSection section = CurrentSection;
                    if (section == null)
                    {
                        break;
                    }

                    if (PlayerDistance >= section.GoalDistance)
                    {
                        RunFlow(SucceedAsync);
                    }
                    else if (section.UsesNpc && _npcData != null && !_npc.IsParked && NpcDistance >= section.GoalDistance)
                    {
                        ReportFailure("NPCが先にゴールした");
                    }

                    break;

                case EPhase.Cruising:
                    if (IsValidIndex(_pendingIndex) && PlayerDistance >= _sections[_pendingIndex].StartDistance)
                    {
                        RunFlow(EnterPendingSectionAsync);
                    }

                    break;
            }
        }

        private void OnDestroy()
        {
            // 説明のために止めたままシーンを抜けても、次のシーンが止まったままにならないようにする。
            if (_isTimeFrozenByTutorial && Mathf.Approximately(Time.timeScale, 0f))
            {
                Time.timeScale = 1f;
            }

            foreach (TutorialObstaclePlacer placer in _obstaclePlacers)
            {
                if (placer != null)
                {
                    placer.PlayerFrontHit -= OnObstaclePlayerHit;
                }
            }

            UnsubscribeJammerEvents();

            // ブーストゲージの自動回復を止めたまま抜けないようにする（置き直しでは戻らないため）。
            if (_isBoostAutoRecoveryStoppedByTutorial && _player != null)
            {
                _player.IsBoostAutoRecoveryEnabled = true;
                _isBoostAutoRecoveryStoppedByTutorial = false;
            }

            if (_pauseMenu != null)
            {
                _pauseMenu.ClearContext(this);
            }

            TutorialRealtime.ClearPauseMenu(_pauseMenu);

            if (_inputProvider != null && _inputGate != null && ReferenceEquals(_inputProvider.Current, _inputGate) && _inputGate.Inner != null)
            {
                _inputProvider.SetInputSource(_inputGate.Inner);
            }
        }

        // RaceManagerが、配置の後・最初のカウントダウンの前に呼ぶ。最初の区間の説明を出し終えたら返す。
        // この間、RaceManagerはレーサーのTickを呼ばないので、時間を止めなくてもプレイヤーは動かない。
        public async UniTask PlayAsync(CancellationToken token)
        {
            EnsureInitialized();
            if (_sections.Count == 0)
            {
                Debug.LogError("TutorialDirector: 区間が1つもありません", this);
                return;
            }

            _isFlowRunning = true;
            try
            {
                StartSection(0);
                PrepareSection(0, true);
                await ExplainAsync(_sections[0], true, token);
                Phase = EPhase.Countdown;
            }
            finally
            {
                _isFlowRunning = false;
            }
        }

        // 今の区間を失敗にして、やり直す（後の工程で、障害物・NPCのゴール判定から呼ぶ）。走っていないときは何もしない。
        public void ReportFailure(string reason)
        {
            if (Phase != EPhase.Playing || _isFlowRunning)
            {
                return;
            }

            Log($"失敗：{reason}");
            RunFlow(RetryAsync);
        }

        // 確認用：今の区間を成功にする。
        public void DebugForceSucceed()
        {
            if (Phase == EPhase.Playing && !_isFlowRunning)
            {
                RunFlow(SucceedAsync);
            }
        }

        // 確認用：今の区間を失敗にする。
        public void DebugForceFail()
        {
            ReportFailure("確認用のボタン");
        }

        // ---------------------------------------------------------------
        // 流れ
        // ---------------------------------------------------------------

        private void RunFlow(Func<CancellationToken, UniTask> flow)
        {
            _isFlowRunning = true;
            RunFlowAsync(flow).Forget();
        }

        private async UniTaskVoid RunFlowAsync(Func<CancellationToken, UniTask> flow)
        {
            try
            {
                await flow(_destroyToken);
            }
            catch (OperationCanceledException)
            {
                // シーンを捨てたとき。
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                _isFlowRunning = false;
            }
        }

        private async UniTask SucceedAsync(CancellationToken token)
        {
            int index = _currentIndex;
            Phase = EPhase.Transitioning;
            Log($"成功：{_sections[index].Name}");
            SectionSucceeded?.Invoke(index);

            if (index >= _sections.Count - 1)
            {
                await CompleteAsync(token);
                return;
            }

            int next = index + 1;
            if (_transitionMode == ETutorialTransitionMode.Seamless)
            {
                // 次の区間のスタートに着くまでは、移動だけにする。
                _instructionUI.HideAll();
                _inputGate.SetAbilities(false, false, false);
                RemovePlayerSectionEffects();
                ParkNpc(PlayerDistance);
                ClearJammerWarning();
                UpdateObstacleVisibility(-1);
                _pendingIndex = next;
                Phase = EPhase.Cruising;
                return;
            }

            FreezeTime();
            await _fader.FadeAsync(1f, _fadeOutDuration, token);
            StartSection(next);
            PrepareSection(next, true);
            await TutorialRealtime.DelayAsync(_blackHoldDuration, token);
            await _fader.FadeAsync(0f, _fadeInDuration, token);
            await ExplainAsync(_sections[next], true, token);
            await ResumeAsync(token);
        }

        // 一本道モード：次の区間のスタートに着いたので、止めて説明する。
        private async UniTask EnterPendingSectionAsync(CancellationToken token)
        {
            int next = _pendingIndex;
            _pendingIndex = -1;
            FreezeTime();
            StartSection(next);
            PrepareSection(next, false);
            await ExplainAsync(_sections[next], true, token);
            await ResumeAsync(token);
        }

        // 失敗：暗転して区間のスタートへ置き直し、簡単な説明から始め直す（細かい説明は出さない）。
        private async UniTask RetryAsync(CancellationToken token)
        {
            int index = _currentIndex;
            Phase = EPhase.Transitioning;
            SectionFailed?.Invoke(index);

            FreezeTime();
            await _fader.FadeAsync(1f, _fadeOutDuration, token);
            PrepareSection(index, true);
            SectionRestarted?.Invoke(index);
            await TutorialRealtime.DelayAsync(_blackHoldDuration, token);
            await _fader.FadeAsync(0f, _fadeInDuration, token);
            await ExplainAsync(_sections[index], false, token);
            await ResumeAsync(token);
        }

        private async UniTask CompleteAsync(CancellationToken token)
        {
            Phase = EPhase.Completed;
            Log("全区間が終わった");
            TutorialCompleted?.Invoke();

            // 完了の文字を出している間に、RaceManager のゴール（コースの末尾の手前）を越えないように止めておく。
            FreezeTime();
            ClearJammerWarning();
            _instructionUI.ShowDetailed(_completeText);
            await TutorialRealtime.DelayAsync(_completeDuration, token);

            if (!_loadNextSceneOnComplete)
            {
                _instructionUI.HideAll();
                Time.timeScale = 1f;
                _isTimeFrozenByTutorial = false;
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(_nextSceneName))
            {
                Debug.LogError($"TutorialDirector: シーン「{_nextSceneName}」が Build Settings にないため移れません", this);
                return;
            }

            _instructionUI.HideAll();
            if (_screenTransition != null)
            {
                await LoadNextSceneWithScreenTransitionAsync(token);
                return;
            }

            await _fader.FadeAsync(1f, _fadeOutDuration, token);

            // 止めたまま移ると、次のシーンが止まったままになるので戻しておく。
            Time.timeScale = 1f;
            _isTimeFrozenByTutorial = false;
            SceneManager.LoadScene(_nextSceneName);
        }

        // 共通の画面トランジション（ScreenTransition。Entry から GameScene へ移るときと同じ見た目）で次のシーンへ移る。
        // 覆い切るまでは時間を止めたままにする（RaceManager のゴールを越えないように）。読み込み中も止めたままで、
        // このシーンが捨てられるとき（OnDestroy）に timeScale を 1 に戻す。ScreenTransition は自分でシーンをまたいで明ける。
        private async UniTask LoadNextSceneWithScreenTransitionAsync(CancellationToken token)
        {
            _screenTransition.Cover();
            while (!_screenTransition.IsCovered && _screenTransition.State == ScreenTransition.TransitionState.Covering)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 念のため、次のシーンを読み込み終えたときにも timeScale を 1 に戻す（このシーンの OnDestroy との順番に頼らない）。
            SceneManager.sceneLoaded -= RestoreTimeScaleOnSceneLoaded;
            SceneManager.sceneLoaded += RestoreTimeScaleOnSceneLoaded;
            if (!_screenTransition.LoadSceneAndReveal(_nextSceneName))
            {
                SceneManager.sceneLoaded -= RestoreTimeScaleOnSceneLoaded;
                Debug.LogError($"TutorialDirector: 画面トランジションでシーン「{_nextSceneName}」へ移れませんでした", this);
                _screenTransition.ResetTransition();
            }
        }

        private static void RestoreTimeScaleOnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= RestoreTimeScaleOnSceneLoaded;
            Time.timeScale = 1f;
        }

        // 説明を出す。detailed が true なら細かい説明から、false なら簡単な説明だけ。
        private async UniTask ExplainAsync(TutorialSection section, bool detailed, CancellationToken token)
        {
            Phase = EPhase.Explaining;
            if (detailed)
            {
                _instructionUI.ShowDetailed(section.DetailedText);
                float duration = _detailedDuration;
                if (section.VoiceClip != null && _voiceSource != null)
                {
                    _voiceSource.Stop();
                    _voiceSource.clip = section.VoiceClip;
                    _voiceSource.Play();
                    duration = Mathf.Max(duration, section.VoiceClip.length);
                }

                // シールドの区間：細かい説明の間、妨害弾の警告を見本として強調表示する（仕様書：細かな説明時に一度強調表示）。
                bool highlight = _highlightWarningInShieldExplanation && section.Kind == ETutorialSectionKind.Shield && _jammerWarning != null;
                if (highlight)
                {
                    _jammerWarning.SetTutorialHighlight(true);
                }

                try
                {
                    await WaitDetailedAsync(duration, token);
                }
                finally
                {
                    if (highlight && _jammerWarning != null)
                    {
                        _jammerWarning.SetTutorialHighlight(false);
                    }
                }
            }

            _instructionUI.ShowShort(section.ShortText);
            await TutorialRealtime.DelayAsync(_shortLeadDuration, token);
        }

        private async UniTask WaitDetailedAsync(float duration, CancellationToken token)
        {
            float elapsed = 0f;
            float startRealtime = Time.realtimeSinceStartup;
            bool isVoicePausedByMenu = false;
            while (elapsed < duration)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);

                // ポーズの間は数えず、読み上げも止める（閉じたら続きから）。
                if (TutorialRealtime.IsPaused)
                {
                    if (!isVoicePausedByMenu && _voiceSource != null && _voiceSource.isPlaying)
                    {
                        _voiceSource.Pause();
                        isVoicePausedByMenu = true;
                    }

                    continue;
                }

                if (isVoicePausedByMenu)
                {
                    _voiceSource.UnPause();
                    isVoicePausedByMenu = false;
                }

                elapsed += TutorialRealtime.DeltaTime;
                if (_allowSkipDetailed && elapsed >= _skipEnableDelay && IsSkipPressed())
                {
                    Log("細かい説明を飛ばした");
                    break;
                }
            }

            Log($"細かい説明を {Time.realtimeSinceStartup - startRealtime:F1} 秒出した（設定 {duration:F1} 秒）");
        }

        // 3カウントしてから走り出す。RaceManagerが走行中なら、その再開のカウントダウンを使う（GOでtimeScaleを1に戻す）。
        // ポーズとの関係：説明で止めている間（_isTimeFrozenByTutorial）は、ポーズを閉じても時間を止めたまま（IPauseMenuContext.IsHoldingTime）。
        // ポーズが開いていれば閉じるのを待ってから数える。数えている途中でポーズが開くと、RaceManager はカウントダウンを中止して
        // timeScale を 0 のままにして戻る。そのときは、ポーズが閉じるのを待って、もう一度数える。
        private async UniTask ResumeAsync(CancellationToken token)
        {
            Phase = EPhase.Countdown;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                await TutorialRealtime.WaitWhilePausedAsync(token);
                if (_raceManager != null && _raceManager.State == ERaceState.Racing)
                {
                    await _raceManager.ResumeWithCountdownAsync();
                }
                else
                {
                    Time.timeScale = 1f;
                }

                if (!TutorialRealtime.IsPaused || !Mathf.Approximately(Time.timeScale, 0f))
                {
                    break;
                }

                Log("再開のカウントダウンがポーズで止まったので、ポーズが閉じたら数え直す");
            }

            _isTimeFrozenByTutorial = false;
            Phase = EPhase.Playing;
        }

        // ---------------------------------------------------------------
        // 区間の準備
        // ---------------------------------------------------------------

        private void StartSection(int index)
        {
            _currentIndex = index;
            TutorialSection section = _sections[index];
            _inputGate.AllowMove = true;
            _inputGate.SetAbilities(section.AllowBoost, section.AllowShield, section.AllowJammer);
            UpdateObstacleVisibility(index);
            Log($"区間 {index + 1}/{_sections.Count} 開始：{section.Name}（{section.StartDistance:F0}m → {section.GoalDistance:F0}m）");
            SectionStarted?.Invoke(index);
        }

        // 区間 index の障害物だけを出す（-1 なら全部隠す）。OFFのときは全部出す。区間を切り替えるときだけ呼ぶ。
        private void UpdateObstacleVisibility(int index)
        {
            foreach (TutorialObstaclePlacer placer in _obstaclePlacers)
            {
                if (placer != null)
                {
                    placer.SetObstaclesVisible(!_showOnlyCurrentSectionObstacles || placer.SectionIndex == index);
                }
            }
        }

        // 区間を始める（始め直す）準備。placePlayer が true なら、プレイヤーを区間のスタートへ置き直す（暗転・やり直し）。
        // false なら、プレイヤーは今の位置のまま（一本道モード）で、NPCは今のプレイヤーの位置を基準に置く。
        // 置き直すと効果が消えるので、置き直しの後に効果をかける。
        private void PrepareSection(int index, bool placePlayer)
        {
            TutorialSection section = _sections[index];
            if (placePlayer)
            {
                PlacePlayerAt(section.StartDistance);
            }

            float baseDistance = placePlayer ? section.StartDistance : PlayerDistance;
            if (section.UsesNpc)
            {
                ActivateNpc(section, baseDistance);
            }
            else
            {
                ParkNpc(baseDistance);
            }

            ApplyPlayerSectionEffects(section);
            ResetSectionState();
            _jammerHitCount = 0;
            ClearJammerWarning();
        }

        // 区間のスタートで、プレイヤーをコースの中央・コースの向きに置き直す（ゲージ・効果・スタンもリセットされる）。
        private void PlacePlayerAt(float distance)
        {
            if (_player == null || _courseSpline == null)
            {
                return;
            }

            GetCoursePose(distance, out Vector3 position, out Quaternion rotation);
            _player.PlaceAt(position, rotation);
        }

        private void ActivateNpc(TutorialSection section, float baseDistance)
        {
            if (_npc == null || _courseSpline == null)
            {
                Log($"NPCがいないため、区間「{section.Name}」はNPCなしで進む");
                return;
            }

            float distance = Mathf.Clamp(baseDistance + section.NpcOffset, 0f, _courseSpline.TotalLength);
            GetCoursePose(distance, out Vector3 position, out Quaternion rotation);
            RacerManagerBase shieldWatchTarget = section.NpcWaitShieldRecovery ? _player : null;
            _npc.Activate(position, rotation, section.NpcSpeedMultiplier, section.NpcShotCount, section.NpcFirstShotDelay, section.NpcShotInterval,
                shieldWatchTarget, section.NpcShotDelayAfterShieldRecovery, section.NpcWarningLeadTime);
            Log($"NPCを {distance:F0}m に置いた（プレイヤーから {section.NpcOffset:+0;-0;0}m、速度 ×{section.NpcSpeedMultiplier:F2}、妨害弾 {section.NpcShotCount} 発" +
                (section.NpcShotCount > 0 ? $"、警告から {section.NpcWarningLeadTime:F1} 秒後に撃つ" : "") +
                (shieldWatchTarget != null ? $"、シールドの回復 +{section.NpcShotDelayAfterShieldRecovery:F1} 秒を待つ）" : "）"));
        }

        private void ParkNpc(float baseDistance)
        {
            if (_npc == null || _courseSpline == null)
            {
                return;
            }

            float distance = Mathf.Max(0f, baseDistance - _npcParkBehindDistance);
            GetCoursePose(distance, out Vector3 position, out Quaternion rotation);
            _npc.Park(position, rotation);
        }

        // 区間ごとのプレイヤーへの効果。妨害弾の区間では、ブーストゲージを空にして、時間での自動回復を止める
        // （仕様：「ゲージが溜まっていないので、ブーストは使えない」。ボタンは入力の制限でも止めている）。
        // 置き直し（PlaceAt）でゲージは満タンに戻るので、置き直しの後にここで空にする。
        // 自動回復の停止は置き直しでは戻らない（RacerManagerBase.IsBoostAutoRecoveryEnabled）ので、区間を出るときに必ず戻す。
        private void ApplyPlayerSectionEffects(TutorialSection section)
        {
            RemovePlayerSectionEffects();
            if (_player != null && _emptyBoostGaugeInJammerSection && section.Kind == ETutorialSectionKind.Jammer)
            {
                _player.SetBoostGauge(0f);
                _player.IsBoostAutoRecoveryEnabled = false;
                _isBoostAutoRecoveryStoppedByTutorial = true;
            }
        }

        private void RemovePlayerSectionEffects()
        {
            if (_player == null)
            {
                return;
            }

            ((IGimmickRacer)_player).Effects.Remove(this);
            if (_isBoostAutoRecoveryStoppedByTutorial)
            {
                _player.IsBoostAutoRecoveryEnabled = true;
                _isBoostAutoRecoveryStoppedByTutorial = false;
            }
        }

        private float GetCourseDistance(Transform target)
        {
            return target != null && _courseSpline != null ? _courseSpline.FindNearestDistance(target.position) : 0f;
        }

        private void GetCoursePose(float distance, out Vector3 position, out Quaternion rotation)
        {
            position = _courseSpline.EvaluatePositionByDistance(distance);
            Vector3 forward = _courseSpline.EvaluateForwardByDistance(distance);
            Vector3 up = _courseSpline.EvaluateUpByDistance(distance);
            rotation = Quaternion.LookRotation(forward, up);
        }

        // 区間を始め直すときに、前の状態を持ち越さないようにする（妨害弾の残弾・飛んでいる妨害弾）。
        private void ResetSectionState()
        {
            if (_player != null && _player.JammerLauncher != null)
            {
                _player.JammerLauncher.ResetAmmo();
            }

            // やり直し・区間の切り替えのときだけ探す（毎フレームは探さない）。
            JammerProjectile[] projectiles = FindObjectsByType<JammerProjectile>(FindObjectsSortMode.None);
            foreach (JammerProjectile projectile in projectiles)
            {
                Destroy(projectile.gameObject);
            }
        }

        // ---------------------------------------------------------------
        // 初期化・共通
        // ---------------------------------------------------------------

        private void EnsureInitialized()
        {
            if (_isInitialized)
            {
                return;
            }

            if (_raceManager == null)
            {
                _raceManager = FindFirstObjectByType<RaceManager>();
            }

            if (_player == null)
            {
                _player = FindFirstObjectByType<PlayerManager>();
            }

            if (_courseSpline == null)
            {
                _courseSpline = FindFirstObjectByType<CourseSpline>();
            }

            // UnityのObjectは「??」でnull判定できない（破棄済み・見つからないものがnullにならないことがある）ので、== null で比べる。
            if (_instructionUI == null)
            {
                _instructionUI = GetComponentInChildren<TutorialInstructionUI>(true);
                if (_instructionUI == null)
                {
                    _instructionUI = gameObject.AddComponent<TutorialInstructionUI>();
                }
            }

            if (_fader == null)
            {
                _fader = GetComponentInChildren<TutorialScreenFader>(true);
                if (_fader == null)
                {
                    _fader = gameObject.AddComponent<TutorialScreenFader>();
                }
            }

            if (_jammerWarning == null)
            {
                _jammerWarning = GetComponentInChildren<TutorialJammerWarningBase>(true);
                if (_jammerWarning == null)
                {
                    TutorialJammerWarningTemporary temporary = gameObject.AddComponent<TutorialJammerWarningTemporary>();
                    temporary.SetFontIfMissing(_instructionUI.Font);
                    _jammerWarning = temporary;
                    Log("妨害弾の警告が無いので、仮の警告を付けた（④のボタンで付けておける）");
                }
            }

            if (_raceManager == null || _player == null || _courseSpline == null)
            {
                Debug.LogError("TutorialDirector: RaceManager / Player / CourseSpline が見つかりません", this);
            }

            _inputProvider = _player != null ? _player.GetComponent<RaceInputProvider>() : null;
            _inputGate = new TutorialInputGate();
            CollectObstaclePlacers();
            SetupNpc();
            SubscribeJammerEvents();
            SetupPauseMenu();
            ValidateSections();
            _isInitialized = true;
            EnsureInputGateWrapped();
        }

        // NPCを探し、RaceManagerの参加者の中からNPCの情報（コース上の距離）を見つける。
        private void SetupNpc()
        {
            if (_npc == null)
            {
                _npc = FindFirstObjectByType<TutorialNpc>();
            }

            _npcData = null;
            if (_npc == null || _raceManager == null)
            {
                Log("NPCがいないため、NPCの区間はNPCなしで進む（⑥のボタンで置ける）");
                return;
            }

            foreach (IReadOnlyRacerData data in _raceManager.Racers)
            {
                if (data.Transform == _npc.transform)
                {
                    _npcData = data;
                    break;
                }
            }

            if (_npcData == null)
            {
                Debug.LogWarning("TutorialDirector: NPCが RaceManager の CPU の欄に入っていません（⑥のボタンで入れる）。NPCに先にゴールされた判定ができません", this);
            }
        }

        private void CollectObstaclePlacers()
        {
            _obstaclePlacers.Clear();
            _obstaclePlacers.AddRange(FindObjectsByType<TutorialObstaclePlacer>(FindObjectsSortMode.None));
            foreach (TutorialObstaclePlacer placer in _obstaclePlacers)
            {
                placer.PlayerFrontHit -= OnObstaclePlayerHit;
                placer.PlayerFrontHit += OnObstaclePlayerHit;
            }

            ApplyFailureModeToObstacles();
            Log($"障害物の配置 {_obstaclePlacers.Count} 件（移動区間の失敗の扱い：{_movementFailureMode}）");
        }

        // 暗転しないパターンのときだけ、障害物がノックバックをかける。
        private void ApplyFailureModeToObstacles()
        {
            bool knockback = _movementFailureMode == ETutorialFailureMode.NoRestart;
            foreach (TutorialObstaclePlacer placer in _obstaclePlacers)
            {
                if (placer != null)
                {
                    placer.SetKnockbackEnabled(knockback);
                }
            }

            _appliedFailureMode = _movementFailureMode;
            _hasAppliedFailureMode = true;
        }

        // 今の区間の障害物にプレイヤーが正面から当たった。暗転するパターンのときだけ失敗にする。
        private void OnObstaclePlayerHit(TutorialObstaclePlacer placer)
        {
            if (placer.SectionIndex != _currentIndex || _movementFailureMode != ETutorialFailureMode.BlackoutRestart)
            {
                return;
            }

            ReportFailure($"障害物に当たった（{placer.name}）");
        }

        // ---------------------------------------------------------------
        // 妨害弾（シールドの区間）
        // ---------------------------------------------------------------

        // ---------------------------------------------------------------
        // ポーズメニュー（IPauseMenuContext）
        // ---------------------------------------------------------------

        // 説明・暗転のために時間を止めている間は、ポーズを閉じても時間を止めたままにしてもらう（再開はこちらでカウントダウンする）。
        bool IPauseMenuContext.IsHoldingTime => _isTimeFrozenByTutorial;

        // 暗転などの切り替えの途中と、完了の後（シーンを移る）は、Esc でポーズを開かせない。
        bool IPauseMenuContext.BlocksUserPause => Phase == EPhase.Transitioning || Phase == EPhase.Completed;

        // 「リスタート」でこのシーン（テストフライト）を読み直す。
        string IPauseMenuContext.RestartSceneName => _pauseRestartReloadsThisScene ? gameObject.scene.name : null;

        private void SetupPauseMenu()
        {
            if (_pauseMenu == null)
            {
                _pauseMenu = FindFirstObjectByType<PauseMenuComponent>();
            }

            if (_pauseMenu == null)
            {
                Log("ポーズメニューが無いので、ポーズとの連携はしない");
                return;
            }

            _pauseMenu.SetContext(this);
            TutorialRealtime.SetPauseMenu(_pauseMenu);
        }

        private void SubscribeJammerEvents()
        {
            UnsubscribeJammerEvents();
            if (_player != null)
            {
                _player.JammerHit += OnPlayerJammerHit;
            }

            if (_npc != null)
            {
                _npc.ShotWarning += OnNpcShotWarning;
                _npc.ShotWarningCanceled += OnNpcShotResolved;
                _npc.ShotLanded += OnNpcShotLanded;
            }
        }

        private void UnsubscribeJammerEvents()
        {
            if (_player != null)
            {
                _player.JammerHit -= OnPlayerJammerHit;
            }

            if (_npc != null)
            {
                _npc.ShotWarning -= OnNpcShotWarning;
                _npc.ShotWarningCanceled -= OnNpcShotResolved;
                _npc.ShotLanded -= OnNpcShotLanded;
            }
        }

        // NPCが狙い始めた（狙う時間が0なら撃った）：プレイヤーに警告を出す（NPCは順位が上の相手＝プレイヤーだけを狙う）。
        private void OnNpcShotWarning()
        {
            if (Phase == EPhase.Playing && _jammerWarning != null)
            {
                _jammerWarning.NotifyIncoming(_npc.transform);
            }
        }

        private void OnNpcShotLanded(EJammerHitResult result)
        {
            OnNpcShotResolved();
        }

        // 弾が届いた・狙うのをやめた：警告を1つ減らす。
        private void OnNpcShotResolved()
        {
            if (_jammerWarning != null)
            {
                _jammerWarning.NotifyResolved();
            }
        }

        // プレイヤーに妨害弾が当たった（シールドで防いだときは来ない）。NPCが撃つ区間だけ数える。
        private void OnPlayerJammerHit(JammerTypeProfile type)
        {
            TutorialSection section = CurrentSection;
            if (Phase != EPhase.Playing || _isFlowRunning || section == null || !section.NpcShoots)
            {
                return;
            }

            _jammerHitCount++;
            if (_jammerHitCount > AllowedJammerHits)
            {
                ReportFailure($"妨害弾に当たった（{_jammerHitCount} 発目。許すのは {AllowedJammerHits} 発まで）");
                return;
            }

            // 許した1発目は、文字では知らせない（当たったことは、妨害弾の効果・ゲーム側の演出で分かる）。
            Log($"妨害弾に当たった（{_jammerHitCount} 発目。許すのは {AllowedJammerHits} 発まで）");
        }

        private void ClearJammerWarning()
        {
            if (_jammerWarning != null)
            {
                _jammerWarning.ClearAll();
            }
        }

        // シールドの区間に推奨値を入れる（インスペクターのボタンから呼ぶ）。入れた区間の数を返す。
        // シールドを押し直す余裕を持って3発を防げる長さ・NPCの速さにする（シールドを張っている間はプレイヤーの最高速度が少し落ちるため、NPCを少し遅くする）。
        public int ApplyRecommendedShieldSettings()
        {
            int count = 0;
            foreach (TutorialSection section in _sections)
            {
                if (section.Kind != ETutorialSectionKind.Shield)
                {
                    continue;
                }

                section.SetGoalDistance(section.StartDistance + RecommendedShieldSectionLength);
                section.WithNpc(RecommendedShieldNpcOffset, RecommendedShieldShotCount, RecommendedShieldFirstShotDelay, RecommendedShieldShotInterval,
                        RecommendedShieldNpcSpeedMultiplier)
                    .WithShieldRecoveryWait(true, RecommendedShieldDelayAfterRecovery)
                    .WithWarningLead(RecommendedShieldWarningLeadTime);
                count++;
            }

            return count;
        }

        // Playerの入力を包む。トラッキング入力の準備などで後から差し替えられたら、包み直す。
        private void EnsureInputGateWrapped()
        {
            if (_inputProvider == null)
            {
                return;
            }

            IRaceInput current = _inputProvider.Current;
            if (current == null || ReferenceEquals(current, _inputGate))
            {
                return;
            }

            _inputGate.SetInner(current);
            _inputProvider.SetInputSource(_inputGate);
            Log($"Playerの入力を包んだ（{current.GetType().Name}）");
        }

        private bool IsSkipPressed()
        {
            IRaceInput inner = _inputGate != null ? _inputGate.Inner : null;
            if (inner == null)
            {
                return false;
            }

            // どれか1つでも押されていれば飛ばす（すべて読むのは、トラッキング入力の判定を進めるため）。
            bool boost = inner.BoostPressed;
            bool shield = inner.ShieldPressed;
            bool jammer = inner.JammerPressed;
            return boost || shield || jammer;
        }

        private void FreezeTime()
        {
            Time.timeScale = 0f;
            _isTimeFrozenByTutorial = true;
        }

        private bool IsValidIndex(int index)
        {
            return index >= 0 && index < _sections.Count;
        }

        private void ValidateSections()
        {
            float previousGoal = float.NegativeInfinity;
            for (int i = 0; i < _sections.Count; i++)
            {
                TutorialSection section = _sections[i];
                if (section.GoalDistance <= section.StartDistance)
                {
                    Debug.LogWarning($"TutorialDirector: 区間 {i + 1}（{section.Name}）のゴールがスタート以前です", this);
                }

                if (section.StartDistance < previousGoal)
                {
                    Debug.LogWarning($"TutorialDirector: 区間 {i + 1}（{section.Name}）のスタートが、前の区間のゴールより手前です", this);
                }

                previousGoal = section.GoalDistance;
            }
        }

        private void Log(string message)
        {
            if (_showDebugLogs)
            {
                Debug.Log($"TutorialDirector: {message}", this);
            }
        }

        // ---------------------------------------------------------------
        // 推奨値
        // ---------------------------------------------------------------

        // 区間の並びの推奨値（ApplyRecommendedLayout と既定の区間で使う）。コースは一直線で、区間を距離で並べる。
        // 移動の区間は、障害物4枚を区間の長さの1/5ずつの間隔で置く（⑤の既定の配置）。700mなら140m間隔（約45m/sで約3秒）。
        // フィードバック（2026-12-08）：「障害物の間隔を広げて、移動中に見やすくしたい」→ 450m（90m間隔・約2秒）から延ばした。
        public const float RecommendedFirstStartDistance = 30f;
        public const float RecommendedSectionGap = 80f;
        public const float RecommendedMovementSectionLength = 700f;
        public const float RecommendedNpcSectionLength = 450f;

        // 推奨の並びのときに要るコースの長さ（最後の区間のゴール 3450m ＋ RaceManager のゴールまでの余白）。ビルダーのコースの長さの既定値と揃える。
        public const float RecommendedCourseLength = 3500f;

        // シールドの区間の推奨値（ApplyRecommendedShieldSettings と既定の区間で使う）。
        // 警告を撃つ1.5秒前に出す分、3発目が届くまでに時間がかかるので、800m にする。
        public const float RecommendedShieldSectionLength = 800f;
        public const float RecommendedShieldNpcOffset = -30f;
        public const int RecommendedShieldShotCount = 3;
        // 走り出してから、1発目を狙い始める（警告を出す）までの秒数。実際に撃つのは、さらに警告の秒数の後。
        public const float RecommendedShieldFirstShotDelay = 2f;
        public const float RecommendedShieldShotInterval = 3f;
        public const float RecommendedShieldNpcSpeedMultiplier = 0.9f;
        public const float RecommendedShieldDelayAfterRecovery = 0.5f;

        // 警告を出してから撃つまでの秒数（撃った瞬間の警告では、弾が届くまで約0.7秒しかなく、トラッキング入力では間に合わなさそうなため。トラッキングでは未検証）。
        public const float RecommendedShieldWarningLeadTime = 1.5f;

        // 区間の種類ごとの推奨の長さ。
        public static float GetRecommendedSectionLength(ETutorialSectionKind kind)
        {
            switch (kind)
            {
                case ETutorialSectionKind.MoveLateral:
                case ETutorialSectionKind.MoveVertical:
                    return RecommendedMovementSectionLength;
                case ETutorialSectionKind.Shield:
                    return RecommendedShieldSectionLength;
                default:
                    return RecommendedNpcSectionLength;
            }
        }

        // 区間のスタート・ゴールを、推奨の並びにする（説明文・NPCの設定などは変えない）。最後の区間のゴールの距離を返す。
        public float ApplyRecommendedLayout()
        {
            return ApplyRecommendedLayout(_sections);
        }

        private static float ApplyRecommendedLayout(List<TutorialSection> sections)
        {
            float start = RecommendedFirstStartDistance;
            float goal = start;
            foreach (TutorialSection section in sections)
            {
                goal = start + GetRecommendedSectionLength(section.Kind);
                section.SetStartDistance(start);
                section.SetGoalDistance(goal);
                start = goal + RecommendedSectionGap;
            }

            return goal;
        }

        // 既定の区間（仮の文言。距離は推奨の並び：左右 30–730m、上下 810–1510m、ブースト 1590–2040m、妨害弾 2120–2570m、シールド 2650–3450m）。
        private static List<TutorialSection> CreateDefaultSections()
        {
            List<TutorialSection> sections = new List<TutorialSection>
            {
                new TutorialSection("左右移動", ETutorialSectionKind.MoveLateral, 0f, 0f,
                    "体を左右に傾けると、左右に移動できます。\n道をふさぐ障害物を、空いている側によけて進もう！",
                    "左右に動いて障害物をよけよう", false, false, false),
                new TutorialSection("上下移動", ETutorialSectionKind.MoveVertical, 0f, 0f,
                    "上下にも移動できます。\n上や下をふさぐ障害物を、空いている側によけて進もう！",
                    "上下に動いて障害物をよけよう", false, false, false),
                new TutorialSection("ブースト", ETutorialSectionKind.Boost, 0f, 0f,
                    "ブーストを使うと、一気に加速できます。\n前を飛ぶ相手をブーストで追い抜いて、先にゴールしよう！",
                    "ブーストで相手を追い抜こう", true, false, false).WithNpc(40f),
                new TutorialSection("妨害弾", ETutorialSectionKind.Jammer, 0f, 0f,
                    "妨害弾を撃つと、前の相手のじゃまができます。\n今はブーストのゲージが溜まっていないので、ブーストは使えません。\n妨害弾を当てて追い抜こう！",
                    "妨害弾を当てて追い抜こう", false, false, true).WithNpc(30f),
                new TutorialSection("シールド", ETutorialSectionKind.Shield, 0f, 0f,
                    "後ろの相手が妨害弾を撃ってきます。\n警告が出たら、シールドで防ごう！",
                    "シールドで妨害弾を防ごう", false, true, false)
                    .WithNpc(RecommendedShieldNpcOffset, RecommendedShieldShotCount, RecommendedShieldFirstShotDelay, RecommendedShieldShotInterval,
                        RecommendedShieldNpcSpeedMultiplier)
                    .WithShieldRecoveryWait(true, RecommendedShieldDelayAfterRecovery)
                    .WithWarningLead(RecommendedShieldWarningLeadTime)
            };

            ApplyRecommendedLayout(sections);
            return sections;
        }
    }
}
