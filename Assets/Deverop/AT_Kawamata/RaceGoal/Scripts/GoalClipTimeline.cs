using UnityEngine;

// 着地の瞬間を0とした秒数と、クリップの時刻の対応。落下中は落下の姿勢で止め、着地の直前だけクリップを進める。
// 着地後は、指定した区間（着地～起き上がり）だけをゆっくり再生する（確認用のYorokobiAnimationCheckと同じ計算）。
public readonly struct GoalClipTimeline
{
    private readonly float _holdTime;
    private readonly float _landingTime;
    private readonly float _stretchStartTime;
    private readonly float _stretchEndTime;
    private readonly float _stretchScale;
    private readonly float _clipLength;

    public GoalClipTimeline(float holdTime, float landingTime, float stretchStartTime, float stretchEndTime, float stretchScale, float clipLength)
    {
        _clipLength = Mathf.Max(0f, clipLength);
        _landingTime = Mathf.Clamp(landingTime, 0f, _clipLength);
        _holdTime = Mathf.Clamp(holdTime, 0f, _landingTime);

        // 着地の前から伸ばすと、地面に着く瞬間がずれるので、着地より後だけにする。
        _stretchStartTime = Mathf.Clamp(stretchStartTime, _landingTime, _clipLength);
        _stretchEndTime = Mathf.Clamp(stretchEndTime, _stretchStartTime, _clipLength);
        _stretchScale = Mathf.Max(0.1f, stretchScale);
    }

    // 落下の姿勢で止めておくクリップの時刻。
    public float HoldTime => _holdTime;

    // 着地の何秒前からクリップを進めるか。
    public float LeadSeconds => _landingTime - _holdTime;

    // 着地からクリップの最後までの秒数（伸ばした後）。
    public float EndSeconds => ToSecondsFromLanding(_clipLength);

    private float StretchExtraTime => (_stretchEndTime - _stretchStartTime) * (_stretchScale - 1f);

    // 着地からの秒数（着地前はマイナス）→ クリップの時刻。
    public float ToClipTime(float secondsFromLanding)
    {
        float playbackTime = _landingTime + secondsFromLanding;
        if (playbackTime <= _holdTime)
        {
            return _holdTime;
        }

        if (playbackTime <= _stretchStartTime)
        {
            return playbackTime;
        }

        float stretchedEndTime = _stretchStartTime + (_stretchEndTime - _stretchStartTime) * _stretchScale;
        if (playbackTime < stretchedEndTime)
        {
            return _stretchStartTime + (playbackTime - _stretchStartTime) / _stretchScale;
        }

        return Mathf.Min(playbackTime - StretchExtraTime, _clipLength);
    }

    // クリップの時刻 → 着地からの秒数（ToClipTimeの逆）。
    public float ToSecondsFromLanding(float clipTime)
    {
        float playbackTime = clipTime;
        if (clipTime >= _stretchEndTime)
        {
            playbackTime += StretchExtraTime;
        }
        else if (clipTime > _stretchStartTime)
        {
            playbackTime = _stretchStartTime + (clipTime - _stretchStartTime) * _stretchScale;
        }

        return playbackTime - _landingTime;
    }
}
