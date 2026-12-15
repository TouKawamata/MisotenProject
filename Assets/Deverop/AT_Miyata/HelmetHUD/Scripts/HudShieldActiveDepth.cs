using UnityEngine;

/// <summary>
/// シールドを発動しているあいだ、付けた UI を奥行き（z）方向に動かす。
/// 通常時は手前（Hidden Z。HUD 専用カメラの透視で大きく見え、縁が画面の外に出る）に置き、
/// 発動したら UI の面（Active Z）へ短い時間で動かして、画面にぴったり収まるようにする。
/// 再生中だけ動く。編集中は置いた位置のまま。
/// </summary>
[DisallowMultipleComponent]
public class HudShieldActiveDepth : MonoBehaviour
{
    [Tooltip("シールド。空ならプレイヤーのものを探す")]
    [SerializeField] private ShieldController _shield;

    [Tooltip("通常時の z（マイナスで手前）")]
    [SerializeField] private float _hiddenZ = -600f;

    [Tooltip("シールド発動中の z（0 で UI の面）")]
    [SerializeField] private float _activeZ = 0f;

    [Tooltip("発動したとき、Active Z まで動くのにかける秒数")]
    [SerializeField, Min(0f)] private float _enterDuration = 0.05f;

    [Tooltip("発動が終わったとき、Hidden Z まで戻るのにかける秒数")]
    [SerializeField, Min(0f)] private float _exitDuration = 0.05f;

    // 0：通常時（Hidden Z）～1：発動中（Active Z）
    private float _blend;

    private void Start()
    {
        if (_shield == null)
        {
            _shield = HudReferenceResolver.FindPlayerComponent<ShieldController>();
        }
        _blend = _shield != null && _shield.IsActive ? 1f : 0f;
        ApplyDepth();
    }

    private void LateUpdate()
    {
        if (_shield == null)
        {
            return;
        }

        bool active = _shield.IsActive;
        float duration = active ? _enterDuration : _exitDuration;
        float target = active ? 1f : 0f;
        _blend = duration > 0f ? Mathf.MoveTowards(_blend, target, Time.deltaTime / duration) : target;
        ApplyDepth();
    }

    private void ApplyDepth()
    {
        // 動き出しを速く、止まり際をなめらかに（ease-out）
        float t = 1f - (1f - _blend) * (1f - _blend);
        Vector3 position = transform.localPosition;
        position.z = Mathf.LerpUnclamped(_hiddenZ, _activeZ, t);
        transform.localPosition = position;
    }
}
