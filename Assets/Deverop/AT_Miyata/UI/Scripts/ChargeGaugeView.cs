using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ブースト・シールドの状態を HUD に出す。
/// ブースト：ゲージ残量（BoostController.GaugeNormalized）を RingGaugeGraphic に渡す。
///           使えるようになる量に目印の線を引き、色を「使える：緑／ブースト中：黄／使えない：赤」で切り替える。
/// シールド：壊れているあいだ、真ん中のアイコンを薄くして、上にひび割れの画像を出す。
///           ゲージ（Gauge）を入れていれば、再び使えるようになるまでの回復具合（0→1）も渡す。
/// </summary>
public class ChargeGaugeView : MonoBehaviour
{
    public enum ESource
    {
        Boost,
        Shield
    }

    [Header("Source")]
    [SerializeField] private ESource _source = ESource.Boost;
    [SerializeField] private BoostController _boost;
    [SerializeField] private ShieldController _shield;

    [Header("UI")]
    [SerializeField] private RingGaugeGraphic _gauge;

    [Header("Boost の色")]
    [Tooltip("ブーストを使えるときの色")]
    [SerializeField] private Color _readyColor = new Color(0.3f, 1f, 0.45f, 1f);

    [Tooltip("ブースト中の色")]
    [SerializeField] private Color _boostingColor = new Color(1f, 0.85f, 0.2f, 1f);

    [Tooltip("ブーストを使えないとき（ゲージが足りない・オーバーヒートなど）の色")]
    [SerializeField] private Color _unavailableColor = new Color(1f, 0.25f, 0.2f, 1f);

    [Tooltip("色が切り替わるのにかける秒数")]
    [SerializeField, Min(0f)] private float _colorFadeTime = 0.15f;

    [Tooltip("ONなら、ブーストが使えるようになる量に目印の線を合わせる（線を引くかどうかは Gauge の Marker Enabled）")]
    [SerializeField] private bool _syncMarker = true;

    [Header("Shield の壊れた表示")]
    [Tooltip("真ん中のアイコン。壊れているあいだ薄くする")]
    [SerializeField] private Graphic _shieldIcon;

    [Tooltip("壊れているあいだ、アイコンの上に出すひび割れの画像。Prefab では OFF にしておく（再生すると ON にして、透明から出す）")]
    [SerializeField] private Graphic _shieldCrack;

    [Tooltip("壊れているあいだのアイコンの濃さ（0～1）")]
    [SerializeField, Range(0f, 1f)] private float _brokenIconAlpha = 0.3f;

    [Tooltip("壊れた瞬間に、ひび割れを少し大きく出してから元の大きさに戻す（1で大きくしない）")]
    [SerializeField, Min(1f)] private float _crackPopScale = 1.2f;

    [Tooltip("壊れた・直ったときの切り替えにかける秒数")]
    [SerializeField, Min(0f)] private float _shieldFadeTime = 0.12f;

    private Color _currentColor;
    private bool _hasColor;
    private float _brokenBlend;
    private Vector3 _crackBaseScale = Vector3.one;

    private void Start()
    {
        // プレハブから置いたときなど、未設定ならプレイヤーのものを探す
        if (_source == ESource.Boost && _boost == null)
        {
            _boost = HudReferenceResolver.FindPlayerComponent<BoostController>();
        }

        if (_source == ESource.Shield && _shield == null)
        {
            _shield = HudReferenceResolver.FindPlayerComponent<ShieldController>();
        }

        if (_shieldCrack != null)
        {
            _crackBaseScale = _shieldCrack.rectTransform.localScale;
            _shieldCrack.canvasRenderer.SetAlpha(0f);
            _shieldCrack.gameObject.SetActive(true);
        }
    }

    private void LateUpdate()
    {
        switch (_source)
        {
            case ESource.Boost:
                if (_boost != null)
                {
                    UpdateBoost(_boost);
                }

                break;

            case ESource.Shield:
                if (_shield != null)
                {
                    UpdateShield(_shield);
                }

                break;
        }
    }

    private void UpdateBoost(BoostController boost)
    {
        if (_gauge == null)
        {
            return;
        }

        _gauge.Progress = boost.GaugeNormalized;
        if (_syncMarker)
        {
            _gauge.MarkerPosition = boost.MinGaugeToActivateNormalized;
        }

        // ブースト中は黄、発動できれば緑、それ以外（足りない・オーバーヒート・再発動できない時間）は赤
        Color target = boost.IsBoosting ? _boostingColor : boost.CanActivate ? _readyColor : _unavailableColor;
        if (!_hasColor || _colorFadeTime <= 0f)
        {
            _currentColor = target;
            _hasColor = true;
        }
        else
        {
            float t = 1f - Mathf.Exp(-Time.deltaTime / (_colorFadeTime / 3f));
            _currentColor = Color.Lerp(_currentColor, target, t);
        }

        _gauge.FillColor = _currentColor;
    }

    private void UpdateShield(ShieldController shield)
    {
        if (_gauge != null && _gauge.isActiveAndEnabled)
        {
            _gauge.Progress = GetShieldCharge(shield);
        }

        float target = shield.IsBroken ? 1f : 0f;
        _brokenBlend = _shieldFadeTime > 0f
            ? Mathf.MoveTowards(_brokenBlend, target, Time.deltaTime / _shieldFadeTime)
            : target;

        if (_shieldIcon != null)
        {
            _shieldIcon.canvasRenderer.SetAlpha(Mathf.Lerp(1f, _brokenIconAlpha, _brokenBlend));
        }

        if (_shieldCrack != null)
        {
            _shieldCrack.canvasRenderer.SetAlpha(_brokenBlend);
            // 壊れた直後は大きく出して、元の大きさへ縮める
            float pop = shield.IsBroken ? Mathf.Lerp(_crackPopScale, 1f, _brokenBlend) : 1f;
            _shieldCrack.rectTransform.localScale = _crackBaseScale * pop;
        }
    }

    private static float GetShieldCharge(ShieldController shield)
    {
        if (!shield.IsBroken)
        {
            return 1f;
        }

        float duration = shield.BrokenDuration;
        if (duration <= 0f)
        {
            return 1f;
        }

        return 1f - Mathf.Clamp01(shield.BrokenRemainingTime / duration);
    }
}
