using UnityEngine;

// 1人称の腕1本。クリップの時刻・下げ具合を受け取って、ポーズと位置を決める（いつ出すかはFirstPersonArmsPresentationが決める）。
// このTransformを肩の位置に置き、腕のモデルはその子にする（回転が肩を支点にかかるように）。
public class FirstPersonArm : MonoBehaviour
{
    [SerializeField] private Animator _animator;

    [SerializeField] private AnimationClip _clip;

    [Tooltip("腕のRenderer。使わない間は消す")]
    [SerializeField] private Renderer _renderer;

    [Header("位置（カメラから見た右・上・前。m）")]
    [Tooltip("肩の位置")]
    [SerializeField] private Vector3 _shoulderPosition;

    [Tooltip("肩を支点にした腕の回転（度。Xのマイナスで上、Yのプラスで右）")]
    [SerializeField] private Vector3 _shoulderRotation;

    [Tooltip("引っ込めたときの、肩の位置からのズレ。画面の外に出る値にする")]
    [SerializeField] private Vector3 _loweredOffset = new Vector3(0f, -1f, -0.3f);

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

        transform.localPosition = _shoulderPosition + _loweredOffset * (lowered * lowered);
        transform.localRotation = Quaternion.Euler(_shoulderRotation);
        _player.Sample(Mathf.Clamp(clipTime, 0f, ClipLength));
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
