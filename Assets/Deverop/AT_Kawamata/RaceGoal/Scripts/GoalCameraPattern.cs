using System;
using UnityEngine;

// 前のキーから、このキーの視点への移り方。
public enum GoalCameraMove
{
    [InspectorName("切り替え（カット）")]
    Cut,

    [InspectorName("一定の速さ")]
    Linear,

    [InspectorName("なだらか")]
    Smooth,

    [InspectorName("最初が速い")]
    EaseOut,

    [InspectorName("勢いよく（少し行きすぎて戻る）")]
    Whip,
}

// 着地点を原点・キャラの正面を+zとした、カメラの位置と向き・画角。
public readonly struct GoalCameraPose
{
    public readonly Vector3 Position;
    public readonly Quaternion Rotation;
    public readonly float FieldOfView;

    public GoalCameraPose(Vector3 position, Quaternion rotation, float fieldOfView)
    {
        Position = position;
        Rotation = rotation;
        FieldOfView = fieldOfView;
    }
}

// 着地の前後からポーズまでのカメラワーク1種類分。視点（キー）をコマの順に並べ、間をつなぐ。
// コマは元のクリップのコマなので、起き上がりの伸ばし方を変えても、動きに合った瞬間に切り替わる。
[CreateAssetMenu(fileName = "GoalCameraPattern", menuName = "RaceGoal/Goal Camera Pattern")]
public sealed class GoalCameraPattern : ScriptableObject
{
    [Serializable]
    public struct Key
    {
        [Tooltip("この視点になるコマ（元のクリップのコマ）。着地のコマより前にすると、着地の前になる")]
        public float Frame;

        [Tooltip("前の視点からの移り方")]
        public GoalCameraMove Move;

        [Tooltip("カメラの位置（m）。着地点が原点で、xがキャラの右、yが上、zがキャラの正面")]
        public Vector3 Position;

        [Tooltip("カメラが見る場所（m）")]
        public Vector3 LookAt;

        [Tooltip("縦の画角（度）。小さいほどアップになる")]
        [Range(5f, 120f)]
        public float FieldOfView;

        [Tooltip("画面の傾き（度）")]
        [Range(-45f, 45f)]
        public float Roll;

        [Tooltip("この視点になった瞬間の揺れの強さ。1で着地と同じ、0で揺らさない")]
        [Min(0f)]
        public float Shake;
    }

    // 行きすぎる量（イージングのBackの係数）。
    private const float WhipOvershoot = 1.2f;

    [Tooltip("上からコマの順に並べる。1つ目の視点になった瞬間に、3人称から切り替わり、ゲームUIが消える")]
    [SerializeField] private Key[] _keys;

    [Tooltip("クリップの最後の姿勢で止めたまま見せる秒数。過ぎたらリザルトへ移る")]
    [Min(0f)]
    [SerializeField] private float _endHoldSeconds;

    public float EndHoldSeconds => _endHoldSeconds;

    public int KeyCount => _keys != null ? _keys.Length : 0;

    public Key GetKey(int index) => _keys[index];

    // 1つ目の視点になる、着地からの秒数（着地前はマイナス）。
    public float GetStartSeconds(GoalClipTimeline timeline, float frameRate)
    {
        return GetSeconds(0, timeline, frameRate);
    }

    public float GetSeconds(int index, GoalClipTimeline timeline, float frameRate)
    {
        return timeline.ToSecondsFromLanding(_keys[index].Frame / frameRate);
    }

    // 着地からの秒数での視点。1つ目より前は1つ目、最後より後は最後の視点になる。
    public GoalCameraPose Evaluate(GoalClipTimeline timeline, float frameRate, float secondsFromLanding)
    {
        int current = 0;
        while (current + 1 < _keys.Length && GetSeconds(current + 1, timeline, frameRate) <= secondsFromLanding)
        {
            current++;
        }

        if (current + 1 >= _keys.Length || _keys[current + 1].Move == GoalCameraMove.Cut)
        {
            return ToPose(_keys[current]);
        }

        float start = GetSeconds(current, timeline, frameRate);
        float end = GetSeconds(current + 1, timeline, frameRate);
        float time = end > start ? Mathf.Clamp01((secondsFromLanding - start) / (end - start)) : 1f;
        return ToPose(_keys[current], _keys[current + 1], Ease(_keys[current + 1].Move, time));
    }

    // キーそのものの視点。
    public static GoalCameraPose ToPose(in Key key) => ToPose(key, key, 0f);

    // 見る場所を中心に回り込むように動かす（まっすぐ動かすと、キャラの体を通り抜けることがある）。
    private static GoalCameraPose ToPose(in Key from, in Key to, float rate)
    {
        Vector3 lookAt = Vector3.LerpUnclamped(from.LookAt, to.LookAt, rate);
        Vector3 offset = LerpAround(from.Position - from.LookAt, to.Position - to.LookAt, rate);
        Quaternion rotation = offset.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(-offset, Vector3.up) : Quaternion.identity;
        rotation *= Quaternion.Euler(0f, 0f, Mathf.LerpUnclamped(from.Roll, to.Roll, rate));
        return new GoalCameraPose(lookAt + offset, rotation, Mathf.Clamp(Mathf.LerpUnclamped(from.FieldOfView, to.FieldOfView, rate), 1f, 170f));
    }

    // 水平の角度・水平の距離・高さを別々につなぐ。角度は近い方へ回る。
    private static Vector3 LerpAround(Vector3 from, Vector3 to, float rate)
    {
        float fromAngle = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg;
        float toAngle = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float angle = fromAngle + Mathf.DeltaAngle(fromAngle, toAngle) * rate;
        float distance = Mathf.LerpUnclamped(new Vector2(from.x, from.z).magnitude, new Vector2(to.x, to.z).magnitude, rate);
        float height = Mathf.LerpUnclamped(from.y, to.y, rate);
        return Quaternion.Euler(0f, angle, 0f) * new Vector3(0f, height, distance);
    }

    // 移り方に合わせて、0〜1の時間を進み具合に変える（Whipは途中で1を少し超える）。
    public static float Ease(GoalCameraMove move, float time)
    {
        switch (move)
        {
            case GoalCameraMove.Smooth:
                return Mathf.SmoothStep(0f, 1f, time);
            case GoalCameraMove.EaseOut:
                return 1f - (1f - time) * (1f - time) * (1f - time);
            case GoalCameraMove.Whip:
                float rest = time - 1f;
                return 1f + (WhipOvershoot + 1f) * rest * rest * rest + WhipOvershoot * rest * rest;
            default:
                return time;
        }
    }
}
