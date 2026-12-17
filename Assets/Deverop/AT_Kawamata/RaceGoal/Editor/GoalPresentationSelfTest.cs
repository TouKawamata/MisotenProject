using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// ゴール演出の計算の自動テスト（EditMode）。Test Runnerからも、Tools/RaceGoalのメニューからも動かせる。
public class GoalPresentationSelfTest
{
    private const float Tolerance = 0.001f;
    private const float FrameRate = 60f;

    [MenuItem("Tools/RaceGoal/自動テスト", priority = 60)]
    public static void RunAll()
    {
        var test = new GoalPresentationSelfTest();
        var runs = new (string Name, Action Run)[]
        {
            ("落下中は止まり、着地の瞬間に着地のコマになる", test.Timeline_HoldsUntilLanding),
            ("区間だけが伸びる", test.Timeline_StretchesOnlySection),
            ("時刻の変換は元に戻せる", test.Timeline_IsInvertible),
            ("着地より前からは伸ばさない", test.Timeline_DoesNotStretchBeforeLanding),
            ("落下の軌道は始点・終点・速さが合う", test.FallPath_MatchesEnds),
            ("落下の速度は軌道の動きと合う", test.FallPath_VelocityMatchesMovement),
            ("速すぎても着地点を通り過ぎない", test.FallPath_DoesNotOvershoot),
            ("着地点は人どうしの順位で決まる", test.Slots_UseOnlyHumanRanks),
            ("カメラは着地の前に切り替わり、カットまで前の視点を保つ", test.Camera_CutsAtFrame),
            ("カメラは見る場所を中心に回り込む", test.Camera_MovesAroundTarget),
            ("勢いよく移っても、最後は決めた視点に止まる", test.Camera_WhipEndsAtKey),
        };

        int failed = 0;
        foreach ((string name, Action run) in runs)
        {
            try
            {
                run();
            }
            catch (Exception exception)
            {
                failed++;
                Debug.LogError($"GoalPresentationSelfTest: 失敗「{name}」 {exception.Message}");
            }
        }

        Debug.Log($"GoalPresentationSelfTest: {runs.Length - failed} / {runs.Length} 成功");
    }

    [Test]
    public void Timeline_HoldsUntilLanding()
    {
        GoalClipTimeline timeline = CreateTimeline();
        Assert.AreEqual(17f / FrameRate, timeline.LeadSeconds, Tolerance);
        Assert.AreEqual(14f / FrameRate, timeline.ToClipTime(-2f), Tolerance);
        Assert.AreEqual(14f / FrameRate, timeline.ToClipTime(-timeline.LeadSeconds), Tolerance);
        Assert.AreEqual(31f / FrameRate, timeline.ToClipTime(0f), Tolerance);
    }

    [Test]
    public void Timeline_StretchesOnlySection()
    {
        GoalClipTimeline timeline = CreateTimeline();
        float stretched = 49f / FrameRate * 2.5f;
        Assert.AreEqual((31f + 24.5f) / FrameRate, timeline.ToClipTime(stretched * 0.5f), Tolerance);
        Assert.AreEqual(80f / FrameRate, timeline.ToClipTime(stretched), Tolerance);
        Assert.AreEqual(90f / FrameRate, timeline.ToClipTime(stretched + 10f / FrameRate), Tolerance);
        Assert.AreEqual(stretched + 170f / FrameRate, timeline.EndSeconds, Tolerance);
        Assert.AreEqual(250f / FrameRate, timeline.ToClipTime(100f), Tolerance);
    }

    [Test]
    public void Timeline_IsInvertible()
    {
        GoalClipTimeline timeline = CreateTimeline();
        foreach (float frame in new[] { 20f, 31f, 50f, 80f, 100f, 250f })
        {
            float seconds = timeline.ToSecondsFromLanding(frame / FrameRate);
            Assert.AreEqual(frame / FrameRate, timeline.ToClipTime(seconds), Tolerance, $"{frame}コマ");
        }
    }

    [Test]
    public void Timeline_DoesNotStretchBeforeLanding()
    {
        var timeline = new GoalClipTimeline(14f / FrameRate, 31f / FrameRate, 5f / FrameRate, 80f / FrameRate, 2f, 250f / FrameRate);
        Assert.AreEqual(31f / FrameRate, timeline.ToClipTime(0f), Tolerance);
        Assert.AreEqual(21f / FrameRate, timeline.ToClipTime(-10f / FrameRate), Tolerance);
    }

    [Test]
    public void FallPath_MatchesEnds()
    {
        var start = new Vector3(-80f, 60f, 10f);
        var startVelocity = new Vector3(40f, 2f, 0f);
        var end = new Vector3(0f, 5f, 0f);
        var endVelocity = new Vector3(0f, -17f, 0f);
        var path = new GoalFallPath(start, startVelocity, end, endVelocity, 2.7f);

        const float Step = 0.001f;
        AssertNear(start, path.Evaluate(0f), 0.01f);
        AssertNear(end, path.Evaluate(2.7f), 0.01f);
        AssertNear(startVelocity, (path.Evaluate(Step) - path.Evaluate(0f)) / Step, 0.2f);
        AssertNear(endVelocity, (path.Evaluate(2.7f) - path.Evaluate(2.7f - Step)) / Step, 0.2f);
    }

    [Test]
    public void FallPath_VelocityMatchesMovement()
    {
        var path = new GoalFallPath(new Vector3(-80f, 60f, 10f), new Vector3(40f, 2f, 0f), new Vector3(0f, 5f, 0f), new Vector3(0f, -17f, 0f), 2.7f);

        const float Step = 0.001f;
        foreach (float time in new[] { 0.1f, 1f, 2f, 2.6f })
        {
            AssertNear((path.Evaluate(time + Step) - path.Evaluate(time - Step)) / (Step * 2f), path.EvaluateVelocity(time), 0.1f);
        }
    }

    [Test]
    public void FallPath_DoesNotOvershoot()
    {
        var path = new GoalFallPath(new Vector3(-50f, 40f, 0f), new Vector3(300f, 0f, 0f), Vector3.zero, new Vector3(0f, -100f, 0f), 2.7f);
        float previousHeight = float.MaxValue;
        for (float time = 0f; time <= 2.7f; time += 0.05f)
        {
            Vector3 position = path.Evaluate(time);
            Assert.LessOrEqual(position.x, 0.01f, $"{time}秒で着地点を通り過ぎた");
            Assert.GreaterOrEqual(position.y, -0.01f, $"{time}秒で床より下に行った");
            Assert.LessOrEqual(position.y, previousHeight + 0.01f, $"{time}秒で上に戻った");
            previousHeight = position.y;
        }
    }

    [Test]
    public void Slots_UseOnlyHumanRanks()
    {
        Assert.AreEqual(0, GoalLandingSlots.GetHumanIndex(5, Array.Empty<int>()), "1人なら何位でもPosition1");
        Assert.AreEqual(0, GoalLandingSlots.GetHumanIndex(3, new[] { 6 }), "順位が上の人がPosition1");
        Assert.AreEqual(1, GoalLandingSlots.GetHumanIndex(6, new[] { 3 }), "順位が下の人がPosition2");
    }

    [Test]
    public void Camera_CutsAtFrame()
    {
        GoalClipTimeline timeline = CreateTimeline();
        GoalCameraPattern pattern = CreatePattern(
            (13f, GoalCameraMove.Cut, new Vector3(0f, 1f, 4f)),
            (100f, GoalCameraMove.Cut, new Vector3(0f, 1f, 8f)));
        Assert.AreEqual(-18f / FrameRate, pattern.GetStartSeconds(timeline, FrameRate), Tolerance);

        float cutSeconds = timeline.ToSecondsFromLanding(100f / FrameRate);
        AssertNear(new Vector3(0f, 1f, 4f), pattern.Evaluate(timeline, FrameRate, cutSeconds - 0.01f).Position, Tolerance);
        AssertNear(new Vector3(0f, 1f, 8f), pattern.Evaluate(timeline, FrameRate, cutSeconds + 0.01f).Position, Tolerance);
    }

    [Test]
    public void Camera_MovesAroundTarget()
    {
        GoalClipTimeline timeline = CreateTimeline();
        GoalCameraPattern pattern = CreatePattern(
            (100f, GoalCameraMove.Cut, new Vector3(0f, 1f, 5f)),
            (160f, GoalCameraMove.Linear, new Vector3(5f, 1f, 0f)));
        Vector3 middle = pattern.Evaluate(timeline, FrameRate, timeline.ToSecondsFromLanding(130f / FrameRate)).Position;
        AssertNear(new Vector3(5f * Mathf.Sqrt(0.5f), 1f, 5f * Mathf.Sqrt(0.5f)), middle, 0.01f);
    }

    [Test]
    public void Camera_WhipEndsAtKey()
    {
        GoalClipTimeline timeline = CreateTimeline();
        var end = new Vector3(1f, 2f, 3f);
        GoalCameraPattern pattern = CreatePattern(
            (100f, GoalCameraMove.Cut, new Vector3(0f, 1f, 8f)),
            (110f, GoalCameraMove.Whip, end));
        float endSeconds = timeline.ToSecondsFromLanding(110f / FrameRate);
        AssertNear(end, pattern.Evaluate(timeline, FrameRate, endSeconds - 0.0001f).Position, 0.01f);
        AssertNear(end, pattern.Evaluate(timeline, FrameRate, endSeconds + 5f).Position, Tolerance);
    }

    // 高さ1mの原点の上を見る視点を並べたカメラワーク。
    private static GoalCameraPattern CreatePattern(params (float Frame, GoalCameraMove Move, Vector3 Position)[] keys)
    {
        var pattern = ScriptableObject.CreateInstance<GoalCameraPattern>();
        var serialized = new SerializedObject(pattern);
        SerializedProperty array = serialized.FindProperty("_keys");
        array.arraySize = keys.Length;
        for (int i = 0; i < keys.Length; i++)
        {
            SerializedProperty key = array.GetArrayElementAtIndex(i);
            key.FindPropertyRelative("Frame").floatValue = keys[i].Frame;
            key.FindPropertyRelative("Move").enumValueIndex = (int)keys[i].Move;
            key.FindPropertyRelative("Position").vector3Value = keys[i].Position;
            key.FindPropertyRelative("LookAt").vector3Value = Vector3.up;
            key.FindPropertyRelative("FieldOfView").floatValue = 50f;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();
        return pattern;
    }

    // 今のkubota_yorokobiの設定（落下14・着地31・伸ばす31～80を2.5倍・全250コマ）。
    private static GoalClipTimeline CreateTimeline()
    {
        return new GoalClipTimeline(14f / FrameRate, 31f / FrameRate, 31f / FrameRate, 80f / FrameRate, 2.5f, 250f / FrameRate);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance)
    {
        Assert.LessOrEqual((expected - actual).magnitude, tolerance, $"期待 {expected} / 実際 {actual}");
    }
}
