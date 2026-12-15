using UnityEngine;

// 1人称の腕1本。クリップの時刻・下げ具合を受け取って、ポーズと位置を決める（いつ出すかはFirstPersonArmsPresentationが決める）。
// このTransformを肩の位置に置き、腕のモデルはその子にする（持ち上げの回転が肩を支点にかかるように）。
// 溜めの手はそのままだと画面の外なので、Raisedの設定の分だけ肩から持ち上げて見せ、突き出しに合わせて元へ戻す。
public class FirstPersonArm : MonoBehaviour
{
    [SerializeField] private Animator _animator;

    [SerializeField] private AnimationClip _clip;

    [Tooltip("腕のRenderer。使わない間は消す")]
    [SerializeField] private Renderer _renderer;

    [Header("位置（カメラから見た右・上・前。m）")]
    [Tooltip("肩の位置")]
    [SerializeField] private Vector3 _shoulderPosition;

    [Tooltip("引っ込めたときの、肩の位置からのズレ。画面の外に出る値にする")]
    [SerializeField] private Vector3 _loweredOffset = new Vector3(0f, -1f, -0.3f);

    [Header("持ち上げ")]
    [Tooltip("持ち上げている間の、肩の位置からのズレ")]
    [SerializeField] private Vector3 _raisedOffset;

    [Tooltip("持ち上げている間の、肩を支点にした回転（度。Xのマイナスで上、Yのプラスで右）")]
    [SerializeField] private Vector3 _raisedRotation;

    [Tooltip("クリップのこの時刻（秒）まで持ち上げておく")]
    [Min(0f)]
    [SerializeField] private float _raisedUntil;

    [Tooltip("クリップのこの時刻（秒）までに元へ戻す")]
    [Min(0f)]
    [SerializeField] private float _raisedEnd;

    private ArmClipPlayer _player;

    public float ClipLength => _clip != null ? _clip.length : 0f;

    private void Awake()
    {
        if (_animator == null || _clip == null || _renderer == null)
        {
            Debug.LogError("FirstPersonArm: Animator / Clip / Renderer が未設定です", this);
            return;
        }

        _player = new ArmClipPlayer(_animator, _clip);
        _renderer.enabled = false;
    }

    private void OnDestroy()
    {
        _player?.Dispose();
    }

    // clipTime：クリップの時刻（秒）、lowered：下げ具合（0：出ている～1：画面の外）。
    public void Show(float clipTime, float lowered)
    {
        if (_player == null)
        {
            return;
        }

        float time = Mathf.Clamp(clipTime, 0f, ClipLength);
        float raised = _raisedEnd > _raisedUntil
            ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_raisedUntil, _raisedEnd, time))
            : 0f;

        transform.localPosition = _shoulderPosition + _raisedOffset * raised + _loweredOffset * (lowered * lowered);
        transform.localRotation = Quaternion.Euler(_raisedRotation * raised);
        _player.Sample(time);
        _renderer.enabled = true;
    }

    public void Hide()
    {
        if (_renderer != null)
        {
            _renderer.enabled = false;
        }
    }
}
