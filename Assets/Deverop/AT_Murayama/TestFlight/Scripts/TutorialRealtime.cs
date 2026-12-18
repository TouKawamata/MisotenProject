using System.Threading;
using AT_Murayama.PauseMenu;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルの演出（説明・暗転・待ち時間）用の実時間。Time.timeScale = 0 の間も進む。
    // 1フレームで進める時間に上限を付ける。シーンの読み込み直後などで1フレームが数秒かかっても、
    // そのフレームで説明の秒数を使い切って、説明が一瞬で消えることがないようにするため。
    // ポーズメニューが開いている間は進めない（説明を読んでいる途中でポーズしても、閉じたら続きから数える）。
    public static class TutorialRealtime
    {
        // 1フレームで進める時間の上限（秒）。10fpsまでは実時間どおりに進む。
        public const float MaxDeltaTime = 0.1f;

        private static IPauseMenuController s_pauseMenu;

        // ポーズメニューが開いているか。
        public static bool IsPaused => s_pauseMenu != null && s_pauseMenu.IsOpen;

        public static float DeltaTime => IsPaused ? 0f : Mathf.Min(Time.unscaledDeltaTime, MaxDeltaTime);

        // 見張るポーズメニューを決める（TutorialDirector が初期化のときに呼ぶ）。
        public static void SetPauseMenu(IPauseMenuController pauseMenu)
        {
            s_pauseMenu = pauseMenu;
        }

        // 見張るのをやめる（決めたものと同じときだけ。シーンを抜けるとき）。
        public static void ClearPauseMenu(IPauseMenuController pauseMenu)
        {
            if (ReferenceEquals(s_pauseMenu, pauseMenu))
            {
                s_pauseMenu = null;
            }
        }

        // seconds 秒（上限付きの実時間。ポーズ中は数えない）待つ。
        public static async UniTask DelayAsync(float seconds, CancellationToken token)
        {
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                elapsed += DeltaTime;
            }
        }

        // ポーズメニューが閉じるまで待つ。
        public static async UniTask WaitWhilePausedAsync(CancellationToken token)
        {
            while (IsPaused)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }
    }
}
