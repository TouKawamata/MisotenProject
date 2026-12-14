using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

// kubota_yorokobi（キャラのアニメーション）とkubota_yorokobi_kamera（カメラのアニメーション）を
// 同じ時間で再生して見た目を確認するための動作確認用スクリプト。ゲーム本編では使わない。
// AnimatorControllerを作らずに済むよう、2つのクリップをAnimationClip.SampleAnimationで毎フレーム同じ時刻に合わせて再生する
// （一時停止・コマ送り・シークバーでの移動でも2つがずれない）。
// FBXはシーンに直接置かず、開始時にこのオブジェクトの子として生成する（Mayaで同じ原点に置かれていた前提で、相対位置をそのまま保つため）。
//
// 操作
//   Space : 再生 / 一時停止
//   R     : 最初から
//   ← / → : 1コマ戻す / 進める（一時停止する）
//   ↑ / ↓ : 再生速度を上げる / 下げる
//   C     : アニメーションのカメラ / 確認用カメラ（右ドラッグで回転・ホイールで距離）を切り替え
//   L     : ループのON / OFF
//   Z / X : 伸ばす区間の始め / 終わりを今のコマにする
//   S     : 区間を伸ばすON / OFF（伸ばす前と見比べる）
//   Q / E : 区間を伸ばす倍率を下げる / 上げる
//
// 区間を伸ばす（試し）：着地から起き上がりまでのように、指定したコマの区間だけゆっくり再生してその区間の時間を伸ばす。
// クリップ自体は書き換えず、再生する時刻（再生時間）からクリップの時刻への置き換えだけで行う。キャラとカメラの両方に同じだけ掛かる。
public class YorokobiAnimationCheck : MonoBehaviour
{
    [Header("確認するFBX")]
    [Tooltip("キャラのFBX（kubota_yorokobi）")]
    [SerializeField] private GameObject _characterModel;

    [Tooltip("カメラのFBX（kubota_yorokobi_kamera）")]
    [SerializeField] private GameObject _cameraModel;

    [Tooltip("キャラのクリップ。空ならエディタ上でキャラのFBXから自動で拾う")]
    [SerializeField] private AnimationClip _characterClip;

    [Tooltip("カメラのクリップ。空ならエディタ上でカメラのFBXから自動で拾う")]
    [SerializeField] private AnimationClip _cameraClip;

    [Header("見た目")]
    [Tooltip("FBXに入っているマテリアルを、名前が同じものに差し替える（kuro / shiro / ao）。テクスチャがFBX側で見つからないため")]
    [SerializeField] private Material[] _replaceMaterials;

    [Tooltip("足元の目安になる床を生成する")]
    [SerializeField] private bool _createGround = true;

    [Header("再生")]
    [SerializeField] private bool _playOnStart = true;
    [SerializeField] private bool _loop = true;
    [Tooltip("再生速度（1=等倍）")]
    [SerializeField] private float _playbackSpeed = 1f;

    [Header("区間を伸ばす（試し）")]
    [Tooltip("指定したコマの区間だけゆっくり再生して、その区間の時間を伸ばす")]
    [SerializeField] private bool _stretchEnabled = true;

    [Tooltip("伸ばし始めるコマ（着地したコマ）。再生中はZキーで今のコマにできる")]
    [Min(0)]
    [SerializeField] private int _stretchStartFrame = 28;

    [Tooltip("伸ばし終わるコマ（起き上がり終わったコマ）。再生中はXキーで今のコマにできる")]
    [Min(0)]
    [SerializeField] private int _stretchEndFrame = 110;

    [Tooltip("区間を何倍の時間にするか（2なら倍の時間をかけて起き上がる）")]
    [Min(0.1f)]
    [SerializeField] private float _stretchScale = 2f;

    [Header("カメラ")]
    [Tooltip("自由に見回すための確認用カメラ")]
    [SerializeField] private Camera _overviewCamera;

    [Tooltip("開始時にアニメーションのカメラで見る")]
    [SerializeField] private bool _useAnimationCamera = true;

    [Tooltip("確認用カメラの回転の速さ（度 / ピクセル）")]
    [SerializeField] private float _orbitSensitivity = 0.3f;

    [Tooltip("確認用カメラの距離の変わる速さ")]
    [SerializeField] private float _zoomSensitivity = 0.002f;

    [Tooltip("確認用カメラが回り込む中心にする骨の名前（キャラに付いていく）")]
    [SerializeField] private string _orbitPivotBoneName = "spine_C0_0_jnt";

    private static readonly float[] SpeedSteps = { 0.1f, 0.25f, 0.5f, 1f, 1.5f, 2f };

    private GameObject _characterInstance;
    private GameObject _cameraInstance;
    private Camera _animationCamera;

    private float _time;
    private bool _isPlaying;

    private Transform _orbitPivotBone;
    private float _orbitYaw = 180f;
    private float _orbitPitch = 10f;
    private float _orbitDistance = 6f;

    // クリップの長さ（伸ばす前）
    private float ClipLength
    {
        get
        {
            float characterLength = _characterClip != null ? _characterClip.length : 0f;
            float cameraLength = _cameraClip != null ? _cameraClip.length : 0f;
            return Mathf.Max(characterLength, cameraLength);
        }
    }

    private float StretchStartTime => Mathf.Min(_stretchStartFrame / FrameRate, ClipLength);
    private float StretchEndTime => Mathf.Min(_stretchEndFrame / FrameRate, ClipLength);
    private bool HasStretch => _stretchEnabled && StretchEndTime > StretchStartTime && !Mathf.Approximately(_stretchScale, 1f);

    // 伸ばした区間が再生時間で何秒増えるか
    private float StretchExtraTime => HasStretch ? (StretchEndTime - StretchStartTime) * (_stretchScale - 1f) : 0f;

    // 再生時間での長さ（伸ばした後）
    private float PlaybackLength => ClipLength + StretchExtraTime;

    // 再生時間 → クリップの時刻。区間の前はそのまま、区間の中はゆっくり、区間の後は増えた分だけずらす
    private float ToClipTime(float playbackTime)
    {
        if (!HasStretch || playbackTime <= StretchStartTime) return playbackTime;

        float stretchedEndTime = StretchStartTime + (StretchEndTime - StretchStartTime) * _stretchScale;
        if (playbackTime < stretchedEndTime) return StretchStartTime + (playbackTime - StretchStartTime) / _stretchScale;
        return playbackTime - StretchExtraTime;
    }

    // クリップの時刻 → 再生時間（ToClipTimeの逆）
    private float ToPlaybackTime(float clipTime)
    {
        if (!HasStretch || clipTime <= StretchStartTime) return clipTime;
        if (clipTime < StretchEndTime) return StretchStartTime + (clipTime - StretchStartTime) * _stretchScale;
        return clipTime + StretchExtraTime;
    }

    private int CurrentClipFrame => Mathf.RoundToInt(ToClipTime(_time) * FrameRate);

    private float FrameRate
    {
        get
        {
            if (_characterClip != null && _characterClip.frameRate > 0f) return _characterClip.frameRate;
            if (_cameraClip != null && _cameraClip.frameRate > 0f) return _cameraClip.frameRate;
            return 30f;
        }
    }

    private void Awake()
    {
#if UNITY_EDITOR
        ResolveClipsFromModels();
#endif
        if (_characterModel != null)
        {
            _characterInstance = Instantiate(_characterModel, transform, false);
            _characterInstance.name = _characterModel.name;
            ReplaceMaterials(_characterInstance);
        }

        if (_cameraModel != null)
        {
            _cameraInstance = Instantiate(_cameraModel, transform, false);
            _cameraInstance.name = _cameraModel.name;
            _animationCamera = FindOrAddAnimationCamera(_cameraInstance);
        }

        if (_characterClip == null) Debug.LogWarning("[YorokobiAnimationCheck] キャラのクリップが見つかりません", this);
        if (_cameraClip == null) Debug.LogWarning("[YorokobiAnimationCheck] カメラのクリップが見つかりません", this);

        if (_createGround) CreateGround();

        _isPlaying = _playOnStart;
        Sample();
        InitializeOrbit();
        ApplyCameraMode();
    }

    private void Update()
    {
        HandleInput();

        if (_isPlaying)
        {
            _time += Time.deltaTime * _playbackSpeed;
            float length = PlaybackLength;
            if (length > 0f && _time > length)
            {
                if (_loop)
                {
                    _time %= length;
                }
                else
                {
                    _time = length;
                    _isPlaying = false;
                }
            }
        }

        Sample();
    }

    private void LateUpdate()
    {
        if (_overviewCamera == null || !_overviewCamera.enabled) return;

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _orbitYaw += delta.x * _orbitSensitivity;
                _orbitPitch = Mathf.Clamp(_orbitPitch - delta.y * _orbitSensitivity, -80f, 80f);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f)
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance * (1f - scroll * _zoomSensitivity), 0.5f, 50f);
            }
        }

        Quaternion rotation = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
        _overviewCamera.transform.SetPositionAndRotation(OrbitPivot - rotation * Vector3.forward * _orbitDistance, rotation);
    }

    private void HandleInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            // 最後まで再生して止まっているときは最初から再生し直す
            if (!_isPlaying && !_loop && _time >= PlaybackLength) _time = 0f;
            _isPlaying = !_isPlaying;
        }

        if (keyboard.rKey.wasPressedThisFrame)
        {
            _time = 0f;
        }

        if (keyboard.rightArrowKey.wasPressedThisFrame) StepFrame(1);
        if (keyboard.leftArrowKey.wasPressedThisFrame) StepFrame(-1);

        if (keyboard.upArrowKey.wasPressedThisFrame) ChangeSpeed(1);
        if (keyboard.downArrowKey.wasPressedThisFrame) ChangeSpeed(-1);

        if (keyboard.cKey.wasPressedThisFrame)
        {
            _useAnimationCamera = !_useAnimationCamera;
            ApplyCameraMode();
        }

        if (keyboard.lKey.wasPressedThisFrame) _loop = !_loop;

        if (keyboard.zKey.wasPressedThisFrame)
        {
            int frame = CurrentClipFrame;
            ChangeStretchKeepingPose(() => _stretchStartFrame = frame);
        }

        if (keyboard.xKey.wasPressedThisFrame)
        {
            int frame = CurrentClipFrame;
            ChangeStretchKeepingPose(() => _stretchEndFrame = frame);
        }

        if (keyboard.sKey.wasPressedThisFrame) ChangeStretchKeepingPose(() => _stretchEnabled = !_stretchEnabled);

        if (keyboard.qKey.wasPressedThisFrame)
        {
            ChangeStretchKeepingPose(() => _stretchScale = Mathf.Max(0.25f, _stretchScale - 0.25f));
        }

        if (keyboard.eKey.wasPressedThisFrame)
        {
            ChangeStretchKeepingPose(() => _stretchScale += 0.25f);
        }
    }

    // 伸ばす設定を変えると再生時間とクリップの時刻の対応が変わるため、今のポーズ（クリップの時刻）が変わらないように再生時間を合わせ直す
    private void ChangeStretchKeepingPose(System.Action change)
    {
        float clipTime = ToClipTime(_time);
        change();
        _time = ToPlaybackTime(clipTime);
    }

    private void StepFrame(int direction)
    {
        _isPlaying = false;
        float frameDuration = 1f / FrameRate;
        int frame = Mathf.RoundToInt(_time / frameDuration) + direction;
        _time = Mathf.Clamp(frame * frameDuration, 0f, PlaybackLength);
    }

    private void ChangeSpeed(int direction)
    {
        int index = 0;
        for (int i = 0; i < SpeedSteps.Length; i++)
        {
            if (Mathf.Abs(SpeedSteps[i] - _playbackSpeed) < Mathf.Abs(SpeedSteps[index] - _playbackSpeed)) index = i;
        }
        index = Mathf.Clamp(index + direction, 0, SpeedSteps.Length - 1);
        _playbackSpeed = SpeedSteps[index];
    }

    // 2つのクリップを同じ時刻で当てる。短い方は最後のコマで止める
    private void Sample()
    {
        float clipTime = ToClipTime(_time);

        if (_characterInstance != null && _characterClip != null)
        {
            _characterClip.SampleAnimation(_characterInstance, Mathf.Min(clipTime, _characterClip.length));
        }

        if (_cameraInstance != null && _cameraClip != null)
        {
            _cameraClip.SampleAnimation(_cameraInstance, Mathf.Min(clipTime, _cameraClip.length));
        }
    }

    private void ApplyCameraMode()
    {
        bool useAnimationCamera = _useAnimationCamera && _animationCamera != null;
        if (_animationCamera != null) _animationCamera.enabled = useAnimationCamera;
        if (_overviewCamera != null) _overviewCamera.enabled = !useAnimationCamera;
    }

    // FBXのカメラはインポート時にCameraコンポーネントが付く。付いていなければ（インポート設定でカメラを読まない等）
    // persp1（なければ一番上）に付けて、少なくとも位置と向きは確認できるようにする
    private static Camera FindOrAddAnimationCamera(GameObject cameraInstance)
    {
        Camera camera = cameraInstance.GetComponentInChildren<Camera>(true);
        if (camera != null) return camera;

        Transform target = cameraInstance.transform;
        foreach (Transform child in cameraInstance.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "persp1")
            {
                target = child;
                break;
            }
        }

        Debug.LogWarning("[YorokobiAnimationCheck] カメラのFBXにCameraが無かったので追加しました（画角のアニメーションは反映されません）", cameraInstance);
        return target.gameObject.AddComponent<Camera>();
    }

    private void ReplaceMaterials(GameObject instance)
    {
        if (_replaceMaterials == null || _replaceMaterials.Length == 0) return;

        foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null) continue;
                foreach (Material replacement in _replaceMaterials)
                {
                    if (replacement != null && replacement.name == materials[i].name)
                    {
                        materials[i] = replacement;
                        break;
                    }
                }
            }
            renderer.sharedMaterials = materials;
        }
    }

    private void CreateGround()
    {
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.SetParent(transform, false);
        ground.transform.localScale = new Vector3(3f, 1f, 3f);
        Destroy(ground.GetComponent<Collider>());
    }

    // 確認用カメラはキャラの腰の骨を正面（キャラの前方）から見る位置から始める。
    // メッシュのBoundsは開始直後だと正しく出ないため骨の位置を使う
    private void InitializeOrbit()
    {
        if (_characterInstance == null) return;

        foreach (Transform bone in _characterInstance.GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == _orbitPivotBoneName)
            {
                _orbitPivotBone = bone;
                break;
            }
        }

        _orbitYaw = _characterInstance.transform.eulerAngles.y + 180f;
    }

    private Vector3 OrbitPivot
    {
        get
        {
            if (_orbitPivotBone != null) return _orbitPivotBone.position;
            return transform.position + Vector3.up;
        }
    }

    private void OnGUI()
    {
        const float width = 460f;
        GUILayout.BeginArea(new Rect(10f, 10f, width, 210f), GUI.skin.box);

        int frame = Mathf.RoundToInt(_time * FrameRate);
        int lastFrame = Mathf.RoundToInt(PlaybackLength * FrameRate);
        GUILayout.Label($"{(_isPlaying ? "再生中" : "停止中")}  {frame} / {lastFrame} コマ  ({_time:0.00} / {PlaybackLength:0.00} 秒)" +
                        $"   元のコマ {CurrentClipFrame}");
        GUILayout.Label($"速度 x{_playbackSpeed:0.##}   ループ {(_loop ? "ON" : "OFF")}   " +
                        $"カメラ: {(_useAnimationCamera && _animationCamera != null ? "アニメーション" : "確認用")}");

        float stretchSeconds = Mathf.Max(0f, StretchEndTime - StretchStartTime);
        string stretchState = HasStretch ? "ON" : (_stretchEnabled ? "ON（区間が未設定）" : "OFF");
        GUILayout.Label($"区間を伸ばす {stretchState}:  元のコマ {_stretchStartFrame}〜{_stretchEndFrame}  x{_stretchScale:0.##}" +
                        $"  ({stretchSeconds:0.00}秒 → {stretchSeconds * _stretchScale:0.00}秒)");

        float newTime = GUILayout.HorizontalSlider(_time, 0f, PlaybackLength);
        if (!Mathf.Approximately(newTime, _time))
        {
            _time = newTime;
            _isPlaying = false;
        }

        GUILayout.Space(8f);
        GUILayout.Label("Space 再生/停止   R 最初から   ←→ コマ送り   ↑↓ 速度");
        GUILayout.Label("C カメラ切替   L ループ   確認用カメラ: 右ドラッグ回転 / ホイール距離");
        GUILayout.Label("Z / X 伸ばす始め / 終わりを今のコマに   S 伸ばすON/OFF   Q / E 倍率");

        if (_characterClip == null || _cameraClip == null)
        {
            GUILayout.Label("クリップが見つかりません。Inspectorでクリップを設定してください");
        }

        GUILayout.EndArea();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ResolveClipsFromModels();
    }

    // FBXの中のクリップは名前（Take 001）からファイルIDが決まるため、シーンに直接書かずにFBXから拾う
    private void ResolveClipsFromModels()
    {
        if (_characterClip == null) _characterClip = FindClip(_characterModel);
        if (_cameraClip == null) _cameraClip = FindClip(_cameraModel);
    }

    private static AnimationClip FindClip(GameObject model)
    {
        if (model == null) return null;

        string path = AssetDatabase.GetAssetPath(model);
        if (string.IsNullOrEmpty(path)) return null;

        foreach (Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
        }
        return null;
    }
#endif
}
