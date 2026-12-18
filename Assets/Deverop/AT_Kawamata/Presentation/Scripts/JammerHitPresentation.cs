using AT_Murayama.SpeedRingPostProcess;
using UnityEngine;

// 妨害弾を受けたときの演出の窓口。レーサー（PlayerManager）のJammerHitを購読し、各演出のPlay／Stopを呼ぶ（シールドで防いだときは出ない）。
// 演出ごとに、InspectorのチェックでON／OFFできる（再生中に切り替えてもよい）。未設定の演出は飛ばす。
// ・画面のノイズ（高橋さんのScreenNoiseEffectController）：スタンの演出と同じものを使うので、スタン中はスタンに任せて触らない。
// ・ポストプロセス（村山さんのSpeedRingPostProcessEffect）：減速リングの見た目を、色だけ変えて出す。減速リング自体の色は変わらない。
// 画面全体にかかる演出なので、Playerプレハブにだけ置く。どちらもシーンに置くため、シーンのPlayerのインスタンス側で割り当てる。
public class JammerHitPresentation : MonoBehaviour
{
    [SerializeField] private RacerManagerBase _racer;

    [Header("画面のノイズ")]
    [Tooltip("ON：妨害弾を受けたとき、画面のノイズを出す")]
    [SerializeField] private bool _useNoise = true;

    [Tooltip("シーンに置いたScreenNoiseEffectController")]
    [SerializeField] private ScreenNoiseEffectController _screenNoise;

    [Tooltip("再生するプリセット名。空なら、ScreenNoiseEffectControllerで選ばれているプリセットを再生する")]
    [SerializeField] private string _screenNoisePresetName;

    [Tooltip("ノイズを出す秒数。0なら、妨害弾の効果が続く間ずっと出す")]
    [Min(0f)]
    [SerializeField] private float _noiseDuration = 1f;

    [Header("ポストプロセス（減速リングの色違い）")]
    [Tooltip("ON：妨害弾を受けたとき、減速リングの見た目を下の色で出す")]
    [SerializeField] private bool _usePostProcess = true;

    [Tooltip("シーンに置いたSpeedRingPostProcessEffect")]
    [SerializeField] private SpeedRingPostProcessEffect _ringPostProcess;

    [Tooltip("ポストプロセスを出す秒数。0なら、妨害弾の効果が続く間ずっと出す")]
    [Min(0f)]
    [SerializeField] private float _postProcessDuration;

    [Tooltip("ポストプロセスの強さ")]
    [Range(0f, 1f)]
    [SerializeField] private float _postProcessStrength = 1f;

    [Tooltip("減速リングの代わりに使う色（初期値は青紫）")]
    [SerializeField] private SpeedRingColorSet _postProcessColors = new SpeedRingColorSet
    {
        vignetteColor = new Color(0.42f, 0.32f, 0.95f, 0.38f),
        patternColor = new Color(0.6f, 0.45f, 1.3f, 1f),
        accentColor = new Color(0.9f, 0.78f, 1.45f, 1f),
    };

    // 各演出を止めるまでの残り秒数（ゲームの時間）。
    private float _noiseRemainingTime;
    private float _postProcessRemainingTime;

    private void Awake()
    {
        if (_racer == null)
        {
            Debug.LogError("JammerHitPresentation: Racer が未設定です", this);
            return;
        }

        _racer.JammerHit += OnJammerHit;
        _racer.StunStarted += OnStunStarted;
    }

    private void OnDestroy()
    {
        if (_racer == null)
        {
            return;
        }

        _racer.JammerHit -= OnJammerHit;
        _racer.StunStarted -= OnStunStarted;
    }

    // 演出中に無効になると、Updateで止められず残ってしまうので、ここで止める。
    private void OnDisable()
    {
        StopNoise();
        StopPostProcess();
    }

    private void Update()
    {
        if (_noiseRemainingTime > 0f)
        {
            float remainingTime = _noiseRemainingTime - Time.deltaTime;
            if (remainingTime <= 0f || !_useNoise)
            {
                StopNoise();
            }
            else
            {
                _noiseRemainingTime = remainingTime;
            }
        }

        if (_postProcessRemainingTime > 0f)
        {
            float remainingTime = _postProcessRemainingTime - Time.deltaTime;
            if (remainingTime <= 0f || !_usePostProcess)
            {
                StopPostProcess();
            }
            else
            {
                _postProcessRemainingTime = remainingTime;
            }
        }
    }

    private void OnJammerHit(JammerTypeProfile type)
    {
        // イベントは無効のときも届くので、止められない演出を始めないようにする。
        if (!isActiveAndEnabled)
        {
            return;
        }

        PlayNoise(_noiseDuration > 0f ? _noiseDuration : type.EffectDuration);
        PlayPostProcess(_postProcessDuration > 0f ? _postProcessDuration : type.EffectDuration);
    }

    // スタンの演出が同じノイズを使い始めるので、こちらからは止めないようにする。
    private void OnStunStarted()
    {
        _noiseRemainingTime = 0f;
    }

    private void PlayNoise(float duration)
    {
        if (!_useNoise || _screenNoise == null || duration <= 0f || _racer.IsStunned)
        {
            return;
        }

        _noiseRemainingTime = Mathf.Max(_noiseRemainingTime, duration);
        if (string.IsNullOrEmpty(_screenNoisePresetName))
        {
            _screenNoise.Play();
        }
        else
        {
            _screenNoise.PlayPreset(_screenNoisePresetName);
        }
    }

    private void StopNoise()
    {
        if (_noiseRemainingTime <= 0f)
        {
            return;
        }

        _noiseRemainingTime = 0f;
        if (_screenNoise != null)
        {
            _screenNoise.Stop();
        }
    }

    private void PlayPostProcess(float duration)
    {
        if (!_usePostProcess || _ringPostProcess == null || duration <= 0f)
        {
            return;
        }

        _postProcessRemainingTime = Mathf.Max(_postProcessRemainingTime, duration);
        _ringPostProcess.PlaySlowDown(this, _postProcessStrength, _postProcessColors);
    }

    private void StopPostProcess()
    {
        if (_postProcessRemainingTime <= 0f)
        {
            return;
        }

        _postProcessRemainingTime = 0f;
        if (_ringPostProcess != null)
        {
            _ringPostProcess.StopSlowDown(this);
        }
    }
}
