using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// 1つのAnimationClipを、指定した時刻のポーズで表示する（時間は自分では進めない）。
// 溜めの進みに合わせる・逆再生する、といった使い方をするため、AnimatorControllerは使わずPlayableGraphを手動で更新する。
public sealed class ArmClipPlayer : IDisposable
{
    private PlayableGraph _graph;
    private AnimationClipPlayable _playable;

    public ArmClipPlayer(Animator animator, AnimationClip clip)
    {
        _graph = PlayableGraph.Create($"ArmClipPlayer({clip.name})");
        _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        _playable = AnimationClipPlayable.Create(_graph, clip);
        AnimationPlayableOutput.Create(_graph, "Arm", animator).SetSourcePlayable(_playable);
        _graph.Play();
    }

    public void Sample(float time)
    {
        _playable.SetTime(time);
        _graph.Evaluate();
    }

    public void Dispose()
    {
        if (_graph.IsValid())
        {
            _graph.Destroy();
        }
    }
}
