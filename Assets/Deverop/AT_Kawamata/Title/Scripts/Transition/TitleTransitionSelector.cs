using System.Collections;
using UnityEngine;

// 決定時に使う切り替え演出を選ぶ。決定音やBGMにも、実際に再生する演出とその長さを伝える。
public sealed class TitleTransitionSelector : TitleTransitionEffect
{
    // シーンには番号で保存されるので、値は変えない（1はブースト発進を消す前からバイザー装着）。
    private enum Mode
    {
        VisorClose = 1, // バイザー装着
        SignalCut = 2,  // 中継切り替え
        Random = 3      // 設定済みの演出から抽選
    }

    [Header("切り替え演出")]
    [Tooltip("固定の演出、または設定済みの演出からランダムに選ぶ")]
    [SerializeField] private Mode _mode = Mode.VisorClose;

    [Tooltip("バイザー装着の演出")]
    [SerializeField] private TitleVisorCloseTransition _visorClose;

    [Tooltip("中継切り替えの演出")]
    [SerializeField] private TitleSignalCutTransition _signalCut;

    private TitleTransitionEffect _selected;
    private bool _prepared;

    // 今回使う演出（決めていなければここで決める）。演出ごとの音を選ぶのに使う。
    public TitleTransitionEffect Selected
    {
        get
        {
            if (!_prepared) Prepare();
            return _selected;
        }
    }

    public override float Duration => Selected != null ? Selected.Duration : 0f;

    public override void Prepare()
    {
        if (_prepared) return;

        _prepared = true;
        switch (_mode)
        {
            case Mode.VisorClose:
                _selected = _visorClose;
                break;
            case Mode.SignalCut:
                _selected = _signalCut;
                break;
            case Mode.Random:
                TitleTransitionEffect[] choices = { _visorClose, _signalCut };
                var available = System.Array.FindAll(choices, effect => effect != null);
                if (available.Length > 0)
                    _selected = available[Random.Range(0, available.Length)];
                break;
        }

        if (_selected != null) _selected.Prepare();
    }

    public override IEnumerator Play()
    {
        if (!_prepared) Prepare();
        if (_selected != null) yield return _selected.Play();
        _selected = null;
        _prepared = false;
    }
}
