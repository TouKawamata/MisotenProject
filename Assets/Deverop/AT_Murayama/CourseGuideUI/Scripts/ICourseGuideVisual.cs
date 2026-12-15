namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// 進路ガイドUIの独自ビジュアル表現をプラグイン接続するためのインターフェース。
    /// シェーダー以外の表現（uGUIアニメーション・3Dホログラム・パーティクル等）を
    /// 後から追加する場合、本インターフェースを実装した MonoBehaviour を CustomVisual 欄へ割り当てるだけで連携できる。
    /// </summary>
    public interface ICourseGuideVisual
    {
        /// <summary>このビジュアルが想定するレイアウト領域（固定ボックス or 画面四辺オーバーレイ）。</summary>
        CourseGuidePatternLayout PreferredLayout { get; }

        /// <summary>毎フレーム呼ばれる更新窓口（0 GC Alloc を推奨）。</summary>
        void ApplySignal(in CourseGuideSignal signal);

        /// <summary>即座に非表示にする。</summary>
        void HideImmediate();
    }
}
