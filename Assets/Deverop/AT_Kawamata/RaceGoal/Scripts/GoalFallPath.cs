using UnityEngine;

// ゴールした位置から着地点の上まで落ちる、滑らかな軌道（エルミート曲線）。
// 始まりはゴールしたときの速度、終わりはクリップの落下の速度に合わせ、どちらのつなぎ目でも速さが急に変わらないようにする。
public readonly struct GoalFallPath
{
    // 速度がこの倍率×距離÷時間を超えると、目標を通り過ぎて戻る軌道になるので、そこで抑える。
    private const float MaxVelocityRate = 3f;

    private readonly Vector3 _start;
    private readonly Vector3 _startVelocity;
    private readonly Vector3 _end;
    private readonly Vector3 _endVelocity;
    private readonly float _duration;

    public GoalFallPath(Vector3 start, Vector3 startVelocity, Vector3 end, Vector3 endVelocity, float duration)
    {
        _start = start;
        _end = end;
        _duration = Mathf.Max(0.01f, duration);

        Vector3 toEnd = end - start;
        float maxHorizontalSpeed = MaxVelocityRate * new Vector2(toEnd.x, toEnd.z).magnitude / _duration;
        float maxVerticalSpeed = MaxVelocityRate * Mathf.Abs(toEnd.y) / _duration;
        _startVelocity = Limit(startVelocity, maxHorizontalSpeed, maxVerticalSpeed);
        _endVelocity = Limit(endVelocity, maxHorizontalSpeed, maxVerticalSpeed);
    }

    public float Duration => _duration;

    public Vector3 Evaluate(float time)
    {
        float t = Mathf.Clamp01(time / _duration);
        float t2 = t * t;
        float t3 = t2 * t;
        return (2f * t3 - 3f * t2 + 1f) * _start
            + (t3 - 2f * t2 + t) * _duration * _startVelocity
            + (-2f * t3 + 3f * t2) * _end
            + (t3 - t2) * _duration * _endVelocity;
    }

    public Vector3 EvaluateVelocity(float time)
    {
        float t = Mathf.Clamp01(time / _duration);
        float t2 = t * t;
        return (6f * t2 - 6f * t) / _duration * (_start - _end)
            + (3f * t2 - 4f * t + 1f) * _startVelocity
            + (3f * t2 - 2f * t) * _endVelocity;
    }

    private static Vector3 Limit(Vector3 velocity, float maxHorizontalSpeed, float maxVerticalSpeed)
    {
        Vector2 horizontal = Vector2.ClampMagnitude(new Vector2(velocity.x, velocity.z), maxHorizontalSpeed);
        return new Vector3(horizontal.x, Mathf.Clamp(velocity.y, -maxVerticalSpeed, maxVerticalSpeed), horizontal.y);
    }
}
