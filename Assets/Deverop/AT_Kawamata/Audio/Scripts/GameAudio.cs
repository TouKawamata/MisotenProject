using System.Collections.Generic;
using UnityEngine;

// GameSceneの音の窓口。RaceManager・Player・爆弾のイベントを購読し、空欄でない音だけ鳴らす（StunPresentationと同じ作り）。
// ・スタート前：シーン開始から歓声を流し、スタートの演出で一人称（Mainカメラ）に切り替わったらフェードアウトする。
//   カウントダウンの音を鳴らし、GOでSceneAudioBaseのBGMを流し始める。
// ・ゴール後：PlayerがゴールしたらBGMを止め、着地するまで着地中の音を鳴らす。ポーズ用のカメラに切り替わったら歓声を流し、
//   リザルトへ移り始めたら遷移の音を鳴らして、歓声をフェードアウトする。
//   歓声はフェードで消すため、AudioManagerのBGMに登録する（SEにはフェードが無い）。
// ・爆弾以外はPlayerの音だけ鳴らす。爆弾はだれが起こしても、爆発した場所で3Dで鳴らす。
// ・ポーズ中のBGM停止とポーズメニューのSEは、PauseMenuが直接AudioManagerを呼んでいるので、ここでは扱わない。
public sealed class GameAudio : SceneAudioBase
{
    // カウントダウンの音を鳴らし始める数（音が「3, 2, 1, GO」で入っているため）。
    private const int CountdownSEStartCount = 3;

    [Header("参照")]
    [SerializeField] private RaceManager _raceManager;

    [Tooltip("シーンのPlayer（PlayerManager）")]
    [SerializeField] private RacerManagerBase _player;

    [Header("スタート前")]
    [Tooltip("シーン開始から流す歓声（AudioManagerのBGMに登録したもの）。一人称に切り替わったらフェードアウトする。空欄なら流さない")]
    [SerializeField] private string _preStartCheer;

    [Tooltip("一人称に切り替わってから、歓声が消えきるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _preStartCheerFadeOutSeconds = 1.5f;

    [Tooltip("GOでBGMを流し始めるときのフェードインの秒数。0ならGOと同時に最大の音量で鳴る")]
    [Min(0f)]
    [SerializeField] private float _raceBGMFadeInSeconds;

    [Header("ゴール後")]
    [Tooltip("Playerがゴールしてから、BGMが消えきるまでの秒数。0ならすぐ止める")]
    [Min(0f)]
    [SerializeField] private float _goalBGMFadeOutSeconds = 0.5f;

    [Tooltip("ゴールしてから着地するまで鳴らす音（ループ。着地したら止める）")]
    [SerializeField] private string _landingLoopSE;

    [Tooltip("ポーズ用のカメラに切り替わったときに流す歓声（AudioManagerのBGMに登録したもの）。リザルトへ移り始めたらフェードアウトする")]
    [SerializeField] private string _goalCheer;

    [Tooltip("ポーズ用のカメラに切り替わってから、歓声が最大の音量になるまでの秒数。0なら切り替わりと同時に最大の音量で鳴る")]
    [Min(0f)]
    [SerializeField] private float _goalCheerFadeInSeconds;

    [Tooltip("リザルトへ移り始めたとき（画面を閉じる演出の始まり）")]
    [SerializeField] private string _resultTransitionSE;

    [Header("SE：レースの進行")]
    [Tooltip("カウントダウン（3, 2, 1, GOまで入った1本の音）。3のときに1回だけ鳴らす")]
    [SerializeField] private string _countdownSE;

    [Tooltip("Playerがゴールしたとき")]
    [SerializeField] private string _goalSE;

    [Header("SE：Playerの操作")]
    [Tooltip("ブースト中ずっと鳴らす音（ループ。ブーストが終わったら止める）")]
    [SerializeField] private string _boostLoopSE;

    [Tooltip("シールドを展開したとき")]
    [SerializeField] private string _shieldStartSE;

    [Tooltip("シールドを展開してから、展開の音を鳴らすまでの秒数（演出の見た目に合わせる）")]
    [Min(0f)]
    [SerializeField] private float _shieldStartSEDelay = 0.15f;

    [Tooltip("シールドで相手のブーストや妨害弾を防いだとき")]
    [SerializeField] private string _shieldBlockSE;

    [Tooltip("妨害弾を撃ったとき")]
    [SerializeField] private string _jammerFireSE;

    [Tooltip("自分の妨害弾が相手に当たったときの、自分の喜ぶリアクション（「やったー」など）")]
    [SerializeField] private string _jammerHitVoice;

    [Header("SE：やられ")]
    [Tooltip("スタンしたとき・妨害弾を受けたとき（被弾）")]
    [SerializeField] private string _damageSE;

    [Header("SE：コース")]
    [Tooltip("加速リングをくぐったとき")]
    [SerializeField] private string _speedUpRingSE;

    [Tooltip("減速リングをくぐったとき")]
    [SerializeField] private string _slowDownRingSE;

    [Tooltip("爆弾が爆発したとき（爆発した場所で3Dで鳴らす。CPUが起こした爆発も鳴る）")]
    [SerializeField] private string _bombSE;

    [Tooltip("トンネルの壁に当たったとき")]
    [SerializeField] private string _wallHitSE;

    [Tooltip("この強さ（0＝かすめた〜1＝正面から）より弱く壁に当たったときは鳴らさない")]
    [Range(0f, 1f)]
    [SerializeField] private float _wallHitMinStrength = 0.2f;

    private GoalPresentation _goalPresentation;
    private PlayerFlightController _flight;
    private JammerLauncher _jammerLauncher;
    private readonly List<Bomb> _bombs = new List<Bomb>();
    private RaceIntroBase _raceIntro;
    private bool _isPreStartCheerPlaying;

    protected override void Awake()
    {
        base.Awake();

        _raceIntro = FindAnyObjectByType<RaceIntroBase>();
        if (_raceIntro != null)
        {
            _raceIntro.GameplayViewShown += OnGameplayViewShown;
        }

        // 爆弾はCourseGimmickPlacerがエディタで置いたもの（シーンに保存済み）なので、ここで全部拾える。
        foreach (Bomb bomb in FindObjectsByType<Bomb>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            bomb.Exploded += OnBombExploded;
            _bombs.Add(bomb);
        }

        _goalPresentation = FindAnyObjectByType<GoalPresentation>();
        if (_goalPresentation != null)
        {
            _goalPresentation.PlayerLanded += OnPlayerLanded;
            _goalPresentation.PoseCameraShown += OnPoseCameraShown;
            _goalPresentation.Exiting += OnGoalExiting;
        }

        if (_raceManager == null || _player == null)
        {
            Debug.LogError("GameAudio: Race Manager / Player が未設定です", this);
            return;
        }

        _raceManager.CountdownChanged += OnCountdownChanged;
        _raceManager.RaceStarted += OnRaceStarted;
        _raceManager.RacerFinished += OnRacerFinished;

        _player.BoostStarted += OnBoostStarted;
        _player.BoostEnded += OnBoostEnded;
        _player.ShieldStarted += OnShieldStarted;
        _player.ShieldBlocked += OnShieldBlocked;
        _player.StunStarted += OnDamaged;
        _player.JammerHit += OnJammerHit;
        _player.JammerLanded += OnJammerLanded;
        _player.GimmickActivated += OnGimmickActivated;

        _flight = _player.FlightController;
        if (_flight != null)
        {
            _flight.WallHit += OnWallHit;
        }

        _jammerLauncher = _player.JammerLauncher;
        if (_jammerLauncher != null)
        {
            _jammerLauncher.Fired += OnJammerFired;
        }
    }

    // BGMはシーン開始ではなくGOから流す（OnRaceStarted）。それまでは歓声を流す。
    protected override void Start()
    {
        // RaceManagerが無いとGOが来ないので、元どおりシーン開始からBGMを流す。
        if (_raceManager == null)
        {
            PlaySceneBGM();
            return;
        }

        if (!string.IsNullOrEmpty(_preStartCheer))
        {
            PlayBGM(_preStartCheer);
            _isPreStartCheerPlaying = true;
        }
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();

        // シーンを抜けるときにループの音が残らないようにする（AudioManagerは次のシーンにも残るため）。
        StopSE(_boostLoopSE);
        StopSE(_landingLoopSE);

        if (_raceIntro != null)
        {
            _raceIntro.GameplayViewShown -= OnGameplayViewShown;
        }

        foreach (Bomb bomb in _bombs)
        {
            if (bomb != null)
            {
                bomb.Exploded -= OnBombExploded;
            }
        }

        if (_goalPresentation != null)
        {
            _goalPresentation.PlayerLanded -= OnPlayerLanded;
            _goalPresentation.PoseCameraShown -= OnPoseCameraShown;
            _goalPresentation.Exiting -= OnGoalExiting;
        }

        if (_raceManager != null)
        {
            _raceManager.CountdownChanged -= OnCountdownChanged;
            _raceManager.RaceStarted -= OnRaceStarted;
            _raceManager.RacerFinished -= OnRacerFinished;
        }

        if (_player != null)
        {
            _player.BoostStarted -= OnBoostStarted;
            _player.BoostEnded -= OnBoostEnded;
            _player.ShieldStarted -= OnShieldStarted;
            _player.ShieldBlocked -= OnShieldBlocked;
            _player.StunStarted -= OnDamaged;
            _player.JammerHit -= OnJammerHit;
            _player.JammerLanded -= OnJammerLanded;
            _player.GimmickActivated -= OnGimmickActivated;
        }

        if (_flight != null)
        {
            _flight.WallHit -= OnWallHit;
        }

        if (_jammerLauncher != null)
        {
            _jammerLauncher.Fired -= OnJammerFired;
        }
    }

    // カウントダウンの音は3, 2, 1, GOまで入った1本なので、3のときに1回だけ鳴らす。
    // スタートの演出が無いとき・一人称に切り替わらずに終わったときも、カウントダウンが始まったら歓声を消す。
    private void OnCountdownChanged(int count)
    {
        FadeOutPreStartCheer();

        if (count == CountdownSEStartCount)
        {
            PlaySE(_countdownSE);
        }
    }

    private void OnGameplayViewShown() => FadeOutPreStartCheer();

    // ポーズからの再開のカウントダウンでは来ない（レースの開始の1回だけ）。
    private void OnRaceStarted()
    {
        _isPreStartCheerPlaying = false;
        PlaySceneBGM(_raceBGMFadeInSeconds);
    }

    // 1回だけ。ポーズからの再開のカウントダウンで、レースのBGMを止めないようにする。
    private void FadeOutPreStartCheer()
    {
        if (!_isPreStartCheerPlaying)
        {
            return;
        }

        _isPreStartCheerPlaying = false;
        StopBGM(_preStartCheerFadeOutSeconds);
    }

    private void OnRacerFinished(IReadOnlyRacerData data)
    {
        if (data == null || !data.IsPlayer)
        {
            return;
        }

        PlaySE(_goalSE);
        StopBGM(_goalBGMFadeOutSeconds);

        // 前のループが残っていても二重にならないよう、止めてから鳴らす。
        StopSE(_landingLoopSE);
        PlayLoopSE(_landingLoopSE);
    }

    private void OnPlayerLanded() => StopSE(_landingLoopSE);

    private void OnPoseCameraShown() => PlayBGM(_goalCheer, _goalCheerFadeInSeconds);

    // 着地の前に移ることもある（Playerの見た目を動かせなかったとき）ので、着地中の音もここで止める。
    private void OnGoalExiting()
    {
        StopSE(_landingLoopSE);
        PlaySE(_resultTransitionSE);
        StopBGM();
    }

    private void OnBoostStarted()
    {
        // 前のループが残っていても二重にならないよう、止めてから鳴らす。
        StopSE(_boostLoopSE);
        PlayLoopSE(_boostLoopSE);
    }

    private void OnBoostEnded() => StopSE(_boostLoopSE);

    private void OnShieldStarted() => PlaySE(_shieldStartSE, _shieldStartSEDelay);

    private void OnShieldBlocked() => PlaySE(_shieldBlockSE);

    private void OnDamaged() => PlaySE(_damageSE);

    private void OnJammerHit(JammerTypeProfile type) => PlaySE(_damageSE);

    private void OnJammerFired(JammerTypeProfile type) => PlaySE(_jammerFireSE);

    private void OnJammerLanded(JammerTypeProfile type, EJammerHitResult result)
    {
        if (result == EJammerHitResult.Hit)
        {
            PlaySE(_jammerHitVoice);
        }
    }

    private void OnGimmickActivated(CourseGimmickBase gimmick)
    {
        if (gimmick is SpeedRing ring)
        {
            PlaySE(ring.IsSlowing ? _slowDownRingSE : _speedUpRingSE);
        }
    }

    private void OnBombExploded(Vector3 center) => PlaySE3D(_bombSE, center);

    private void OnWallHit(float strength)
    {
        if (strength >= _wallHitMinStrength)
        {
            PlaySE(_wallHitSE);
        }
    }
}
