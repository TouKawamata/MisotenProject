using System;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

// キャラのアニメーション（FBX）を並べて確認するための動作確認用スクリプト。ゲーム本編では使わない。
// 1本ずつの再生と、並べた順に続けて再生する通し再生（Guard_s → 構えたまま待つ → Guard_e のように、つなぎを見る）ができる。
// AnimatorControllerを作らずに済むよう、AnimationClip.SampleAnimationで毎フレーム時刻を当てる（一時停止・コマ送りでもずれない）。
// 通し再生はクリップを切り替えるだけで、ブレンド（クロスフェード）はしない。
//
// 操作
//   Space : 再生 / 一時停止
//   R     : 最初から
//   ← / → : 1コマ戻す / 進める（一時停止する）
//   ↑ / ↓ : 再生速度を上げる / 下げる
//   A     : 通し再生 / 1本ずつ を切り替え
//   Tab   : 1本ずつのとき、次のアニメーションへ（1〜9キーで直接選ぶ）
//   L     : ループのON / OFF
//   確認用カメラ : 右ドラッグで回転・ホイールで距離
public class CharacterAnimationCheck : MonoBehaviour
{
    [Serializable]
    private class Entry
    {
        [Tooltip("アニメーションの入ったFBX")]
        public GameObject Model;

        [Tooltip("クリップ。空ならエディタ上でFBXから自動で拾う")]
        public AnimationClip Clip;

        public string Label => Model != null ? Model.name : (Clip != null ? Clip.name : "（未設定）");
    }

    [Header("確認するアニメーション")]
    [Tooltip("表示するキャラのFBX。空なら1つ目のアニメーションのFBXをそのまま使う")]
    [SerializeField] private GameObject _characterModel;

    [Tooltip("確認するアニメーション。通し再生ではこの順に再生する")]
    [SerializeField] private Entry[] _entries;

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

    [Tooltip("並べた順に続けて再生する。OFFなら選んだ1本だけ再生する")]
    [SerializeField] private bool _playInSequence = true;

    [Tooltip("通し再生で、次のアニメーションに移る前に最後のポーズのまま待つ秒数（ガードを構えている時間など）")]
    [Min(0f)]
    [SerializeField] private float _holdSeconds = 0.5f;

    [Header("カメラ")]
    [Tooltip("自由に見回すための確認用カメラ")]
    [SerializeField] private Camera _overviewCamera;

    [Tooltip("確認用カメラの回転の速さ（度 / ピクセル）")]
    [SerializeField] private float _orbitSensitivity = 0.3f;

    [Tooltip("確認用カメラの距離の変わる速さ")]
    [SerializeField] private float _zoomSensitivity = 0.002f;

    [Tooltip("確認用カメラが回り込む中心にする骨の名前（キャラに付いていく）")]
    [SerializeField] private string _orbitPivotBoneName = "spine_C0_0_jnt";

    private static readonly float[] SpeedSteps = { 0.1f, 0.25f, 0.5f, 1f, 1.5f, 2f };

    private GameObject _characterInstance;

    private float _time;
    private bool _isPlaying;
    private int _selectedIndex;

    private Transform _orbitPivotBone;
    private float _orbitYaw = 180f;
    private float _orbitPitch = 10f;
    private float _orbitDistance = 6f;

    private int EntryCount => _entries != null ? _entries.Length : 0;

    private float FrameRate
    {
        get
        {
            for (int i = 0; i < EntryCount; i++)
            {
                if (_entries[i].Clip != null && _entries[i].Clip.frameRate > 0f) return _entries[i].Clip.frameRate;
            }
            return 30f;
        }
    }

    private static float ClipLength(Entry entry) => entry != null && entry.Clip != null ? entry.Clip.length : 0f;

    // 再生時間での長さ。通し再生なら全クリップと間の待ち時間の合計
    private float PlaybackLength
    {
        get
        {
            if (EntryCount == 0) return 0f;
            if (!_playInSequence) return ClipLength(_entries[_selectedIndex]);

            float length = 0f;
            for (int i = 0; i < EntryCount; i++)
            {
                length += ClipLength(_entries[i]);
                if (i < EntryCount - 1) length += _holdSeconds;
            }
            return length;
        }
    }

    // 再生時間 → どのアニメーションの何秒目か。待ち時間の間は前のアニメーションの最後のポーズのままにする
    private void Evaluate(float playbackTime, out int index, out float clipTime)
    {
        index = Mathf.Clamp(_selectedIndex, 0, Mathf.Max(0, EntryCount - 1));
        clipTime = playbackTime;
        if (EntryCount == 0 || !_playInSequence) return;

        float start = 0f;
        for (int i = 0; i < EntryCount; i++)
        {
            float length = ClipLength(_entries[i]);
            bool isLast = i == EntryCount - 1;
            float end = start + length + (isLast ? 0f : _holdSeconds);

            if (playbackTime < end || isLast)
            {
                index = i;
                clipTime = Mathf.Min(playbackTime - start, length);
                return;
            }
            start = end;
        }
    }

    private void Awake()
    {
#if UNITY_EDITOR
        ResolveClipsFromModels();
#endif
        GameObject characterModel = _characterModel;
        if (characterModel == null && EntryCount > 0) characterModel = _entries[0].Model;

        if (characterModel != null)
        {
            _characterInstance = Instantiate(characterModel, transform, false);
            _characterInstance.name = characterModel.name;
            ReplaceMaterials(_characterInstance);
        }
        else
        {
            Debug.LogWarning("[CharacterAnimationCheck] 表示するキャラのFBXがありません", this);
        }

        for (int i = 0; i < EntryCount; i++)
        {
            if (_entries[i].Clip == null) Debug.LogWarning($"[CharacterAnimationCheck] {_entries[i].Label} のクリップが見つかりません", this);
        }

        if (_createGround) CreateGround();

        _isPlaying = _playOnStart;
        Sample();
        InitializeOrbit();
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
        if (_overviewCamera == null) return;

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

        if (keyboard.rKey.wasPressedThisFrame) _time = 0f;

        if (keyboard.rightArrowKey.wasPressedThisFrame) StepFrame(1);
        if (keyboard.leftArrowKey.wasPressedThisFrame) StepFrame(-1);

        if (keyboard.upArrowKey.wasPressedThisFrame) ChangeSpeed(1);
        if (keyboard.downArrowKey.wasPressedThisFrame) ChangeSpeed(-1);

        if (keyboard.lKey.wasPressedThisFrame) _loop = !_loop;

        if (keyboard.aKey.wasPressedThisFrame)
        {
            // 通し再生から1本ずつに切り替えるときは、今映っているアニメーションを選ぶ
            if (_playInSequence)
            {
                Evaluate(_time, out _selectedIndex, out _);
            }
            _playInSequence = !_playInSequence;
            _time = 0f;
        }

        if (EntryCount > 0)
        {
            if (keyboard.tabKey.wasPressedThisFrame) SelectEntry((_selectedIndex + 1) % EntryCount);

            Key[] digitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
            for (int i = 0; i < digitKeys.Length && i < EntryCount; i++)
            {
                if (keyboard[digitKeys[i]].wasPressedThisFrame) SelectEntry(i);
            }
        }
    }

    // 1本を選ぶと、1本ずつの再生にして最初から
    private void SelectEntry(int index)
    {
        _selectedIndex = index;
        _playInSequence = false;
        _time = 0f;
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

    private void Sample()
    {
        if (_characterInstance == null || EntryCount == 0) return;

        Evaluate(_time, out int index, out float clipTime);
        AnimationClip clip = _entries[index].Clip;
        if (clip != null) clip.SampleAnimation(_characterInstance, Mathf.Min(clipTime, clip.length));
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

    private Vector3 OrbitPivot => _orbitPivotBone != null ? _orbitPivotBone.position : transform.position + Vector3.up;

    private void OnGUI()
    {
        const float width = 460f;
        GUILayout.BeginArea(new Rect(10f, 10f, width, 150f + EntryCount * 22f), GUI.skin.box);

        Evaluate(_time, out int index, out float clipTime);
        int frame = Mathf.RoundToInt(_time * FrameRate);
        int lastFrame = Mathf.RoundToInt(PlaybackLength * FrameRate);
        GUILayout.Label($"{(_isPlaying ? "再生中" : "停止中")}  {frame} / {lastFrame} コマ  ({_time:0.00} / {PlaybackLength:0.00} 秒)");
        GUILayout.Label($"{(_playInSequence ? "通し再生" : "1本ずつ")}   速度 x{_playbackSpeed:0.##}   ループ {(_loop ? "ON" : "OFF")}" +
                        (_playInSequence ? $"   間の待ち {_holdSeconds:0.##}秒" : ""));

        float newTime = GUILayout.HorizontalSlider(_time, 0f, PlaybackLength);
        if (!Mathf.Approximately(newTime, _time))
        {
            _time = newTime;
            _isPlaying = false;
        }

        for (int i = 0; i < EntryCount; i++)
        {
            Entry entry = _entries[i];
            bool isCurrent = EntryCount > 0 && i == index;
            string clipFrame = isCurrent ? $"  {Mathf.RoundToInt(clipTime * FrameRate)} / {Mathf.RoundToInt(ClipLength(entry) * FrameRate)} コマ" : "";
            GUILayout.Label($"{(isCurrent ? "▶" : "　")} {i + 1}. {entry.Label}{clipFrame}");
        }

        GUILayout.Space(4f);
        GUILayout.Label("Space 再生/停止   R 最初から   ←→ コマ送り   ↑↓ 速度   L ループ");
        GUILayout.Label("A 通し/1本ずつ   Tab・数字 1本を選ぶ   右ドラッグ回転 / ホイール距離");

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
        if (_entries == null) return;
        foreach (Entry entry in _entries)
        {
            if (entry != null && entry.Clip == null) entry.Clip = FindClip(entry.Model);
        }
    }

    private static AnimationClip FindClip(GameObject model)
    {
        if (model == null) return null;

        string path = AssetDatabase.GetAssetPath(model);
        if (string.IsNullOrEmpty(path)) return null;

        foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
        {
            if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
        }
        return null;
    }
#endif
}
