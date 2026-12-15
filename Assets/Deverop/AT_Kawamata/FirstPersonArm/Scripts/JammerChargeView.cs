using UnityEngine;

// 1人称の溜め弾の見た目。FirstPersonArmsPresentationが、妨害弾の構えの間だけ表示する。
// 手（Anchor）の右前に置き、小刻みに大小しながら大きくして、放つ直前に本弾と同じ大きさにする（計算はJammerChargeCurve）。
// 大きくなっても手と重ならず、カメラにもめり込まないよう、半径に合わせて右・前へ離す。本弾もこの位置から出す（JammerLauncher.Muzzle）。
// 溜めと本弾でエフェクトを変えられるよう、Effect Prefabは本弾（JammerProjectile）とは別に設定する。
public class JammerChargeView : MonoBehaviour
{
    [Tooltip("溜めのエフェクト。大きさはスケールで変えるので、パーティクルのScaling ModeはHierarchyにする")]
    [SerializeField] private GameObject _effectPrefab;

    [Tooltip("スケール1のときのエフェクトの半径（m）。手から離す距離の計算に使う")]
    [Min(0f)]
    [SerializeField] private float _effectRadius = 0.5f;

    [Header("位置")]
    [Tooltip("溜め弾を出す手の骨")]
    [SerializeField] private Transform _anchor;

    [Tooltip("手の骨からのズレ（カメラから見た右・上・前。m）。弾の半径の分は、これとは別に右・前へ離す")]
    [SerializeField] private Vector3 _anchorOffset = new Vector3(0.15f, 0.1f, 0.05f);

    [Tooltip("弾が大きくなるのに合わせて右へ離す量（弾の半径に対する割合）。手と重なるときは大きくする")]
    [Min(0f)]
    [SerializeField] private float _sideRatio = 0.7f;

    [Header("大きさ（本弾を1とした比）")]
    [Tooltip("溜め始めの大きさ")]
    [Range(0f, 1f)]
    [SerializeField] private float _startRatio = 0.08f;

    [Tooltip("大きくなり方。1で一定、大きいほど最後に一気に大きくなる")]
    [Min(0.1f)]
    [SerializeField] private float _growthPower = 2.5f;

    [Tooltip("小刻みな大小の幅（今の大きさに対する割合）。放つ直前には0になる")]
    [Range(0f, 1f)]
    [SerializeField] private float _pulseAmplitude = 0.15f;

    [Tooltip("小刻みな大小の回数（回/秒）")]
    [Min(0f)]
    [SerializeField] private float _pulseFrequency = 12f;

    private GameObject _effect;
    private float _elapsed;

    private void Awake()
    {
        if (_effectPrefab == null || _anchor == null)
        {
            Debug.LogError("JammerChargeView: Effect Prefab / Anchor が未設定です", this);
            return;
        }

        _effect = Instantiate(_effectPrefab, transform, false);
        _effect.SetActive(false);
    }

    public void Show()
    {
        _elapsed = 0f;
        if (_effect != null)
        {
            _effect.SetActive(true);
        }
    }

    public void Hide()
    {
        if (_effect != null)
        {
            _effect.SetActive(false);
        }
    }

    // 腕のポーズを決めた後に呼ぶ。progress：溜めの進み（0～1）、fullScale：本弾のスケール。
    public void UpdateCharge(float progress, float fullScale, float deltaTime)
    {
        if (_anchor == null)
        {
            return;
        }

        _elapsed += deltaTime;
        float scale = fullScale * JammerChargeCurve.Evaluate(progress, _elapsed, _startRatio, _growthPower, _pulseAmplitude, _pulseFrequency);

        // 親（カメラの子）から見た位置で決めるので、この後でカメラが動いてもズレない。
        Vector3 handPosition = transform.parent.InverseTransformPoint(_anchor.position);

        // 親は視野角に合わせて縦横に広がる（FirstPersonArmsPresentation）。弾は本弾と同じ大きさにするので、その分を打ち消す。
        Vector3 parentScale = transform.parent.localScale;
        float radius = _effectRadius * scale;
        transform.localPosition = handPosition + _anchorOffset + new Vector3(radius * _sideRatio / parentScale.x, 0f, radius / parentScale.z);
        transform.localScale = new Vector3(scale / parentScale.x, scale / parentScale.y, scale / parentScale.z);
    }
}
