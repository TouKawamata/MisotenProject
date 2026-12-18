using System.Collections.Generic;
using UnityEngine;

// 壊れない壁（橋脚・橋桁など）。正面から当たると、その場で止めて後ろへ下げる。かすめただけなら壁に沿って滑らせる。
// CourseGimmickBaseを継承しているので、CPUは障害物として避ける（ColliderだけのObstacleはCPUに見えない）。
//
// 使い方：
// 1. 空のGameObjectにこれとBox Colliderなどを付け、レイヤーをObstacleにする（Collider は子に付けてもよい）。
// 2. Colliderを、トンネルの中に入っている部分に合わせる（レーサーはトンネルの外に出ないので、外側は当たらない）。
[DisallowMultipleComponent]
public sealed class CourseWall : CourseGimmickBase
{
    [Header("後退")]
    [Tooltip("当たった角度（度）がこれ以上なら後ろへ下げる。0＝面に平行（かすめた）、90＝真正面。これより浅いと壁に沿って滑るだけ")]
    [SerializeField, Range(0f, 90f)] private float _knockbackMinAngle = 30f;

    [Tooltip("後ろへ下げる距離（m）。当たった角度によらず同じ")]
    [SerializeField, Min(0f)] private float _knockbackDistance = 15f;

    [Tooltip("後ろへ下げるのにかける時間（秒）。この間は速度を0のままにする（前への加速で壁へ押し返されないように）")]
    [SerializeField, Min(0.01f)] private float _knockbackDuration = 0.4f;

    [Tooltip("当たった後、操作できない時間（秒）。0ならスタンさせない。解けた後は無敵時間が続く。無敵中に当たったときはスタンさせない")]
    [SerializeField, Min(0f)] private float _stunDuration = 0.3f;

    [Tooltip("当たったら、ブーストを止める")]
    [SerializeField] private bool _stopBoost = true;

    [Tooltip("ブーストを止めたとき、再発動できない時間（秒）")]
    [SerializeField, Min(0f)] private float _boostLockDuration = 0f;

    [Header("その他")]
    [Tooltip("ON：シールドを張っていれば1回防ぐ（シールドは消え、滑るだけになる）")]
    [SerializeField] private bool _canBeBlockedByShield = false;

    [Tooltip("同じレーサーが、続けて後退させられるまでの時間（秒）。押し戻された直後にもう一度当たって、何度も下がらないようにする")]
    [SerializeField, Min(0f)] private float _cooldown = 0.5f;

    // レーサーごとの、最後に後退させた時刻（Time.time）。
    private readonly Dictionary<IGimmickRacer, float> _lastHitTimes = new Dictionary<IGimmickRacer, float>();

    public override bool IsSolid => true;

    private void OnDisable()
    {
        _lastHitTimes.Clear();
    }

    public override EGimmickBlockResponse OnRacerHit(in GimmickContact contact)
    {
        IGimmickRacer racer = contact.Racer;
        // 無敵中でも壁は通れないので、後ろへ下げる（スタンだけさせない）。滑らせるだけだと、前への加速で壁に押し付けられ続ける。
        if (racer == null || contact.HitAngle < _knockbackMinAngle)
        {
            return EGimmickBlockResponse.Slide;
        }

        if (_lastHitTimes.TryGetValue(racer, out float lastTime) && Time.time - lastTime < _cooldown)
        {
            return EGimmickBlockResponse.Slide;
        }

        _lastHitTimes[racer] = Time.time;

        if (_canBeBlockedByShield && racer.IsShielding && racer.TryBlockWithShield())
        {
            return EGimmickBlockResponse.Slide;
        }

        // 止めてから、下げている間は速度を0のままにする。
        racer.StopFlight(_knockbackDuration);

        if (_stopBoost && racer.IsBoosting)
        {
            racer.StopBoost(_boostLockDuration);
        }

        if (_stunDuration > 0f && !racer.IsInvincible)
        {
            racer.Stun(_stunDuration);
        }

        if (_knockbackDistance > 0f)
        {
            racer.ApplyForwardPush(-_knockbackDistance, _knockbackDuration);
        }

        NotifyActivated(racer);
        return EGimmickBlockResponse.Stop;
    }
}
