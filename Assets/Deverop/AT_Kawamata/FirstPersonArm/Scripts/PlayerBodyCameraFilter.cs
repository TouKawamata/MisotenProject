using UnityEngine;

// 1人称の間、Playerのカメラから自分の体を消す（3人称のモーションの手などが映り込まないように）。PlayerプレハブのMain Cameraに付ける。
// 体のRendererはPlayerBodyレイヤーにしてあり、このカメラのCulling Maskからそのレイヤーだけを外す。
// バックミラー・導入演出は別のカメラなので、体は今までどおり映る。ゴールの演出（RaceGoalDirection）は同じカメラで体を撮るので、Playerがゴールしたら戻す。
// 相手・CPUの体はこのレイヤーではないので、消えない。
[RequireComponent(typeof(Camera))]
public class PlayerBodyCameraFilter : MonoBehaviour
{
    public const string BodyLayerName = "PlayerBody";

    private Camera _camera;
    private RaceManager _raceManager;
    private int _bodyMask;

    private void Awake()
    {
        _camera = GetComponent<Camera>();
        _bodyMask = LayerMask.GetMask(BodyLayerName);
        if (_bodyMask == 0)
        {
            Debug.LogError($"PlayerBodyCameraFilter: レイヤー {BodyLayerName} がありません（Tools/FirstPersonArm/セットアップ を実行してください）", this);
            return;
        }

        SetBodyVisible(false);
    }

    private void Start()
    {
        // RaceManagerはシーンにあり、プレハブから結べないので、1回だけ探す。
        _raceManager = FindFirstObjectByType<RaceManager>();
        if (_raceManager != null)
        {
            _raceManager.RacerFinished += OnRacerFinished;
        }
    }

    private void OnDestroy()
    {
        if (_raceManager != null)
        {
            _raceManager.RacerFinished -= OnRacerFinished;
        }
    }

    private void OnRacerFinished(IReadOnlyRacerData data)
    {
        if (data.IsPlayer)
        {
            SetBodyVisible(true);
        }
    }

    // ミニマップなども同じカメラのCulling Maskを変えるので、自分のビットだけを変える。
    private void SetBodyVisible(bool isVisible)
    {
        if (isVisible)
        {
            _camera.cullingMask |= _bodyMask;
        }
        else
        {
            _camera.cullingMask &= ~_bodyMask;
        }
    }
}
