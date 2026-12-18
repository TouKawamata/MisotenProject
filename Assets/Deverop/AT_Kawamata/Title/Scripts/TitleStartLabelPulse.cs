using TMPro;
using UnityEngine;

// タイトルの「START」を、Enterを待っている間ゆっくり明るくしたり暗くしたりする。
// Enterで決定したら（TitleSceneFlow.Decided）明滅をやめて濃さを戻し、あとはTitleSceneFlowの点滅に任せる。
// STARTのTextMeshProと同じGameObjectに付ける。
[RequireComponent(typeof(TMP_Text))]
public sealed class TitleStartLabelPulse : MonoBehaviour
{
    [Tooltip("決定を知らせるTitleSceneFlow")]
    [SerializeField] private TitleSceneFlow _titleFlow;

    [Tooltip("明るく→暗く→明るくの1周の秒数")]
    [Min(0.1f)]
    [SerializeField] private float _period = 2f;

    [Tooltip("いちばん暗いときの濃さ（0：消える 〜 1：変わらない）")]
    [Range(0f, 1f)]
    [SerializeField] private float _minAlpha = 0.35f;

    private TMP_Text _label;
    private bool _isPulsing = true;

    private void Awake()
    {
        _label = GetComponent<TMP_Text>();
        if (_titleFlow != null)
        {
            _titleFlow.Decided += OnDecided;
        }
    }

    private void OnDestroy()
    {
        if (_titleFlow != null)
        {
            _titleFlow.Decided -= OnDecided;
        }
    }

    private void Update()
    {
        if (!_isPulsing)
        {
            return;
        }

        // 明るいところから始め、cosで滑らかに行き来させる。ポーズの影響を受けない実時間で進める。
        float wave = Mathf.Cos(Time.unscaledTime * Mathf.PI * 2f / _period) * 0.5f + 0.5f;
        _label.alpha = Mathf.Lerp(_minAlpha, 1f, wave);
    }

    private void OnDecided()
    {
        _isPulsing = false;
        _label.alpha = 1f;
    }
}
