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
Scripts/HelmetHudRig.cs                 土台。シーンに1つ
Shaders/HelmetHudComposite.shader       RT を画面に重ねる（HelmetHud/Composite）。HUD 全体の加工はここに足す
Rendering/HelmetHud_Renderer.asset      HUD カメラ用の Renderer（Feature なし、Forward）
Scenes/HelmetHUD_Test.unity             確認用。MainScenes/GameScene のコピー（2026-12-10）に HelmetHudRig・HelmetHudRingMount を置いたもの
Scripts/HudRingLayer.cs                 円の飾り1枚（uGUI の Graphic）
Scripts/HudRingStack.cs                 円の組の入れ物。全体の傾き・奥行き・速さの倍率
Scripts/HelmetHudRingMount.cs           円の組を、再生中だけ UI の子に付ける
Shaders/HudRingLayer.shader             円を描く（HelmetHud/RingLayer）
Materials/HudRingLayer.mat              上のシェーダーのマテリアル（HudRingLayer の Material 欄に入れる）
Prefabs/HudRings_Charge.prefab          BoostHUD・ShieldHUD 用の円の組（4枚）
```

## HelmetHudRig の仕組み
- OnEnable で、子に `HelmetHud_Camera`（HUD 専用カメラ）、`HelmetHud_Composite`（Overlay の Canvas ＋ RawImage）、RT（画面と同じ大きさ）を作る。OnDisable ですべて消し、Canvas の設定と Layer を元に戻す。**コンポーネントの ON/OFF で、今までの表示と見比べられる。**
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
- `HelmetHudRingMount`：Start で、指定した UI の一番最初の子に Prefab を付ける（その UI の Layer にそろえる。HelmetHudRig が OnEnable で Layer を変えた後に付けるため Start で行う）。`Mirror` で左右を反転する（ShieldHUD 用）。OFF で外す。BoostHUD・ShieldHUD の Prefab は変えていない。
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

## 共有ファイルの変更（2026-12-10、ユーザーの承認済み）
- `ProjectSettings/TagManager.asset`：Layer 31 に `HelmetHUD` を追加。
- `Assets/Settings/PC_RPAsset.asset`：Renderer List の Index 1 に `HelmetHud_Renderer` を追加（既定は Index 0 の PC_Renderer のまま）。Mobile_RPAsset には足していない（今は PC の品質だけ使っている）。

## 確認用シーンについて
- `HelmetHUD_Test.unity` は GameScene のコピー。シーン末尾に `HelmetHudRig`（Targets に RaceHUD の Canvas）を足しただけ。GameScene が更新されたら、必要に応じてコピーし直す。
- 今の対象は RaceHUD（BoostHUD・ShieldHUD・RankImageUI・UnderlineUI）だけ。ほかの UI（ミニマップ・ポーズのホログラム（村山さん）、Countdown／RearRadar の Canvas）は、配置の相談のときに決める。村山さんの UI は実行時に自分で Canvas を作る。

## コンパイル確認（Unity を使わない）
Git Bash で、リポジトリのどこからでも実行できる。`<scratchpad>` は一時フォルダに置き換える。
```bash
P=$(git rev-parse --show-toplevel); cd "$P"
V=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '\r'); U="/c/Program Files/Unity/Hub/Editor/$V/Editor/Data"
REFS=(); for d in "$U"/Managed/UnityEngine/*.dll Library/ScriptAssemblies/UnityEngine.UI.dll Library/ScriptAssemblies/Unity.RenderPipelines.Core.Runtime.dll Library/ScriptAssemblies/Unity.RenderPipelines.Universal.Runtime.dll; do REFS+=("-r:$d"); done
"$U/NetCoreRuntime/dotnet.exe" "$U/DotNetSdkRoslyn/csc.dll" -nologo -langversion:9 -target:library -nostdlib -nowarn:1701,1702,0649 -out:"<scratchpad>/helmet.dll" -r:"$U/NetStandard/ref/2.1.0/netstandard.dll" "${REFS[@]}" Assets/Deverop/AT_Miyata/HelmetHUD/Scripts/*.cs && echo OK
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
- 2026-12-12：ユーザーの確認で「いい感じ」。ただし「自分の方向」は画面中央のことなので、ブースト・シールドが画面中央の奥の点を向くように変えた（`Center Focus` を追加、Prefab の Facing 1・Tilt Offset 0 に）。C# のコンパイルは確認済み。Unity での確認はまだ。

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
