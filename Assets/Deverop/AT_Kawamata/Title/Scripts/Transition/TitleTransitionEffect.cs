using System.Collections;
using UnityEngine;

// 決定時に演出を選び、点滅が終わったら暗転まで再生する。
public abstract class TitleTransitionEffect : MonoBehaviour
{
    // Play 開始から真っ黒になるまでの秒数。
    public abstract float Duration { get; }

    public virtual void Prepare() { }

    public abstract IEnumerator Play();
}
