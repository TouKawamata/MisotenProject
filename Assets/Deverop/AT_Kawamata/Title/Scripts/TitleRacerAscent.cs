using System.Collections;
using UnityEngine;

// タイトルの背景の選手。地上でひざを曲げ伸ばしし、離陸する選手はそのあと空へ上がる。
// Set upで腕を開き、空中では開いた区間を往復しながら揺れ、着地に合わせて腕を下ろす。
public sealed class TitleRacerAscent : MonoBehaviour
{
    private static readonly int IdleState = Animator.StringToHash("Idle");
    private static readonly int LandState = Animator.StringToHash("Land");
    private static readonly int KneeBendsState = Animator.StringToHash("KneeBends");

    [Tooltip("選手のモデルのAnimator")]
    [SerializeField] private Animator _animator;

    [Tooltip("足裏の炎（無くてもよい）")]
    [SerializeField] private BoostFlameView _flameView;

    [Tooltip("離陸して空へ上がるか。オフなら地上で屈伸を繰り返す")]
    [SerializeField] private bool _ascend = true;

    [Tooltip("上がらない選手が、ときどきひざの屈伸をする間隔（秒。この範囲でランダム）")]
    [SerializeField] private Vector2 _kneeBendInterval = new Vector2(1.5f, 4f);

    [Header("間隔（秒）")]
    [Tooltip("シーンが始まってから最初の屈伸をするまでの秒数（この範囲でランダム）")]
    [SerializeField] private Vector2 _firstDelay = new Vector2(0.3f, 2f);

    [Tooltip("着地してから次の屈伸をするまでの秒数（この範囲でランダム）")]
    [SerializeField] private Vector2 _waitOnGround = new Vector2(0.8f, 2f);

    [Tooltip("屈伸から離陸までの秒数（この範囲でランダム）")]
    [SerializeField] private Vector2 _waitBeforeTakeOff = new Vector2(0.3f, 1f);

    [Tooltip("上昇後に空中で待つ秒数")]
    [Min(0f)]
    [SerializeField] private float _waitInSky = 1.2f;

    [Header("上昇・下降")]
    [Tooltip("離陸のモーションを始めてから体が浮き始めるまでの秒数")]
    [Min(0f)]
    [SerializeField] private float _takeOffLead = 0.35f;

    [Tooltip("上がる高さの上限（m）")]
    [Min(0f)]
    [SerializeField] private float _riseHeight = 10f;

    [Tooltip("頭が画面に収まるように高さを制限する")]
    [SerializeField] private bool _keepInCamera = true;

    [Tooltip("画面の上端から頭まで空ける割合")]
    [Range(0f, 1f)]
    [SerializeField] private float _screenMargin = 0.12f;

    [Tooltip("上がりきるまでの秒数（だんだん速くなる）")]
    [Min(0.1f)]
    [SerializeField] private float _riseSeconds = 2.2f;

    [Tooltip("降りてくるまでの秒数（だんだん遅くなる）")]
    [Min(0.1f)]
    [SerializeField] private float _descendSeconds = 2.4f;

    [Tooltip("モーションを切り替えるときのクロスフェードの秒数")]
    [Min(0f)]
    [SerializeField] private float _fadeSeconds = 0.25f;

    [Header("空中のモーション（Set up）")]
    [Tooltip("腕を開くまでの秒数")]
    [Min(0.01f)]
    [SerializeField] private float _armsOpenSeconds = 1.1f;

    [Tooltip("腕を開いた区間を往復するときの片道の秒数")]
    [Min(0.1f)]
    [SerializeField] private float _wobbleSeconds = 0.8f;

    [Tooltip("着地に合わせて腕を下ろすのにかける秒数")]
    [Min(0.01f)]
    [SerializeField] private float _armsCloseSeconds = 0.9f;

    [Tooltip("Set upで腕を開いている区間（0＝最初、1＝最後）")]
    [SerializeField] private Vector2 _armsOpenRange = new Vector2(0.27f, 0.51f);

    [Tooltip("Set upで腕を下ろし終える位置（0＝最初、1＝最後）")]
    [Range(0f, 1f)]
    [SerializeField] private float _armsClosedRate = 0.7f;

    [Header("空中のふらつき")]
    [Tooltip("左右と前後に揺れる幅（m）。上下はこの半分")]
    [Min(0f)]
    [SerializeField] private float _swayDistance = 0.6f;

    [Tooltip("前後と左右に傾く最大角度（度）")]
    [Min(0f)]
    [SerializeField] private float _swayAngle = 10f;

    [Tooltip("揺れの速さ（時間の倍率）")]
    [Min(0f)]
    [SerializeField] private float _swaySpeed = 0.8f;

    private Vector3 _groundPosition;
    private Quaternion _groundRotation;
    private float _swaySeed;
    private float _height;
    private float _setUpStartRate;

    private void Start()
    {
        _groundPosition = transform.position;
        _groundRotation = transform.rotation;
        _swaySeed = Random.Range(0f, 1000f);
        _height = _ascend ? GetRiseHeight() : 0f;

        // 全員が同じ動きにならないよう、待機のモーションを途中から始める。
        _animator.Play(IdleState, 0, Random.value);
        SetFlames(hidden: true, boosting: false);

        StartCoroutine(_height > 0f ? AscentLoop() : KneeBendLoop());
    }

    private float GetRiseHeight()
    {
        Camera camera = _keepInCamera ? Camera.main : null;
        if (camera == null)
        {
            return _riseHeight;
        }

        float bodyHeight = 0f;
        foreach (var mesh in _animator.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            bodyHeight = Mathf.Max(bodyHeight, mesh.bounds.size.y);
        }

        // 揺れの範囲の四隅でも頭が上端にかからない高さを探す。
        float low = 0f;
        float high = _riseHeight;
        for (int i = 0; i < 16; i++)
        {
            float mid = (low + high) * 0.5f;
            Vector3 head = _groundPosition + Vector3.up * (mid + bodyHeight + _swayDistance * 0.5f);
            bool fits = true;
            for (int corner = 0; corner < 4; corner++)
            {
                float x = (corner & 1) == 0 ? -_swayDistance : _swayDistance;
                float z = (corner & 2) == 0 ? -_swayDistance : _swayDistance;
                Vector3 point = camera.WorldToViewportPoint(head + new Vector3(x, 0f, z));
                if (point.z <= 0f || point.y > 1f - _screenMargin)
                {
                    fits = false;
                    break;
                }
            }

            if (fits) low = mid;
            else high = mid;
        }

        return low;
    }

    private IEnumerator KneeBendLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(_kneeBendInterval.x, _kneeBendInterval.y));
            yield return KneeBendOnce();
        }
    }

    private IEnumerator KneeBendOnce()
    {
        _animator.CrossFadeInFixedTime(KneeBendsState, _fadeSeconds, 0, 0f);
        yield return null;
        yield return WaitForMotion(KneeBendsState, 0.5f);
        _animator.CrossFadeInFixedTime(IdleState, _fadeSeconds, 0, 0f);
    }

    private WaitForSeconds WaitForMotion(int state, float minimum)
    {
        AnimatorStateInfo info = _animator.IsInTransition(0)
            ? _animator.GetNextAnimatorStateInfo(0)
            : _animator.GetCurrentAnimatorStateInfo(0);
        float remaining = info.shortNameHash == state ? info.length * (1f - info.normalizedTime) : 0f;
        return new WaitForSeconds(Mathf.Max(minimum, remaining - _fadeSeconds));
    }

    private IEnumerator AscentLoop()
    {
        yield return new WaitForSeconds(Random.Range(_firstDelay.x, _firstDelay.y));

        while (true)
        {
            yield return KneeBendOnce();
            yield return new WaitForSeconds(Random.Range(_waitBeforeTakeOff.x, _waitBeforeTakeOff.y));

            _setUpStartRate = -1f;
            _animator.CrossFadeInFixedTime(LandState, _fadeSeconds, 0, 0f);
            float airSeconds = _riseSeconds + _waitInSky + _descendSeconds;
            for (float t = 0f; t < _takeOffLead; t += Time.deltaTime)
            {
                SetSetUpPose(t, airSeconds);
                yield return null;
            }

            SetFlames(hidden: false, boosting: true);

            for (float t = 0f; t < _riseSeconds; t += Time.deltaTime)
            {
                SetSetUpPose(_takeOffLead + t, airSeconds);
                float rate = t / _riseSeconds;
                SetHeight(rate * rate);
                yield return null;
            }

            // 上下の揺れは上昇と降下の境目でゼロにする。
            for (float t = 0f; t < _waitInSky; t += Time.deltaTime)
            {
                SetSetUpPose(_takeOffLead + _riseSeconds + t, airSeconds);
                SetHeight(1f, Mathf.Sin(Mathf.PI * t / _waitInSky));
                yield return null;
            }

            SetFlames(hidden: false, boosting: false);
            for (float t = 0f; t < _descendSeconds; t += Time.deltaTime)
            {
                SetSetUpPose(_takeOffLead + _riseSeconds + _waitInSky + t, airSeconds);
                float rate = 1f - t / _descendSeconds;
                SetHeight(rate * rate);
                yield return null;
            }

            SetHeight(0f);
            SetFlames(hidden: true, boosting: false);
            _animator.speed = 1f;
            _animator.Play(LandState, 0, _armsClosedRate);
            yield return null;
            yield return WaitForMotion(LandState, 0f);
            _animator.CrossFadeInFixedTime(IdleState, _fadeSeconds, 0, Random.value);
            yield return new WaitForSeconds(Random.Range(_waitOnGround.x, _waitOnGround.y));
        }
    }

    private void OnDisable()
    {
        if (_animator != null)
        {
            _animator.speed = 1f;
        }
    }

    private void SetSetUpPose(float elapsed, float airSeconds)
    {
        // クロスフェード中は通常再生し、切り替わったら着地までの時間で姿勢を決める。
        if (elapsed < _fadeSeconds || !isActiveAndEnabled)
        {
            return;
        }

        if (_setUpStartRate < 0f)
        {
            AnimatorStateInfo info = _animator.IsInTransition(0)
                ? _animator.GetNextAnimatorStateInfo(0)
                : _animator.GetCurrentAnimatorStateInfo(0);
            _setUpStartRate = info.shortNameHash == LandState && info.length > 0f
                ? Mathf.Clamp01(_fadeSeconds / info.length)
                : 0f;
        }

        float rate = GetSetUpRate(elapsed - _fadeSeconds, _takeOffLead + airSeconds - _fadeSeconds);
        _animator.Play(LandState, 0, Mathf.Clamp01(rate));
        _animator.speed = 0f;
    }

    private float GetSetUpRate(float elapsed, float duration)
    {
        if (duration <= 0f)
        {
            return _armsClosedRate;
        }

        float opening = _setUpStartRate < _armsOpenRange.x ? _armsOpenSeconds : 0f;
        float scale = Mathf.Min(1f, duration / (opening + _armsCloseSeconds));
        float openSeconds = opening * scale;
        float closeSeconds = _armsCloseSeconds * scale;
        float closeStart = Mathf.Max(openSeconds, duration - closeSeconds);

        if (elapsed < openSeconds)
        {
            return Mathf.SmoothStep(_setUpStartRate, _armsOpenRange.x, elapsed / openSeconds);
        }

        // 往復の途中でも、腕を下ろし始めた瞬間の姿勢からつなぐ。
        float wobbleTime = Mathf.Min(elapsed, closeStart) - openSeconds;
        float pass = Mathf.PingPong(wobbleTime / _wobbleSeconds, 1f);
        float rate = Mathf.SmoothStep(_armsOpenRange.x, _armsOpenRange.y, pass);
        return Mathf.SmoothStep(rate, _armsClosedRate, (elapsed - closeStart) / closeSeconds);
    }

    private void SetHeight(float rate, float bob = 0f)
    {
        float strength = Mathf.SmoothStep(0f, 1f, rate);
        float time = Time.time * _swaySpeed;
        Vector3 sway = new Vector3(Noise(time, 0), Noise(time, 1) * bob * 0.5f, Noise(time, 2));
        Vector3 position = _groundPosition + Vector3.up * (_height * rate) + sway * (_swayDistance * strength);
        float angle = _swayAngle * strength;
        Quaternion tilt = Quaternion.Euler(Noise(time, 3) * angle, 0f, Noise(time, 4) * angle);
        transform.SetPositionAndRotation(position, _groundRotation * tilt);
    }

    private float Noise(float time, int channel)
    {
        return Mathf.Clamp(Mathf.PerlinNoise(time, _swaySeed + channel * 10f) * 2f - 1f, -1f, 1f);
    }

    private void SetFlames(bool hidden, bool boosting)
    {
        if (_flameView == null)
        {
            return;
        }

        _flameView.SetHidden(hidden);
        _flameView.SetBoosting(boosting);
    }
}
