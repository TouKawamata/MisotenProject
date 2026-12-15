using System;
using UnityEngine;
using UnityEngine.UI;

// カウントダウンの画像（3, 2, 1, GO!）を1枚ずつ、拡大・縮小とフェードを付けて表示する。数字は右から左へのスライドも付けられる。
// いつ何を出すかはCountdownUIが決める。ここは渡された数の画像を1回再生して、終わったら消すだけ。
[RequireComponent(typeof(Image))]
public class CountdownImageView : MonoBehaviour
{
    // 1枚分の動き。出だしはStartScaleから等倍へ、終わりは等倍からEndScaleへ動かし、最後にフェードアウトする。
    [Serializable]
    private struct Motion
    {
        [Tooltip("表示するときの画像の高さ（Canvasの基準解像度での値）。余白も含む。幅は画像の縦横比で決まる")]
        public float Height;
        [Tooltip("オンにすると出だしと終わりに大きさを変える。オフなら等倍のまま（フェードアウトはする）")]
        public bool IsScaleEnabled;
        [Tooltip("出た瞬間の大きさ（等倍に対する倍率）")]
        public float StartScale;
        [Tooltip("出てから等倍になるまでの秒数")]
        public float StartDuration;
        [Tooltip("消える瞬間の大きさ（等倍に対する倍率）")]
        public float EndScale;
        [Tooltip("消える前に大きくなり始めてから消えるまでの秒数")]
        public float EndDuration;
        [Tooltip("フェードアウトにかける秒数")]
        public float FadeDuration;
    }

    // 横の動き。右（+Distance）から入って中央で止まり、左（-Distance）へ抜ける。
    [Serializable]
    private struct Slide
    {
        [Tooltip("オンにすると右から入って左へ抜ける。オフなら中央に出たまま動かない")]
        public bool IsEnabled;
        [Tooltip("入ってくる位置・抜けていく位置の、中央からの距離（Canvasの基準解像度での値。画面の端は960）")]
        public float Distance;
        [Tooltip("右から入って中央に着くまでの秒数")]
        public float InDuration;
        [Tooltip("中央から左へ抜けるまでの秒数")]
        public float OutDuration;
        [Tooltip("入ってくるときにフェードインにかける秒数")]
        public float FadeInDuration;
    }

    [Header("画像")]
    [Tooltip("数字の画像。1, 2, 3 の順に入れる")]
    [SerializeField] private Sprite[] _numberSprites;
    [SerializeField] private Sprite _goSprite;

    [Header("数字（3, 2, 1）")]
    [Tooltip("数字1枚を表示する秒数。RaceManagerが1秒ごとに数えるので、1より長くすると消える前に次の数字へ変わる")]
    [SerializeField] private float _numberDuration = 1f;
    [SerializeField] private Motion _numberMotion = new Motion
    {
        Height = 246f,
        IsScaleEnabled = true,
        StartScale = 1.46f,
        StartDuration = 0.167f,
        EndScale = 1.115f,
        EndDuration = 0.24f,
        FadeDuration = 0.2f
    };
    [SerializeField] private Slide _numberSlide = new Slide
    {
        IsEnabled = true,
        Distance = 900f,
        InDuration = 0.25f,
        OutDuration = 0.24f,
        FadeInDuration = 0.1f
    };

    [Header("GO!")]
    [Tooltip("GO!を表示する秒数（消えるときのフェードも含む）")]
    [SerializeField] private float _goDuration = 1f;
    [SerializeField] private Motion _goMotion = new Motion
    {
        Height = 262f,
        IsScaleEnabled = true,
        StartScale = 0.45f,
        StartDuration = 0.167f,
        EndScale = 1.35f,
        EndDuration = 0.24f,
        FadeDuration = 0.2f
    };

    private Image _image;
    private Motion _motion;
    private Slide _slide;
    private float _duration;
    private float _startTime;
    private bool _isUnscaledTime;
    private bool _isPlaying;

    // CountdownUIのInitialize（VContainer）がこのAwakeより先に呼ぶことがあるので、使うときに取得する。
    private Image TargetImage => _image != null ? _image : (_image = GetComponent<Image>());

    private float CurrentTime => _isUnscaledTime ? Time.unscaledTime : Time.time;

    private void Awake()
    {
        TargetImage.raycastTarget = false;
        TargetImage.enabled = _isPlaying;
    }

    private void Update()
    {
        if (!_isPlaying)
        {
            return;
        }

        float elapsed = CurrentTime - _startTime;
        if (elapsed >= _duration)
        {
            Hide();
            return;
        }

        Apply(elapsed);
    }

    // countは残りの数。0ならGO!を出す。
    // ポーズからの再開のカウントダウンはTime.timeScaleが0のまま進むので、isUnscaledTimeをtrueにして実時間で動かす。
    public void Play(int count, bool isUnscaledTime)
    {
        Sprite sprite = GetSprite(count);
        if (sprite == null)
        {
            Debug.LogWarning($"CountdownImageView: カウント {count} の画像が未設定です", this);
            Hide();
            return;
        }

        bool isNumber = count > 0;
        _motion = isNumber ? _numberMotion : _goMotion;
        _slide = isNumber ? _numberSlide : default;
        _duration = isNumber ? _numberDuration : _goDuration;
        _isUnscaledTime = isUnscaledTime;
        _startTime = CurrentTime;
        _isPlaying = true;

        TargetImage.sprite = sprite;
        TargetImage.rectTransform.sizeDelta = new Vector2(_motion.Height * sprite.rect.width / sprite.rect.height, _motion.Height);
        TargetImage.enabled = true;
        Apply(0f);
    }

    public void Hide()
    {
        _isPlaying = false;
        TargetImage.enabled = false;
    }

    private Sprite GetSprite(int count)
    {
        if (count <= 0)
        {
            return _goSprite;
        }

        return count <= _numberSprites.Length ? _numberSprites[count - 1] : null;
    }

    private void Apply(float elapsed)
    {
        float scale = EvaluateScale(_motion, elapsed, _duration);
        TargetImage.rectTransform.localScale = new Vector3(scale, scale, 1f);

        // 表示する位置は親（Countdown）で決めるので、ここでは中央からのずれだけを入れる。
        TargetImage.rectTransform.anchoredPosition = new Vector2(EvaluateSlideOffset(_slide, elapsed, _duration), 0f);

        Color color = TargetImage.color;
        color.a = EvaluateAlpha(_motion, elapsed, _duration) * EvaluateSlideAlpha(_slide, elapsed);
        TargetImage.color = color;
    }

    private static float EvaluateScale(Motion motion, float elapsed, float duration)
    {
        if (!motion.IsScaleEnabled)
        {
            return 1f;
        }

        // 出だしは素早く動いて等倍でゆっくり止まり、終わりはゆっくり動き始めて加速する（どちらも2乗のカーブ）。
        float start = 1f - Progress(elapsed, motion.StartDuration);
        float end = Progress(elapsed - (duration - motion.EndDuration), motion.EndDuration);
        return 1f + (motion.StartScale - 1f) * start * start + (motion.EndScale - 1f) * end * end;
    }

    private static float EvaluateAlpha(Motion motion, float elapsed, float duration)
    {
        return 1f - Progress(elapsed - (duration - motion.FadeDuration), motion.FadeDuration);
    }

    private static float EvaluateSlideOffset(Slide slide, float elapsed, float duration)
    {
        if (!slide.IsEnabled)
        {
            return 0f;
        }

        float start = 1f - Progress(elapsed, slide.InDuration);
        float end = Progress(elapsed - (duration - slide.OutDuration), slide.OutDuration);
        return slide.Distance * (start * start - end * end);
    }

    private static float EvaluateSlideAlpha(Slide slide, float elapsed)
    {
        return slide.IsEnabled ? Progress(elapsed, slide.FadeInDuration) : 1f;
    }

    // 秒数が0以下のときは、その動きが始まった瞬間に終わったものとして扱う。
    private static float Progress(float elapsed, float duration)
    {
        if (duration <= 0f)
        {
            return elapsed >= 0f ? 1f : 0f;
        }

        return Mathf.Clamp01(elapsed / duration);
    }
}
