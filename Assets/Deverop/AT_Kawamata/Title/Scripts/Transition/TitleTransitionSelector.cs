using System.Collections;
using UnityEngine;

// 決定音やBGMにも、実際に再生する演出の長さを伝える。
public sealed class TitleTransitionSelector : TitleTransitionEffect
{
    private enum Mode
    {
        BoostDash,  // ブースト発進
        VisorClose, // バイザー装着
        SignalCut,  // 中継切り替え
        Random      // 設定済みの演出から抽選
    }

    [Header("切り替え演出")]
    [Tooltip("固定の演出、または設定済みの演出からランダムに選ぶ")]
    [SerializeField] private Mode _mode = Mode.BoostDash;

    [Tooltip("ブースト発進の演出")]
    [SerializeField] private TitleBoostDashTransition _boostDash;

    [Tooltip("バイザー装着の演出")]
    [SerializeField] private TitleVisorCloseTransition _visorClose;

    [Tooltip("中継切り替えの演出")]
    [SerializeField] private TitleSignalCutTransition _signalCut;

    private TitleTransitionEffect _selected;
    private bool _prepared;

    public override float Duration
    {
        get
        {
            if (!_prepared) Prepare();
            return _selected != null ? _selected.Duration : 0f;
        }
    }

    public override void Prepare()
    {
        if (_prepared) return;

        _prepared = true;
        switch (_mode)
        {
            case Mode.BoostDash:
                _selected = _boostDash;
                break;
            case Mode.VisorClose:
                _selected = _visorClose;
                break;
            case Mode.SignalCut:
                _selected = _signalCut;
                break;
            case Mode.Random:
                TitleTransitionEffect[] choices = { _boostDash, _visorClose, _signalCut };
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
