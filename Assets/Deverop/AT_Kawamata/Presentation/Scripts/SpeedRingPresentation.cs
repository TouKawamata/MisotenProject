using UnityEngine;

// 加速リング・減速リングを通ったときの演出の窓口。レーサー（PlayerManager）のGimmickActivatedを購読し、SpeedRingのときだけ各演出のPlay／Stopを呼ぶ。
// 演出を足すときは、BoostPresentationと同じく、Play／Stopを持つコンポーネントを作ってここから呼ぶ（SpeedRing・PlayerManagerは演出を直接触らない）。
// ・加速リング：FOVを一瞬広げ、加速している間（リングの効果時間）だけ集中線・ラジアルブラー（ブーストと同じもの）を出す。続けて通ったときは、その分だけ延ばす。
// ・減速リング：今は演出なし（足すときはPlaySlowDownEffectに書く）。
// リングには「効果が終わった」イベントがないため、ShieldBlockPresentationと同じく、効果時間をここで数えてStopを呼ぶ。
// 画面全体にかかる演出なので、Playerプレハブにだけ置く（CPURacerには置かない）。未設定の演出は飛ばすので、必要なものだけ割り当てればよい。
// BoostPresentationと同じく、Playerプレハブの中で完結するため、VContainerには登録せずAwake／OnDestroyで購読・解除する。
public class SpeedRingPresentation : MonoBehaviour
{
    [SerializeField] private RacerManagerBase _playerManager;

    [Header("強さ")]
    [Tooltip("集中線・ラジアルブラーの強さ。ブースト中の強さに対する割合（0～1）")]
    [Range(0f, 1f)]
    [SerializeField] private float _screenEffectStrength = 0.7f;
    [Tooltip("FOVを一瞬広げる量。1でBoostCameraEffectの「強さ1のときに広げる量」になる")]
    [Range(0f, 1f)]
    [SerializeField] private float _fieldOfViewKickStrength = 0.5f;

    [Header("加速リングの演出")]
    [Tooltip("FOVを一瞬広げる（ブーストのカメラ演出と同じコンポーネントを使う）")]
    [SerializeField] private BoostCameraEffect _cameraEffect;

    [Tooltip("加速している間の集中線（ブーストと同じコンポーネントを使う）")]
    [SerializeField] private SpeedLineEffect _speedLines;

    [Tooltip("加速している間のラジアルブラー（ブーストと同じコンポーネントを使う）")]
    [SerializeField] private RadialBlurEffect _radialBlur;

    // 集中線・ラジアルブラーを止めるまでの残り秒数（ゲームの時間。押し出しと同じく、ヒットストップ中は進まない）。
    private float _speedUpRemainingTime;

    private void Awake()
    {
        if (_playerManager == null)
        {
            Debug.LogError("SpeedRingPresentation: Player Manager が未設定です", this);
            return;
        }

        _playerManager.GimmickActivated += OnGimmickActivated;
    }

    private void OnDestroy()
    {
        if (_playerManager == null)
        {
            return;
        }

        _playerManager.GimmickActivated -= OnGimmickActivated;
    }

    private void Update()
    {
        if (_speedUpRemainingTime <= 0f)
        {
            return;
        }

        _speedUpRemainingTime -= Time.deltaTime;
        if (_speedUpRemainingTime <= 0f)
        {
            StopSpeedUpEffect();
        }
    }

    // 演出中に無効になると、Updateで止められず残ってしまうので、ここで止める。
    private void OnDisable()
    {
        _speedUpRemainingTime = 0f;
        StopSpeedUpEffect();
    }

    // コースギミックが自分に効果を出した瞬間。SpeedRingのときだけ、加速／減速で演出を分ける。
    private void OnGimmickActivated(CourseGimmickBase gimmick)
    {
        // イベントは無効のときも届くので、止められない演出を始めないようにする。
        if (!isActiveAndEnabled || gimmick is not SpeedRing ring)
        {
            return;
        }

        if (ring.IsSlowing)
        {
            PlaySlowDownEffect();
        }
        else
        {
            PlaySpeedUpEffect(ring.Duration);
        }
    }

    // 加速リングを通ったとき。duration：加速の効果時間（秒）。
    private void PlaySpeedUpEffect(float duration)
    {
        if (_cameraEffect != null)
        {
            _cameraEffect.PlayFieldOfViewKick(_fieldOfViewKickStrength);
        }

        _speedUpRemainingTime = Mathf.Max(_speedUpRemainingTime, duration);

        if (_speedLines != null)
        {
            _speedLines.Play(this, _screenEffectStrength);
        }

        if (_radialBlur != null)
        {
            _radialBlur.Play(this, _screenEffectStrength);
        }
    }

    // 加速の効果時間が終わったとき。ブーストなどがまだ使っていれば、そちらの強さのまま続く。
    private void StopSpeedUpEffect()
    {
        if (_speedLines != null)
        {
            _speedLines.Stop(this);
        }

        if (_radialBlur != null)
        {
            _radialBlur.Stop(this);
        }
    }

    // 減速リングを通ったとき。
    private void PlaySlowDownEffect()
    {
    }
}
