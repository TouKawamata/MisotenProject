# ヘルメットHUD 設計メモ

キャラクターのヘルメットの内側がモニターになっているような HUD（参考：アイアンマンのゲームの HUD）を作る。
作業ルール（作業場所・既存ファイルを変えるときは承認を得る・コードの書き方・パスの書き方）は `AT_Miyata/CPU/CPU_DesignNotes.md` と同じ。
古いブランチ `Miyata_HelmetHUD` とその設計は参考にしない（ユーザーの希望で、このブランチ `Miyata_HelmetHUD_2` で一から作る）。

## 再開するとき（まずここを読む）
1. 一番下の「現状と残っていること」の **引き継ぎ** を読む。
2. 進め方（このセッションでの流れ）：
   1. 新しい表現・大きな変更は、**作る前に**今の仕組みを調べて、案（候補が複数あれば比較とおすすめ）・確かめ方を見せ、ユーザーの OK をもらう。
   2. 作る → C# のコンパイル確認（下の「コンパイル確認」）→ 作ったもの・確かめ方・調整の目安を伝える。
   3. ユーザーが Unity（`Scenes/HelmetHUD_Test.unity`）で確かめて OK が出たら、「現状と残っていること」に日付つきで書く。
3. git のコミット・ブランチ操作はユーザーが自分で行う。こちらからはしない。
4. GameScene・他のメンバーのファイル・共有のアセット（ProjectSettings・`Assets/Settings` など）を変えるときは、先に変更内容を見せて承認をもらう。
5. ユーザーへの質問の選択肢は日本語で書く。

## 決まっていること（2026-12-10）
- **方式：RT 方式。** HUD 専用カメラ（透視投影）で HUD を RenderTexture に描き、画面全体の Overlay の Canvas に重ねる。
  - 直接重ねる方式（HUD カメラを URP の Overlay カメラにして Camera Stack に足す）と比べて決めた。RT 方式は、HUD 全体の加工（グリッチ・ちらつき・歪み・HUD だけの発光・まとめてのフェード）ができ、ほかの Overlay の Canvas との重なり順を描画順で自由に決められる。代わりに RT が1枚増え、重ねる描画も1回増える。
- **配置：** 各 UI の配置は今のまま。参考画像の配置を完全に再現するつもりはない。どう配置するかは後で相談する。
- **採用する表現：** 円を重ねて、UI の軸にする表現（何重かの輪・回る目盛り・点線など）。
- 左右のパネルを傾ける・色の状態（水色・オレンジ・赤）は候補。順番は相談して決める。

## 構成（`AT_Miyata/HelmetHUD/`）
```
Prefabs/HelmetHUD.prefab                シーンに置くもの（Rig・HUD カメラ・重ねる Canvas・RaceHUD・円の組）。下のメニューで作る
Scripts/HelmetHudRig.cs                 土台。HelmetHUD.prefab の一番上
Scripts/HelmetHudSaveGuard.cs           編集中に変えた状態を保存しないための仕組み（保存の前に戻し、後でつなぎ直す）
Editor/HelmetHudPrefabBuilder.cs        メニュー Tools/HelmetHUD/（Prefab を作る・シーンの RaceHUD を置き換える）
Reference/                              参考画像（アイアンマンのゲーム・映画の HUD。ユーザーが置いた）
Shaders/HelmetHudComposite.shader       RT を画面に重ねる（HelmetHud/Composite）。HUD 全体の加工はここに足す
Rendering/HelmetHud_Renderer.asset      HUD カメラ用の Renderer（Feature なし、Forward）
Scenes/HelmetHUD_Test.unity             確認用。MainScenes/GameScene のコピー（2026-12-10）。RaceHUD を HelmetHUD.prefab に置き換えたもの
Scripts/HelmetHudBoot.cs                起動アニメ。HelmetHUD.prefab の一番上（HelmetHudRig と同じ GameObject）
Scripts/HudPartBoot.cs                  ミニマップ・残弾表示の起動アニメ。HelmetHUD.prefab の一番上
Scripts/HudBootUtil.cs                  起動アニメの小物（点滅の形・文字の出し方など）
Shaders/HudPartScan.shader              HudPartBoot の横縞（HelmetHud/PartScan）。.meta の GUID は手で付けた（ea992c3f…、ビルダーが使う）
Scripts/HudRingLayer.cs                 円の飾り1枚（uGUI の Graphic）
Scripts/HudRingStack.cs                 円の組の入れ物。全体の傾き・奥行き・速さの倍率
Shaders/HudRingLayer.shader             円を描く（HelmetHud/RingLayer）
Materials/HudRingLayer.mat              上のシェーダーのマテリアル（HudRingLayer の Material 欄に入れる）
Prefabs/HudRings_Charge.prefab          BoostHUD・ShieldHUD 用の円の組（4枚）
```

## HelmetHUD.prefab（2026-12-12）
- ユーザーの希望：中央を向く姿を**再生しなくても**見たい。別のシーンに置くとき、参照を入れ直したくない。→ 再生中に作る・付けるのをやめ、すべて Prefab の中に置いた形にした（RaceHUD.prefab に直接入れる案と比べ、ほかのシーンに影響しないこちらに決めた）。
```
HelmetHUD（HelmetHudRig）
├ HelmetHud_Camera       HUD 専用カメラ（保存は OFF）
├ HelmetHud_Composite    重ねる Overlay の Canvas（保存は OFF）＞ HelmetHud_Image（RawImage）
└ RaceHUD（AT_Miyata/UI/Prefabs/RaceHUD.prefab をそのまま入れたもの）
    ├ BoostHUD  ＞ 一番最初の子に HudRings_Charge
    └ ShieldHUD ＞ 一番最初の子に HudRings_Charge（localScale.x = -1 で左右反転）
```
- RaceHUD・BoostHUD・ShieldHUD の Prefab は変えていない。参照はすべて Prefab の中で完結する。RaceHUD がシーンのもの（`_raceManager`・`_boost` など）を指す参照は、今までどおりシーンごとに入れる。
- **組み立て方**：Prefab は手で YAML を書かず、メニューで作る。
  - `Tools/HelmetHUD/HelmetHUD の Prefab を作る`：上の形の Prefab を `HudRings_Charge` と同じフォルダに作る（あれば作り直す。Prefab の中で変えた値は消える）。
  - `Tools/HelmetHUD/開いているシーンの RaceHUD を HelmetHUD に置き換える`：シーンの RaceHUD を HelmetHUD に置き換える。シーンで変えていた値（位置・大きさ・`_raceManager` などの参照）と、シーンのほかのものから RaceHUD の中への参照を引き継ぐ。前の作り（シーンに直接置いた HelmetHudRig・HelmetHudRingMount）も消す。Undo で戻せる。シーンで足した・消したオブジェクトは引き継がない（警告を出す）。
- **編集中も動く**（HelmetHudRig・HudRingStack は `[ExecuteAlways]`）。Game ビューで HUD カメラ越しの姿が見える。編集中は円の回転・明滅・軸の揺れはなし（再生中だけ）。
- **編集中に変えたものは保存しない**：
  - HelmetHudRig がつないだ状態（Canvas の Render Mode・Layer・カメラ／重ねる Canvas の ON・RT・マテリアル）は、保存の直前に外して、保存の後につなぎ直す（`HelmetHudSaveGuard`。シーンの保存・Prefab モードの保存の両方）。RT・マテリアルは HideAndDontSave。
  - HudRingStack が変える UI の向きは `DrivenRectTransformTracker`（Rotation）で「動かしている値」にする（Inspector で灰色、Prefab の変更にならない）。保存の直前にも元に戻す。
  - 保存されている状態は「HUD カメラ・重ねる Canvas が OFF、RaceHUD は Overlay」。HelmetHudRig を OFF にしても、今までの表示になる。
- 再生の開始・終了をまたいで「つないだまま」の状態が残っていたときは、元を Overlay・UI の Layer とみなして戻す。

## HelmetHudRig の仕組み
- OnEnable で、Prefab の中の `HelmetHud_Camera`（HUD 専用カメラ）と `HelmetHud_Composite`（Overlay の Canvas ＋ RawImage）を ON にし、RT（画面と同じ大きさ。編集中は Game ビューの大きさ）を作ってつなぐ。OnDisable ですべて外し、Canvas の設定と Layer を元に戻す。**コンポーネントの ON/OFF で、今までの表示と見比べられる。**
- 必要なもの（Layer・シェーダー・カメラ・重ねる Canvas）がないときは、警告を出して何もしない（前のように自分を OFF にはしない。編集中に OFF が保存されるのを避けるため）。
- `Targets` の Canvas（一番上の Canvas だけ）を Screen Space - Camera にして、HUD カメラにつなぐ。子も含めて Layer を `HelmetHUD`（31）にする。HUD カメラはこの Layer だけを映す。
- HUD カメラ：透視投影（画角 30 度）、コースから離れた (0, -10000, 0) に置く、透明で消す、Post Processing・影・アンチエイリアス・HDR・MSAA は OFF。Canvas はカメラから 10 の距離に、画面いっぱいに描かれるので、傾けなければ見た目は今と同じ。
- Renderer は PC_RPAsset の Renderer List から**名前で**探す（`HelmetHud_Renderer`）。見つからなければ警告を出して既定の Renderer で描く（その場合、PC_Renderer の Full Screen Pass（集中線・ノイズ・トライトーンなど）が HUD にもかかる）。
- RT：R8G8B8A8_SRGB（プロジェクトはリニアの色空間。Overlay と同じブレンドになるように）、深度は D24S8（Mask のステンシル用）。画面の大きさが変わったら作り直す。
- 重ね方：RT の中身は乗算済みアルファとして扱い、`Blend One OneMinusSrcAlpha` で重ねる。UI の標準シェーダーと TextMeshPro は、透明な RT に描くと乗算済みになる。
  - 自前の UI シェーダーは、アルファのブレンドを `One OneMinusSrcAlpha` にしておく（そうしないと半透明の部分が明るく・濃さがずれる）。`AT_Miyata/UI/Shaders/UIRingGauge.shader` は `Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha` に変えた（Overlay での見た目は変わらない）。
- 重ねる Canvas の描画順は 0（今の RaceHUD と同じ）。PauseMenu（200）・カメラ警告（1000）より奥。

## 円の飾り（2026-12-10）
- 決めたこと：シェーダーで描く。最初は BoostHUD・ShieldHUD に付ける。**`UI_ring` はデザイナーが一番手前のリングとして描いたもの**なので、新しい円はすべてそれより奥（一番最初の子、軸に沿って奥）に入れる。ジャイロの傾きを入れる。
- **形のイメージ（ユーザーの希望）**：円がばらばらに傾くのではなく、**1本の見えない軸を中心にした1つの立体**。円は同じ向きに傾き、その軸が**見ている人の方を向く**。最初は円ごとに傾けて揺らす形で作ったが、この希望を受けて作り直した。
- `HudRingLayer`（MaskableGraphic）：種類は「線」「点線・円弧」「目盛り」。形の値は頂点データ（TEXCOORD1・2）で渡すので、同じマテリアルの円はまとめて描ける。出力は乗算済みアルファ。四角形の短い辺に合わせた正方形に描き、半径は正方形の半分を1とした割合。
  - 円ごとに持つ動きは、軸まわりの回転（Z）・軸に沿った奥行き（z。プラスで奥、元の UI は 0 の面）・明滅（CanvasRenderer の alpha）だけ。傾きは持たない。メッシュは作り直さない。
- `HudRingStack`（組の入れ物）：組全体の軸の向きを決める。
  - LateUpdate で、軸（Z）を**画面中央の奥の1点**へ向ける（2026-12-12 に変更。下の「中央を向く」を参照）。`Facing` で 0＝画面と平行～1＝まっすぐ向く。そこから `Tilt Offset`（x 上下・y 左右、度）だけずらし、`Wobble`（8の字、ゆっくり）で揺らす。
  - `Rotate Parent` が ON（初期値）なら、付けた先の UI（BoostHUD など）ごと向きを変える。→ `UI_ring`・ゲージ・アイコンが立体の一番手前の面になる。外したとき（OFF・削除）は元の向きに戻す。
  - HUD 専用カメラで描いていない（Overlay）ときは、画面と平行を基準にする。
  - 左右反転（自分の localScale.x がマイナス）のときは、左右の傾きも反転する。
  - 確認用の倍率：`Gyro Strength`（0 でカメラの方をまっすぐ向くだけ）、`Depth Scale`（0 で同じ面）、`Speed Scale`。
- 円の組は HelmetHUD.prefab の中で BoostHUD・ShieldHUD の一番最初の子に入れてある（上の「HelmetHUD.prefab」）。前は `HelmetHudRingMount` が再生中に付けていたが、2026-12-12 に削除した。
- 透視の強さの目安：HUD カメラの画角 30 度・1080px の高さだと、カメラから Canvas までは約 2015px。奥行き 180px で約 9% 小さく見える。もっと立体感がほしいときは、奥行きを増やすか、HelmetHudRig の画角を広げる。
- **中央を向く（2026-12-12、ユーザーの希望）**：「自分の方向」はカメラ（目）ではなく**画面中央**のこと。フルフェイスマスクの内側に表示されていて、中の人が見やすいように全体が丸く中央を向くイメージ。
  - 目の方を向くだけ（前の作り）だと、透視で見ると平らに見えて、中央を向いているように見えない。
  - そこで、向く先を「画面中央の線上で、カメラから UI の面までの `Center Focus` の割合の点」にした（`focus = カメラ + 前 × (UI までの奥行き × Center Focus)`）。0 で前と同じ（目の方を向く）、大きいほど端の UI が中央へ回り込む。上下にある UI は上下にも中央を向く。
  - 目安（画角 30 度・1080px、カメラから面まで約 2015px）：中央から 700px 横の UI は、Center Focus 0 で約 19 度、0.5 で約 35 度、0.7 で約 49 度 回る。
- `HudRings_Charge` の初期値（600px の正方形。`UI_ring` の見た目の半径は約 0.63、ゲージは約 0.48）。軸：Facing 1、Center Focus 0.5、Tilt Offset (0, 0)、Wobble (3, 4) 0.06Hz。（2026-12-12 まではユーザーの調整で Facing 0.169・Tilt Offset (-8, 14)。中央を向く形にするため変えた）

| 名前 | 種類 | 半径 | 太さ | その他 | 回転（度/秒） | 奥行き | 濃さ |
|---|---|---|---|---|---|---|---|
| Ticks_Inner | 目盛り | 0.72 | 0.035 | 72本、6本ごとに長い（1.8倍） | -6 | 30 | 0.55 |
| Line_Thin | 線 | 0.78 | 0.006 | 明滅 0.3 | 0 | 70 | 0.4 |
| Dash_Mid | 点線 | 0.86 | 0.012 | 40個、割合 0.6 | 10 | 120 | 0.5 |
| Arc_Outer | 円弧 | 0.95 | 0.03 | 3個、割合 0.16、20度から | -4 | 180 | 0.65 |

- 色はすべて水色 (0.55, 0.92, 1)。調整は `HudRings_Charge` の Prefab を開いて行う（再生中に変えた値は止めると消える）。軸の向き（カメラの方を向く・揺れ）は再生中だけ動く。

## ブースト・シールドの見た目（2026-12-12）
BoostHUD・ShieldHUD の Prefab（`AT_Miyata/UI/Prefabs/`）に直接入れた（ユーザーが選んだ。RaceHUD を使うすべてのシーンが新しい見た目になる）。
- **ブースト**：
  - ゲージを、下 1/4 が欠けた 270 度の弧にした（`RingGaugeGraphic`：Start Angle 45・Arc Angle 270・Clockwise ON。左下から上を通って右下へたまる）。
  - **使えるところの線**：`RingGaugeGraphic` に目印の線（Marker：位置・太さ px・リングからのはみ出し・色）を足した。位置は `ChargeGaugeView` が `BoostController.MinGaugeToActivateNormalized` に合わせる（`Sync Marker`）。今は 10%。
    - `BoostController`（川俣さんのファイル）に、読むだけのプロパティ `MinGaugeToActivateNormalized` を1つ足した（ユーザーの承認済み。川俣さんへの連絡はユーザーが行う）。
  - **色**（ユーザーの希望で、量ではなく状態で分ける）：ブースト中＝黄、発動できる（`CanActivate`）＝緑、それ以外（足りない・オーバーヒート・再発動できない時間）＝赤。0.15 秒でなめらかに切り替える。色は `ChargeGaugeView` の Boost の色の欄。
- **シールド**：
  - ゲージ（Gauge）は OFF にした（Prefab に残してある）。
  - 壊れているあいだ、真ん中のアイコンを薄く（`Broken Icon Alpha` 0.3）し、上にひび割れ（`Crack`、ShieldHUD の最後の子）を出す。壊れた瞬間は 1.2 倍から縮めて出す。直ったら消す。0.12 秒で切り替える。
  - `Crack` は Prefab では OFF（編集中に普段の見た目が見えるように）。再生すると `ChargeGaugeView` が ON にして、透明から出す。見た目を確かめるときは Crack を ON にする。
  - ひび割れの画像 `UI/Textures/UI_shield_crack.png` は**仮のもの**（スクリプトで作った白い線＋暗い縁、512px）。デザイナーさんの画像ができたら、Crack の Image の Sprite を差し替えるだけでよい。
- **光（2026-12-12、ユーザーの希望：ほかの UI に合わせて光らせる・にじませる）**：HUD 専用カメラは HDR・Bloom を使わない（RT も 8bit）ので、`UIRingGauge.shader` の中で描く。
  - にじみ（`Glow Strength`・`Glow Width`）：色が付いた部分（弧）からの距離で、ゲージの色の光を広げる（exp で弱まる）。リングの下に敷く。
  - 芯（`Core Brightness`）：色が付いた部分の、太さの真ん中ほど白に近づける。
  - 頂点データに空きがないので、値はマテリアルで渡す。`RingGaugeGraphic.GetModifiedMaterial` がゲージごとにマテリアルを複製して値を入れる（HideAndDontSave。共有の `UIRingGauge.mat` は変えない）。両方 0 なら複製しない。
  - BoostHUD の初期値：Glow Strength 0.8・Glow Width 0.05・Core Brightness 0.35。目印の線は光らせていない。
- **シェーダーのデータの詰め方**（`UIRingGauge.shader`）：目印の位置・太さは TEXCOORD0.zw、はみ出しは TEXCOORD1.w、色は TEXCOORD2.w（RGB を 8bit ずつ1つの数に詰める）。
  - **法線（normal）・接線（tangent）は、UI を回すと Canvas が一緒に回してしまう**ので、色などを入れるのには向かない。今、色が付く前の部分の色（Empty Color）を TANGENT で渡しているので、HUD を中央に向けて回すと、その色が少しずれているかもしれない（未確認。ずれていたら UV に移す）。

## 慣性のずれ（2026-12-12）
- **ユーザーの希望**：一番奥の円はその場に固定し、手前の円ほど順に大きくずれる。一番手前のリングが一番大きくずれる。左右の動きに対して少し遅れてずれる。画面の揺れでも同じように動く。
- **決めたこと（ユーザーに確認済み）**：
  - 一番手前の面＝ UI_ring・ゲージ・アイコン（付けた先の UI のほかの子すべて）をまとめて、一番大きくずらす。
  - 向き：動きと逆へ置いていかれる（慣性）。止まると、ばねで少し行き過ぎてから戻る。
  - 上下にも反応させる（`Vertical Scale` で弱められる）。
- **作り**（`HudRingStack` の「慣性のずれ」。再生中だけ。編集中は止まった姿）：
  - 入力は**メインカメラ自体の動き**（1フレームの位置の変化をカメラから見た横・縦の速さ m/秒にしたもの＋向きの変わる速さ 度/秒）。移動も画面の揺れ（CameraShakeEffect → CameraController がカメラを動かす）もこれで拾える。川俣さんのファイルは触らない。1フレームで 30m 以上動いたら、ワープとみなして無視。
  - 目標のずれ ＝ −（横の速さ × `Move Gain` ＋ 向きの速さ × `Turn Gain`）。縦は × `Vertical Scale`。`Max Offset`（px）に近づくほど伸びにくくする（tanh）。
  - ばねで目標を追う（`Spring Frequency` 往復/秒、`Spring Damping` 1で行き過ぎない）。これが「少し遅れる」になる。
  - 割合：円は 1 −（奥行き ÷ 一番奥の奥行き）を `Depth Curve` 乗（Arc_Outer 0・Dash_Mid 0.33・Line_Thin 0.61・Ticks_Inner 0.83）、手前の面は 1。
  - ずれは画面上の向き（Canvas の x・y）で決めてから、それぞれの親の向き・左右反転を打ち消して面に沿った位置にする（ShieldHUD も同じ向きにずれる）。位置の x・y だけを変える（z は HudRingLayer の奥行き）。OFF・保存の前に元に戻す。
  - 初期値：Move Gain 0.8・Turn Gain 0.15・Vertical Scale 0.6・Max Offset 30・Spring Frequency 2.5・Spring Damping 0.45・Depth Curve 1。

## シールド発動の表示（2026-12-12）
- **ユーザーの希望**：シールドを発動していることを分かりやすくする。ユーザーが RaceHUD の直下に `SieldTex`（画像 `UI/Textures/SieldTex.png`、1920×1080）を置いた（今は `HelmetHUD_Test` のシーンで足したオブジェクト。HelmetHUD.prefab には入っていない）。通常時は z = -600、発動したら z = 0 へ 0.05 秒で動かす。
- `Scripts/HudShieldActiveDepth.cs`：付けた UI の z を、シールド発動中（`ShieldController.IsActive`）は `Active Z`、それ以外は `Hidden Z` へ動かす（入り `Enter Duration`・戻り `Exit Duration`、どちらも 0.05 秒。ease-out）。シールドは空ならプレイヤーのものを探す。再生中だけ。
- 見え方：HUD 専用カメラの透視で、z = -600 は約 1.4 倍に大きく見え、縁が画面の外に出る。z = 0 で画面にぴったり収まる。
- 置き場所は相談中：HelmetHUD.prefab の RaceHUD の下に入れれば、ほかのシーンでも使える（シーンの SieldTex を Prefab に Apply する）。

## 前方の敵の表示（照準。2026-12-15）
- **ユーザーの希望**：ジャマー弾が飛んでいく敵をロックオンしつつ、前方の敵の位置を見せる。後ろの敵は出さない。離れすぎたら消す。照準は四角。
- **決めたこと（ユーザーに確認済み。すべておすすめの案）**：
  - 狙う相手は弾と同じ決め方。`JammerLauncher`（川俣さんのファイル）に読むだけの `PeekRacerTarget`・`PeekRingTarget` を足した（中身は private の `FindRacerTarget`・`FindRingTarget` を呼ぶだけ。ユーザーが承認・川俣さんの許可済み）。
  - 狙う相手が前にいて画面の外なら、画面の端に三角と距離を出す。
  - リングを狙う弾（RingSwap）を選んでいるときは、照準を狙う加速リングに出す（文字は RING）。敵には小さい印だけ。
  - Max Distance 150m（120m から薄くする）。
- **見た目**：
  - ロックオン：四隅のカギ括弧（3px）・内側の細い四角（1px、半透明、呼吸）・四辺の短い線・真ん中の点・左上に LOCK・右下に距離。オレンジ。大きさは下の「大きさと位置」。
  - 動き：ロックしたとき 2倍・45度から 0.2秒で縮んで決まり、一度白く光る。相手が変わったら 0.15秒で滑って移り、移った先でロックの動き。弾を構えている間（`IsFirePending`）は赤で 1秒に6回点滅、四隅が 0.85倍に寄る。いなくなったら広がりながら 0.15秒で消える。
  - **大きさと位置（2026-12-15、ユーザーの希望：近いときは敵を囲うほど大きく・位置をもう少し上に）**：
    - 照準の1辺は、`World Size`（3.5m）の物がその奥行きで画面に見える大きさ（メインカメラの画角から計算）。`Min Size` 48px～`Max Size` 320px に収める。線の太さ・文字の大きさは変えない。相手が変わったときは、大きさも滑って変わる。
    - 狙う点は、敵の原点（足もと）から敵の上向きに `Aim Height`（2m）上げた点（Player.prefab の本体のコライダーの中心が約 2.1m 上のため）。ほかの敵の印も同じ。リングには使わない。
    - ほかの敵の印は今までどおり（28px、20m～150m で 1～0.6 倍）。
  - ほかの前方の敵：四隅のカギ括弧だけ（28px・2px・水色 60%）。画面の中にいるときだけ。
- **作り**（`Scripts/`）：
  - `HudTargetTracker`：RaceHUD の一番最初の子 `HudTargets`（画面いっぱい）に付ける。敵は `RaceManager.Racers`、自分は `PlayerData`、弾は `RacerManagerBase.JammerLauncher`。メインカメラの Viewport の位置を、そのまま Canvas の中の位置にする（中央が 0）。レース中（Racing）・自分がゴールしていないときだけ。見た目の値はすべてここの Inspector（Lock On・Others）。
  - `HudLockOnReticle`：ロックオンの照準と端の三角。部品は再生中に作る（編集中は何も出ない）。
  - `HudSquareReticle`：四角い部品を描く Graphic（カギ括弧・枠・四辺の線・点・三角）。標準の UI シェーダー。線の下に薄いにじみを敷く。
  - 慣性のずれ・中央を向く傾きはかけない。壁越しでも出す。
- **Prefab への入れ方**：`Tools/HelmetHUD/HelmetHUD に前方の敵の表示を足す`（今の HelmetHUD.prefab を作り直さずに足す）。`HelmetHUD の Prefab を作る` でも入る。

## 起動アニメ（2026-12-17）
- **ユーザーの希望**：シーン遷移の後、三人称から一人称へ移る直前に一瞬暗くなり、一人称になったら明るくなって、HUD の起動アニメが始まる。
- **決めたこと（ユーザーに確認済み）**：
  - 暗くなる・明るくなるのは、川俣さんのスタート演出（`RaceIntro_Rear` / `RearViewRaceIntro`）の**今のまばたきをそのまま使う**（0.1秒で閉じる → 閉じきった瞬間に Main カメラ（一人称）へ切り替え → 0.18秒で開く → 0.5秒後にカウントダウン）。川俣さんのファイルは変えない。
  - 三人称の演出中は HUD を**隠す**。
  - 起動アニメは「電源が入る（横の光の線）」「ちらつき・ノイズ」「円・ゲージが順に立ち上がる」「起動の文字」の4つ全部。
- **始めるきっかけ**（`HelmetHudBoot`。再生中だけ）：
  - 演出には「一人称になった」イベントがないので、**一人称のカメラ（MainCamera のタグ）が OFF → ON になった瞬間**を見張る。スキップしても ON になるので同じ。`Start Delay` 0.05 秒後に始める。
  - `RaceManager.State` が Ready でなくなったら（演出が失敗した・ないときのカウントダウン）、すぐ始める。
  - 演出がないシーン（`RaceManager.Intro` が空）では、画面トランジション（`ScreenTransition.FindBeforeReveal()`）が明けてから `No Intro Delay` 0.3 秒後。RaceManager がなければすぐ。
  - 確認用：コンポーネントの右クリック「起動アニメを再生」で、再生中いつでも最初から。
- **流れ**（起動の始めからの秒数。全体で約 1.9 秒。カウントダウンの「3」は約 0.7 秒で出る）：
  1. 電源（合成シェーダー `_BootOpen`・`_BootLineWidth`・`_BootLine`）：光の線が真ん中から横へ伸びる 0.12 秒 → 上下に開く 0.22 秒 → 線が消える 0.3 秒。
  2. ちらつき（`_BootAlpha`・`_BootGlitch`・`_BootScan`）：明滅 0.8 秒（24回/秒で、ときどき暗く。だんだん減る）、帯のずれ＋色ずれ 0.6 秒、横縞 1 秒。
  3. 円：組ごとに**奥（Depth が大きい）から順に** 0.2 秒から 0.08 秒おき。1枚 0.45 秒で、点いたり消えたり（`FlickerIn`）しながら 1.3 倍から縮み、ふだんの回転に 240 度を足して速く回ってから落ち着く。一番手前の円の次に、手前の面（UI_ring・ゲージ・アイコン。CanvasGroup を借りる）が 0.3 秒で出る。ゲージは 0.6 秒から 0.5 秒で 0 → 今の量。
  4. 文字 `SYSTEM ONLINE`：0.35 秒から 1文字 0.035 秒おき、でたらめな文字から 0.12 秒で決まる。0.7 秒残し、0.3 秒でちらつきながら消える。位置は (0, -240)（カウントダウンの数字と重ならないように）。RaceHUD の Canvas の最後の子に再生中に作る（HUD と一緒に RT に入る）。
- **作り**：
  - `HelmetHudComposite.shader` に `_Boot～` を足した。初期値（Open 1・Line Width 1・Line 0・Alpha 1・Glitch 0・Scan 0）なら今までと同じ見た目。
  - `HelmetHudRig` に `CompositeMaterial`（つないでいないときは null）と `Targets` を足した。
  - `HudRingLayer` に `SpinSpeed`・`BootAlpha`・`BootSpinOffset`（再生中だけ効く）を足した。
  - ゲージ：`ChargeGaugeView` が毎フレーム入れた量に掛ける（`DefaultExecutionOrder(1000)` で後に動く）。入れていないフレームは前の量を使う（掛け算が積み重ならないように）。
  - HelmetHudRig が OFF（RT を使っていない）ときは、1・2 の代わりに RaceHUD の CanvasGroup の濃さだけ変える。
  - 終わったら、足した CanvasGroup を消し、円の大きさ・ゲージ・合成シェーダーの値を元に戻す。
- **カウントダウンまで隠す仕組みを削除（2026-12-17、ユーザーの希望）**：`UI/Scripts/ShowAfterRaceStart.cs`（GO まで CanvasGroup の alpha を 0 にする）を消し、BoostHUD・ShieldHUD・UnderlineUI の Prefab と、それを付けていたメニュー（`ChargeGaugeSceneSetup`・`UnderlineSceneSetup`）から外した。CanvasGroup は残してある（alpha 1）。これで起動アニメの後、カウントダウン中もブースト・シールド・下線が出る。RaceHUD を使うすべてのシーンが同じになる。`RankImageView` の「GO まで順位を出さない」は残してある。
- **Prefab への入れ方**：`Tools/HelmetHUD/HelmetHUD に起動アニメを足す（ミニマップ・残弾表示も）`（作り直さずに、ないもの〈HelmetHudBoot・HudPartBoot〉だけ一番上に足す）。`HelmetHUD の Prefab を作る` でも入る。
- **ミニマップ・残弾表示（2026-12-17、ユーザーの希望）**：`HudPartBoot`。
  - **決めたこと（ユーザーに確認済み）**：HUD 本体と一緒に起動する（カウントダウンから出す）。アニメは「点滅しながら出る」「大きさ・位置」「文字」「横縞・色ずれ」の全部。
  - **他の人のファイルの変更（ユーザーの承認済み。お二人への連絡はユーザーが行う）**：どちらも「スタートのカウントダウン中も表示する」ようにした。再開のカウントダウン（ポーズからの復帰）は `State` が同じ Countdown なので、`IsResumeCountdownRunning` で分けて、今までどおりにした。
    - 川俣さん `AT_Kawamata/UI/Scripts/JammerAmmoView.cs` の `GetLauncher`。
    - 村山さん `AT_Murayama/Minimap/Scripts/CourseMinimapController.cs` の `ShouldShowInCurrentRaceState`（と `Hide Outside Racing` の説明文）。
  - 相手は再生中に `FindFirstObjectByType` で探す（0.5 秒ごと）。表示が始まったら（残弾：JammerAmmoView の CanvasGroup の alpha が 1、ミニマップ：`ShouldShowInCurrentRaceState()`）、HUD 本体の `HelmetHudBoot.Elapsed` が `Min Delay After Hud`（0.3 秒）を過ぎていれば始める。それまでは隠す。
  - 点滅：残弾の CanvasGroup は JammerAmmoView が毎フレーム入れるので使わず、その子（Panel・アイコン・数字。アイコンはあとから増える）ごとに CanvasGroup を足す。ミニマップは描いている Canvas（方式A `Minimap_UICanvas`／方式B `Minimap_ModeBOverlayCanvas`）に足す。方式B で `Bypass Post Effects In Mode B` が OFF（メインカメラに直接描く）だと点滅などはかからず、文字だけ出る。GameScene は ON。
  - 動き：残弾は JammerAmmoView の localScale を 1.2 → 1。ミニマップは RawImage の anchoredPosition を画面の端の側へ 40px ずらしてから戻す（村山さんが入れ直したらそれを元にする）。
  - 横縞・色ずれ：起動の始めに、部品を写した入れ物を3つ作る（赤・水色＝色を変えて左右にずらし、がたがた揺らす 0.4 秒／横縞＝`HudPartScan` のマテリアル 0.6 秒）。写しのスクリプトは OFF にするだけ（RequireComponent で消せないものがあるため）。文字（TMP）は横縞にしない。残弾の写しは始めの瞬間の姿で止まっている。ミニマップの写しは同じ RT なので動く。
  - 文字：`WEAPON ONLINE`（残弾の部品の上の端の真ん中 + (0, 16)）、`NAV ONLINE`（ミニマップの真ん中 + (0, 170)）。自分で作る Overlay の Canvas（`HelmetHud_PartBootCanvas`、描画順 125、1920x1080 基準）に出す。方式B のミニマップの真ん中は、`MiniatureScreenOffset` と `GetModeBOverlayRenderFov` から計算した目安なので、ずれていたら `Minimap Text Offset` で合わせる。
  - `HelmetHudBoot` の「起動アニメを再生」で、HudPartBoot も続けて再生し直す。HudPartBoot だけなら「部品の起動アニメを再生」。
- **確かめる場所**：GameScene は HelmetHUD.prefab を使っていて、スタート演出（`RaceIntro_Rear`）も入っているので、GameScene をそのまま再生すればよい（シーンは変えない）。`HelmetHUD_Test` には演出がないので、トランジションの後に起動する。

## ヘルメットの縁（保留。2026-12-12 に作って外した）
- **参考画像（`Reference/`）から拾ったもの**：左右の大きな C の字の弧（半分は画面の外。バイザーの丸みに沿う）、隅から中央へ向かう細い斜めの線、端ほど青っぽく少し暗い色づき（真っ黒ではない）、端の角ばった半透明パネル、上の方位の目盛り・端の小さな文字。
- 一度「色づき（少し暗く＋青い光）」と「左右の大きな弧・隅の斜めの線」を作ったが、ユーザーの希望ですべて外した。理由は聞いていない。再開するときは、方向をユーザーと相談し直す。

## 共有ファイルの変更（2026-12-10、ユーザーの承認済み）
- `ProjectSettings/TagManager.asset`：Layer 31 に `HelmetHUD` を追加。
- `Assets/Settings/PC_RPAsset.asset`：Renderer List の Index 1 に `HelmetHud_Renderer` を追加（既定は Index 0 の PC_Renderer のまま）。Mobile_RPAsset には足していない（今は PC の品質だけ使っている）。

## 確認用シーンについて
- `HelmetHUD_Test.unity` は GameScene のコピー。RaceHUD を HelmetHUD.prefab に置き換える（上のメニュー）。GameScene が更新されたら、コピーし直してメニューで置き換える。
- 今の対象は RaceHUD（BoostHUD・ShieldHUD・RankImageUI・UnderlineUI）だけ。ほかの UI（ミニマップ・ポーズのホログラム（村山さん）、Countdown／RearRadar の Canvas）は、配置の相談のときに決める。村山さんの UI は実行時に自分で Canvas を作る。

## コンパイル確認（Unity を使わない）
Git Bash で、リポジトリのどこからでも実行できる。`<scratchpad>` は一時フォルダに置き換える。
TextMeshPro・ほかのメンバーのクラス（RaceManager など）を使うので、`Library/ScriptAssemblies` の DLL をすべて参照する（2026-12-17 に直した）。Assembly-CSharp.dll にも同じ名前のクラス（前にコンパイルしたもの）があるので、警告 0436 は消しておく。エディタのスクリプトも確かめるときは、`Editor/*.cs` を足し、`case` の除外を `Assembly-CSharp-Editor*)` にする。
```bash
P=$(git rev-parse --show-toplevel); cd "$P"
V=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '\r'); U="/c/Program Files/Unity/Hub/Editor/$V/Editor/Data"
REFS=(); for d in "$U"/Managed/UnityEngine/*.dll Library/ScriptAssemblies/*.dll; do b=$(basename "$d"); case "$b" in *Editor*) continue;; esac; REFS+=("-r:$d"); done
"$U/NetCoreRuntime/dotnet.exe" "$U/DotNetSdkRoslyn/csc.dll" -nologo -langversion:9 -target:library -nostdlib -nowarn:1701,1702,0649,0436 -out:"<scratchpad>/helmet.dll" -r:"$U/NetStandard/ref/2.1.0/netstandard.dll" "${REFS[@]}" Assets/Deverop/AT_Miyata/HelmetHUD/Scripts/*.cs && echo OK
```
- シェーダーは Unity を開かないと確かめられない。新しいファイルは CRLF にそろえる（`sed -i 's/\r$//; s/$/\r/' ファイル`。Git Bash の `sed -i` は CRLF を消すので、編集のたびにかけ直す）。

## 現状と残っていること
- 2026-12-10：土台（HelmetHudRig・合成シェーダー・HUD 用 Renderer・確認用シーン）を作成。C# のコンパイルは確認済み。
- 2026-12-10：ユーザーが Unity で確認し「問題なし」（見た目が変わらない・エフェクトがかからない・ポーズメニューが手前・大きさを変えても崩れない）。
- 確かめること：
  - ON/OFF で RaceHUD の見た目（色・半透明・リングの縁・文字）が変わらないこと
  - ブーストの集中線・ノイズなどが HUD にかからないこと
  - ポーズメニューが HUD より手前に出ること
  - 画面の大きさを変えても崩れないこと
- 2026-12-10：円の飾り（HudRingLayer・HudRingStack・HelmetHudRingMount・HudRings_Charge）を作成。
- 2026-12-10：ユーザーの希望で「1本の軸を持つ立体が、こちらを向く」形に作り直した（円ごとの傾きを削除し、軸の向きを HudRingStack に移した）。C# のコンパイルは確認済み。Unity での確認はまだ。
- 2026-12-10：ここでセッション終了。
- 2026-12-12：ユーザーの確認で「いい感じ」。ただし「自分の方向」は画面中央のことなので、ブースト・シールドが画面中央の奥の点を向くように変えた（`Center Focus` を追加、Prefab の Facing 1・Tilt Offset 0 に）。C# のコンパイルは確認済み。ユーザーが Unity で確認し「問題なし」。
- 2026-12-12：ユーザーの希望で、編集中も中央を向く姿が見えるように、すべてを HelmetHUD.prefab に入れる形に作り直した（HelmetHudRig・HudRingStack を `[ExecuteAlways]` に、HelmetHudSaveGuard・HelmetHudPrefabBuilder を追加、HelmetHudRingMount を削除）。C# のコンパイル（実行時・エディタ）は確認済み。ユーザーが Unity で確認し「エディタ上でしっかり見えた」。

- 2026-12-12：ブースト（270 度のゲージ・使えるところの線・緑／黄／赤）とシールド（壊れたらアイコンを薄くしてひび割れ）を作った（上の「ブースト・シールドの見た目」）。C# のコンパイルは確認済み。シェーダー・Prefab は Unity での確認はまだ。

- 2026-12-12：ユーザーが光を自分で調整して「これで大丈夫」。慣性のずれ（上の「慣性のずれ」）を作った。C# のコンパイルは確認済み。Unity での確認はまだ。

- 2026-12-12：ユーザーが慣性のずれを確認し「いい感じ」。シールド発動の表示（HudShieldActiveDepth）を作った。C# のコンパイルは確認済み。ユーザーが Unity で確認し「これで大丈夫」。

- 2026-12-12：ヘルメットの縁（段階1：縁の色づき〈ビネット＋青い光、合成シェーダー〉、段階2：バイザーの縁の線〈専用 Canvas に画面より大きな円を5枚＋隅の斜めの線〉）を作ったが、ユーザーの希望で**すべて外した**（コード・HelmetHUD.prefab の HelmetHud_Visor とも）。参考画像から拾った要素は「ヘルメットの縁（保留）」に残した。

- 2026-12-15：前方の敵の表示（上の「前方の敵の表示」）を作った。`JammerLauncher.cs` に読むだけのメソッドを2つ足した。C#（実行時・エディタ）のコンパイルは確認済み。Unity での確認はまだ。
  - 確かめること：メニューで足す → 再生して CPU を追う。照準が弾の狙う相手に出るか、相手が変わったときの動き、Q で構えたとき赤く点滅するか、カーブで画面の外のとき端の三角が出るか、後ろ・150m より遠い敵が出ないか、RingSwap を選んだときリングに出るか、HelmetHudRig を OFF にしても位置が合うか。
  - オンライン対戦で相手が `RaceManager.Racers` に入っているかは未確認。
- 2026-12-15：ユーザーの希望で、照準の大きさを敵を囲う大きさ（World Size 3.5m を画面に写した大きさ）に、位置を敵の上向きに 2m 上げた点に変えた。ユーザーが Unity で確認し「良い感じ」。
- 2026-12-17：起動アニメ（上の「起動アニメ」）を作った。C#（実行時・エディタ）のコンパイルは確認済み。シェーダー・Unity での確認はまだ。
  - 確かめること：メニュー `Tools/HelmetHUD/HelmetHUD に起動アニメを足す` → GameScene を再生。三人称の間 HUD が出ないか、まばたきが開くのに合わせて光の線 → 開く → ちらつき → 円が奥から順に回りながら出る → 手前の面・ゲージ → 文字、の順になるか。Space でスキップしても起動するか。終わった後、円の回転・ゲージ・シールドのひび割れがふだんどおりか。HelmetHudRig を OFF にしても起動するか（濃さだけ）。
  - 合成シェーダーは Unity でまだコンパイルしていない。
- 2026-12-17：`ShowAfterRaceStart` を削除した（上の「起動アニメ」）。ミニマップ・残弾表示の起動アニメ（HudPartBoot）を作り、JammerAmmoView・CourseMinimapController をカウントダウンから出すように変えた（承認済み）。C#（実行時・エディタ、変えた2つのファイルも）のコンパイルは確認済み。`HudPartScan.shader`・Unity での確認はまだ。
  - 確かめること：メニューで足す → GameScene を再生。カウントダウンの始めに、残弾・ミニマップが点滅・赤と水色のずれ・横縞を伴って出るか、残弾が縮んで決まるか、ミニマップが横から戻るか、WEAPON ONLINE・NAV ONLINE の位置（特にミニマップ）、ポーズから戻るカウントダウンで今までどおりか、終わった後に残弾のアイコンの回転などが普段どおりか。
- 2026-12-17：ユーザーが Unity で確認し、HUD 本体・ミニマップ・残弾表示の起動アニメが動いた。
  - 最初は HudPartBoot が Prefab に入っておらず、残弾・ミニマップはパッと出るだけだった（前の「起動アニメを足す」メニューは HelmetHudBoot だけを足すものだったため）。メニュー `HelmetHUD に起動アニメを足す（ミニマップ・残弾表示も）` を実行して直った。**スクリプトを足したら、Prefab に入っているかを確かめる**。

### 引き継ぎ（2026-12-12 時点）
- **Unity でやること（次にユーザーに確認してもらう）**
  1. `Tools/HelmetHUD/HelmetHUD の Prefab を作る` → `Prefabs/HelmetHUD.prefab` ができる。
  2. `HelmetHUD_Test.unity` を開いて `Tools/HelmetHUD/開いているシーンの RaceHUD を HelmetHUD に置き換える` → シーンを保存。
  3. 再生せずに Game ビューで、ブースト・シールドと円が中央を向いているか。`HudRingStack` の Center Focus などを変えるとすぐ反映されるか。
  4. シーンを保存しても、HelmetHUD のインスタンスに変更（青い線・太字）が付かないか。RaceHUD の Canvas が Overlay のまま保存されるか。
  5. 再生して、前と同じ見た目・動き（回転・揺れ・ブーストの集中線が HUD にかからない）か。止めた後も崩れないか。
  6. HelmetHudRig を OFF にすると今までの表示になるか。
- **心配な点**：再生の開始・終了をまたいだときの状態（「つないだまま」を元とみなす処理を入れた）。Prefab モードで HelmetHUD.prefab を開いたときの見え方。

### 引き継ぎ（2026-12-10 時点）
- **できているもの（すべて未コミット。コミットはユーザーが行う）**
  - `AT_Miyata/HelmetHUD/` 一式（Scripts 4つ・Shaders 2つ・Rendering・Materials・Prefabs・Scenes・このメモ）
  - 既存ファイルの変更：`ProjectSettings/TagManager.asset`（Layer 31）、`Assets/Settings/PC_RPAsset.asset`（Renderer List）、`AT_Miyata/UI/Shaders/UIRingGauge.shader`（アルファのブレンドだけ。上の「HelmetHudRig の仕組み」を参照）
- **Unity で確認済み**：RT 方式の土台（HelmetHudRig）。
- **Unity で未確認（次のセッションの最初にやること）**：円の飾りの「1本の軸を持つ立体が、こちらを向く」形。ユーザーに次を見てもらい、感想を聞いて調整する。
  - 円が `UI_ring`・ゲージ・アイコンより奥に描かれているか。BoostHUD・ShieldHUD ごとこちらを向いているか。ShieldHUD が左右対称か。
  - `HudRings_Charge` の `Gyro Strength`（0／1）・`Depth Scale`（0）・`Facing`（0）を切り替えて、効果の違いが分かるか。
  - 立体感が弱ければ：円の `Depth` を増やす、HelmetHudRig の `Field Of View` を広げる、`Tilt Offset` を大きくする。
  - `HelmetHudRig` を OFF にしても崩れないか（Overlay では画面と平行を基準にする）。
- **シェーダーの心配な点**（Unity でエラーが出たらここを見る）：`HudRingLayer.shader` は Unity でまだ一度もコンパイルしていない。
- **このあと相談すること（ユーザーと決める。順番も相談）**
  - 配置：ミニマップ・ポーズのホログラム（村山さん。実行時に自分で Canvas を作る）・Countdown／RearRadar をどうするか、RT に入れるか。ユーザーは「配置方法は後で相談」と言っている。参考画像の配置を完全に再現するつもりはない。
  - 円の飾りを ほかの UI（RankImageUI など）にも付けるか。
  - 候補の表現：色の状態（ふだん水色・注意オレンジ・ダメージ赤）、HUD 全体の加工（合成シェーダーに足す：グリッチ・ちらつき・歪みなど）、ヘルメットの縁（画面の端の曲線・ビネット）、照準の左右の表示（速度・残り距離）、上のバナー（後ろからの接近）。
  - GameScene への組み込み（シーンの変更なので承認が要る）。円を BoostHUD・ShieldHUD の Prefab に直接入れるか、今のように HelmetHudRingMount で付けるかも決める。
