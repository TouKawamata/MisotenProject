namespace AT_Murayama.PauseMenu
{
    /// <summary>
    /// ポーズメニューを置いたシーンの側から、ポーズメニューの振る舞いを変えるための口（任意）。
    /// PauseMenu.SetContext で登録する。登録しなければ、今までと同じ振る舞いになる（GameScene では登録しない）。
    /// 例：チュートリアル（テストフライト）が説明のために時間を止めている間は、ポーズを閉じても時間を動かさない。
    /// </summary>
    public interface IPauseMenuContext
    {
        /// <summary>
        /// true の間は、ポーズを閉じても Time.timeScale を 0 のままにし、再開（カウントダウン）は登録した側に任せる。
        /// </summary>
        bool IsHoldingTime { get; }

        /// <summary>
        /// true の間は、Esc でポーズを開かない（暗転中・シーンを移る直前など）。外から開く（TrackingLost）は止めない。
        /// </summary>
        bool BlocksUserPause { get; }

        /// <summary>
        /// 「リスタート」で読み直すシーン。null か空なら、今までどおりゲーム本編（SceneNames.Game）。
        /// </summary>
        string RestartSceneName { get; }
    }
}
