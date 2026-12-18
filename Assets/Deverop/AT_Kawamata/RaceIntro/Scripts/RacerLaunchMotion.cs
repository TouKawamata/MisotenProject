using AT_Murayama.PlayerAnimation;
using UnityEngine;

// スタートの演出で、レーサー1人分の見た目（キャラクターモデル）の位置・姿勢・足裏の炎を動かす。
// 動かすのはRacerAnimationControllerのCharacterAnimatorのTransformだけで、レーサー本体（当たり判定・Mainカメラ）はスタート位置に置いたままにする。
// 終わったら必ずRestoreを呼ぶ（見た目の位置・再生速度・炎を元に戻す）。
public sealed class RacerLaunchMotion
{
    private static readonly int SetUpStateHash = Animator.StringToHash(RacerAnimationProfile.StateSetUp);
    private static readonly int FlyStateHash = Animator.StringToHash(RacerAnimationProfile.StateFly);
    private static readonly int FlightBlendStateHash = Animator.StringToHash(RacerAnimationProfile.StateFlightBlend);

    // Set upの最後の姿勢から始めるための、再生開始の位置（秒）。Set upはループしないので、長さより大きければ最後の姿勢で止まる。
    private const float SetUpEndOffsetSeconds = 60f;

    private readonly Animator _animator;
    private readonly Transform _character;
    private readonly BoostFlameView _flameView;
    private readonly Vector3 _restLocalPosition;
    private readonly Quaternion _restLocalRotation;
    private readonly float _restAnimatorSpeed;

    private RacerLaunchMotion(Animator animator, BoostFlameView flameView)
    {
        _animator = animator;
        _character = animator.transform;
        _flameView = flameView;
        _restLocalPosition = _character.localPosition;
        _restLocalRotation = _character.localRotation;
        _restAnimatorSpeed = animator.speed;
    }

    // 見た目を動かせないレーサー（キャラクターモデルの無いDummyRacerなど）ならnullを返す。
    public static RacerLaunchMotion Create(Transform racer)
    {
        if (racer == null)
        {
            return null;
        }

        var animationController = racer.GetComponentInChildren<RacerAnimationController>();
        if (animationController == null || animationController.CharacterAnimator == null)
        {
            return null;
        }

        return new RacerLaunchMotion(animationController.CharacterAnimator, racer.GetComponentInChildren<BoostFlameView>());
    }

    // 今の見た目の位置。
    public Vector3 Position => _character.position;

    // キャラクターモデルの中から、名前でボーンを探す（無ければnull）。
    public Transform FindBone(string boneName)
    {
        foreach (Transform bone in _character.GetComponentsInChildren<Transform>(true))
        {
            if (bone.name == boneName)
            {
                return bone;
            }
        }

        return null;
    }

    // スタート位置に着いたときの、見た目の位置・向き。
    public Vector3 GridPosition => _character.parent != null ? _character.parent.TransformPoint(_restLocalPosition) : _restLocalPosition;

    public Quaternion GridRotation => _character.parent != null ? _character.parent.rotation * _restLocalRotation : _restLocalRotation;

    public void SetPose(Vector3 position, Quaternion rotation)
    {
        _character.SetPositionAndRotation(position, rotation);
    }

    // 立ち姿（Set upの最初の姿勢）で止める。
    public void PlayStand()
    {
        _animator.Play(SetUpStateHash, 0, 0f);
        _animator.speed = 0f;
    }

    // Set up（腕を開いてふらつく → 安定する）の、指定した位置の姿勢にする。rateは0（最初）〜1（最後）。毎フレーム呼んで動かす。
    public void SetSetUpPose(float rate)
    {
        _animator.Play(SetUpStateHash, 0, Mathf.Clamp01(rate));
        _animator.speed = 0f;
    }

    // Set upの最後の姿勢（安定して立つ）で止める。
    public void PlaySetUpEnd()
    {
        _animator.speed = 1f;
        _animator.Play(SetUpStateHash, 0, 1f);
    }

    // 今の姿勢から、fadeSeconds秒かけてflyの姿勢に移る（Take offは使わない）。
    public void FadeToFly(float fadeSeconds)
    {
        _animator.speed = 1f;
        _animator.CrossFadeInFixedTime(_animator.HasState(0, FlyStateHash) ? FlyStateHash : FlightBlendStateHash, fadeSeconds, 0, 0f);
    }

    // 今の姿勢から、fadeSeconds秒かけて待機の姿勢（Set upの最後の姿勢）に移る。GOでTake off → flyに移れる。
    public void FadeToSetUpEnd(float fadeSeconds)
    {
        _animator.speed = 1f;
        _animator.CrossFadeInFixedTime(SetUpStateHash, fadeSeconds, 0, SetUpEndOffsetSeconds);
    }

    public void SetFlamesHidden(bool isHidden)
    {
        if (_flameView != null)
        {
            _flameView.SetHidden(isHidden);
        }
    }

    // 見た目の位置・再生速度・炎を元に戻す（再生中のモーションは変えない）。シーンの破棄で、参照先が先に無くなっていることもある。
    public void Restore()
    {
        if (_character != null)
        {
            _character.SetLocalPositionAndRotation(_restLocalPosition, _restLocalRotation);
        }

        if (_animator != null)
        {
            _animator.speed = _restAnimatorSpeed;
        }

        SetFlamesHidden(false);
    }
}
