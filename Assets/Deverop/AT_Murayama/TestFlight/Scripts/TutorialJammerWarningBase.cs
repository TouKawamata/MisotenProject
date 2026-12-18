using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルから「妨害弾の警告UI」を動かすための窓口。TutorialDirector はこの型だけを使う。
    //
    // 今は、正式な警告UIが無いので、仮の警告（TutorialJammerWarningTemporary）を使っている（チーム確認 T5）。
    // 正式な警告UIができたら、次のようにつなぎ替える（TutorialDirector は変えなくてよい）：
    //  1. この型を継承したつなぎ役（例：TutorialJammerWarningAdapter）を新しく作り、各メソッドから正式なUIを呼ぶ
    //     ・正式なUIが、自分を狙う妨害弾を自分で見つけて警告を出すなら、NotifyIncoming / NotifyResolved / ClearAll は何もしなくてよい
    //     ・SetTutorialHighlight は、正式なUIを「見本として強調表示する」口（光らせる・点滅させる）を呼ぶ。口が無ければ、上に枠などを重ねて強調する
    //  2. TestFlight_Tutorial に付けて、TutorialDirector の「Jammer Warning」に入れる（仮の警告のコンポーネントは外すか、無効にする）
    public abstract class TutorialJammerWarningBase : MonoBehaviour
    {
        // プレイヤーを狙う妨害弾が撃たれた。shooter：撃った側。
        public abstract void NotifyIncoming(Transform shooter);

        // 撃たれた妨害弾がプレイヤーに届いた（当たった・シールドで防いだ）。
        public abstract void NotifyResolved();

        // 出ている警告をすべて消す（区間の始め直し・区間の切り替え・完了のとき）。
        public abstract void ClearAll();

        // 細かい説明の間、警告UIを見本として強調表示する（true で出す、false で戻す）。
        // 時間が止まっている（Time.timeScale = 0）間に呼ばれるので、実時間で動かすこと。
        public abstract void SetTutorialHighlight(bool highlighted);
    }
}
