# ヘルメットHUD（アイアンマン風の1人称視界）

1人称視点を「ヘルメットの中から見ている」ようにする演出をまとめるフォルダ。ユーザーは一覧の表現を「基本全部」入れたい。

## 再開するとき（まずここを読む）
1. 下の「現状と残っていること」の **引き継ぎ** を読む。
2. 進め方（ユーザーと決めた流れ）：
   1. 次の表現について、**実装する前に**関係する既存の仕組みを調べ、方法の案（候補が複数あれば比較とおすすめ）・初期値・確かめ方を見せて、確認をもらう。
   2. OK が出たら作る → C# のコンパイル確認（下の「コンパイル確認」）→ 置き方・確かめ方・調整の目安を伝える。
   3. ユーザーが Unity（UITest シーン）で確認して「次へ」と言ったら、一覧の状態を「完了」にして次の表現へ。
3. ブランチ作成・コミットはユーザーが自分で行う。こちらから git の操作はしない。

## 決まりごと
- 新しいファイルはこのフォルダ（`AT_Miyata/HelmetHUD/`）に作る。シーン・他メンバーのファイルを変えるときは、先に変更内容を見せて承認をもらう。
- コードは周りに合わせる：日本語コメント・Tooltip/Header、`_field`、タブ、波括弧は同じ行、namespace なし、CRLF・UTF-8。
- どの表現も「空の GameObject に付けるだけで動く」「再生中に Inspector で値を変えるとすぐ反映」「確認用に 0 で消せる値を持つ」形にそろえている。
- 確認用のシーン：`AT_Miyata/Scenes/GameScene_UITest.unity`（ユーザーが作った。GameScene と同じく RaceHUD が入っている）。
- 既にある関連する仕組み（重ならないよう注意する）
  - `Assets/Settings/GameScene_Volume.asset` の Vignette（強さ 0.2）。ヘルメットの縁取りと二重になるので、必要なら弱める（共有のアセットなので要相談）。
  - 色収差：`AT_Takahashi/NoiseEffect`（Full Screen Pass）。
  - 加速リングのビネット：`AT_Murayama/SpeedRingPostProcess`。
  - ブースト・飛行の集中線（AT_Kawamata 側）。
  - HUD の Canvas は Screen Space - Overlay、描画順 0。PauseMenu は 200、カメラ警告は 1000。

## 追加する表現の一覧と進み具合
| # | 表現 | 状態 |
|---|---|---|
| 1 | ビネット＋ヘルメットの縁取り＋縁の光 | 完了（2026-12-08 確認） |
| 2 | レンズ歪み | 完了（2026-12-08） |
| 3 | 色収差（画面の縁で常に少し） | 完了（2026-12-08） |
| 4 | バイザーの映り込み・汚れ | 完了（2026-12-08） |
| 5 | UI の遅れ追従 | 完了（2026-12-08） |
| 6 | UI の揺れ・慣性（加速・被弾） | 完了（2026-12-08 確認） |
| 7 | バイザーの内側に映る曲面 UI（案D） | 作成済み・修正が必要（内容は未聴取） |
| 8 | 視差（多層 UI） | 未着手 |
| 9 | 機体の傾きに合わせて UI を傾ける | 未着手 |
| 10 | 起動アニメーション | 未着手 |
| 11 | ロックオン表示 | 未着手 |
| 12 | スキャンライン・グリッチ | 未着手 |
| 13 | ホログラムの発光・ちらつき | 未着手 |
| 14 | 画面外の方向インジケーター | 未着手 |
| 15 | ダメージ時の赤い縁 | 未着手 |
| 16 | ブースト時の視界の狭まり | 未着手 |
| 17 | 警告表示 | 未着手 |
| 18 | シールド展開時の膜 | 未着手 |
| 19 | 効果音（呼吸・機械音） | 未着手 |
| 20 | ブースト・シールドの HUD に立体感を出す（素材は変えず、コードやシェーダーで） | 予定（2026-12-08 にユーザーが希望） |

## 1. ビネット＋ヘルメットの縁取り（`HelmetVisorOverlay`）
- ファイル：`Scripts/HelmetVisorOverlay.cs`、`Shaders/HelmetVisorOverlay.shader`
- 仕組み：起動時に専用の Canvas（Screen Space - Overlay、描画順 -100）を子に作り、画面全体の RawImage に専用シェーダーで「楕円のビネット」「角の丸いのぞき窓の外側のフレーム」「のぞき窓の縁の細い光」を描く。HUD より奥なので HUD は暗くならない。画面そのものは読まないので軽い。
- 使い方：GameScene に空の GameObject を作り、`HelmetVisorOverlay` を付ける（シェーダーは追加したときに自動で入る）。
- 後の表現（ダメージの赤い縁、ブースト時の狭まりなど）では、このコンポーネントに外から値を足す口を作る予定。

## 2. レンズ歪み（`HelmetLensDistortion`）
- ファイル：`Scripts/HelmetLensDistortion.cs`
- 仕組み：URP 標準の Lens Distortion を使う。共有の Volume アセットは変えず、起動時に専用の Global Volume と実行時だけのプロファイルを子に作る。カメラの Post Processing が OFF なら警告ログを出す。
- HUD（Overlay の Canvas）はポストエフェクトの後に描かれるので歪まない。HUD も歪ませたいときは #7（ワールド空間の曲面 UI）で扱う。
- 歪む向きは Intensity の符号で変わる。初期値 0.2 は見て決める。

## 3. 色収差（`HelmetChromaticAberration`）
- ファイル：`Scripts/HelmetChromaticAberration.cs`
- 仕組み：URP 標準の Chromatic Aberration を、#2 と同じく専用の Volume でかける（2026-12-08 にユーザーと相談して決めた。案A）。
- 高橋さんの `ChromaticAberrationEffect` は Play/Stop の一時的な演出で、共通のシェーダー値を 0 に戻すため、常にかける用途には使えない。別物にしたので、スタン時は両方が重なる。
- `AddIntensity(量)` を毎フレーム呼ぶと、そのフレームだけ強さを上乗せできる（#16 ブーストなどで使う予定）。`DefaultExecutionOrder(1000)` で他より後に反映する。
- URP 標準は強さしか調整できない。中心で抑える量などを細かく変えたくなったら、自前の Full Screen Pass（`PC_Renderer` の変更が要る。案B）に切り替える。

## 4. バイザーの映り込み・汚れ（`HelmetVisorReflection`）
- ファイル：`Scripts/HelmetVisorReflection.cs`、`Shaders/HelmetVisorReflection.shader`
- 仕組み：#1 と同じく専用の Canvas（描画順 -90。#1 より手前、HUD より奥）に、上の方の色味・汚れ（ノイズ、中心は避ける）・光の筋2本を描く。覆う色と加算の光を1枚で描くため、乗算済みアルファ（Blend One OneMinusSrcAlpha）で出力する。
- 光の筋：カメラの向きを遅れて追う向きと今の向きの差でずらす（右を向くと筋は左へずれ、ゆっくり戻る）。汚れはヘルメットに付いている想定なので動かない。
- 汚れの画像（`Smudge Texture`）を指定すると、ノイズの代わりに使う。AD のメンバーに作ってもらえたら差し替える。
- 前が見えにくくならないよう、初期値はかなり控えめ。

## 5. UI の遅れ追従（`HelmetHudLag`）
- ファイル：`Scripts/HelmetHudLag.cs`
- 調べたこと：メインの HUD は `AT_Miyata/UI/Prefabs/RaceHUD.prefab`（Overlay、描画順 0、直下に BoostHUD・ShieldHUD・RankImageUI・UnderlineUI）。シーンには別の Canvas（Countdown・RearRadar）もある。カメラ（AT_Kawamata `CameraController`）は向きがもともとなめらか（0.3秒）で、プレイヤーの上下左右は平行移動なので、向きの変化だけでは HUD がほとんど動かない。
- 仕組み：カメラの向きの遅れ（遅れて追う向きとの差。1度あたり 8）と、カメラから見た上下左右の速さ（1m/秒 あたり 3）を合わせ、上限 60 で切り、SmoothDamp（0.15秒）でならして HUD をずらす。右を向く・右へ動くと HUD は左へ残る。
- HUD の動かし方：対象の Canvas の子を、再生開始時に作る入れ物 `HelmetHudLag_Root`（画面全体）にまとめ、その `anchoredPosition` だけを動かす。Prefab は変えない。再生開始後に Canvas の直下へ足された UI は動かない。
- Canvas ごとの割合（`Amount`）は #8 の視差で使う。#6 の揺れ・#9 の傾きは、このコンポーネントにずれを足す形で入れる予定。
- `DefaultExecutionOrder(1000)` で CameraController の LateUpdate より後に計算する。

## 6. UI の揺れ・慣性（`HelmetHudImpulse`）
- ファイル：`Scripts/HelmetHudImpulse.cs`（新規）、`Scripts/HelmetHudLag.cs`（`AddOffset` / `AddScale` を追加。入れ物の大きさも変えるようにした）
- 出来事：`RacerManagerBase`（AT_Kawamata）の `BoostStarted` `BoostEnded` `StunStarted` `JammerHit` `ShieldBlocked` `BoostHitLanded` `GimmickActivated`（`SpeedRing`（`IsSlowing` で減速リングか）・`Bomb`・`SlowZone`。どれも入った瞬間に1回だけ）と、`PlayerFlightController.WallHit(強さ)` を受け取るだけ。相手のファイルは変えない。
- 動き：ばね（周波数 4、減衰 0.45。押す量を速さとして与える）、揺れ（Perlin ノイズ、0.4秒で2乗で減る。重なったら大きい方）、加速の慣性（カメラの前後の速さの変化 1m/秒² あたり 0.002、上限 ±5%）。出来事ごとの量は Inspector の `Reaction`（Offset・Scale・Shake）。
- 実行順：`HelmetHudImpulse`（990）→ `HelmetHudLag`（1000）。Lag は今フレームに足された分を反映してから 0 に戻す。
- `Time.deltaTime` で進めるので、ヒットストップ中・ポーズ中は止まる。

## 20. ブースト・シールドの立体感（予定）
- ユーザーの希望：BoostHUD・ShieldHUD の見た目を少し変えたい。素材（画像）の差し替えではなく、コードやシェーダーで立体感を持たせる。
- #5 とは別に、後で方法を提案して確認をもらってから作る。

## コンパイル確認（Unity を使わない）
Git Bash で、リポジトリ内のどこからでも実行できる。`<scratchpad>` は一時フォルダに置き換える。`Library/ScriptAssemblies/Assembly-CSharp.dll` は最後に Unity を開いた時点のものなので、他のメンバーの型（PlayerManager など）を新しく使うときは、そこに入っているか注意する（詳しくは `CPU/CPU_DesignNotes.md` の「デバッグ」）。
```bash
P=$(git rev-parse --show-toplevel); cd "$P"
V=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt | tr -d '\r'); U="/c/Program Files/Unity/Hub/Editor/$V/Editor/Data"
REFS=(); for d in "$U"/Managed/UnityEngine/*.dll Library/ScriptAssemblies/UnityEngine.UI.dll Library/ScriptAssemblies/Unity.RenderPipelines.Core.Runtime.dll Library/ScriptAssemblies/Unity.RenderPipelines.Universal.Runtime.dll Library/ScriptAssemblies/Assembly-CSharp.dll; do REFS+=("-r:$d"); done
"$U/NetCoreRuntime/dotnet.exe" "$U/DotNetSdkRoslyn/csc.dll" -nologo -langversion:9 -target:library -nostdlib -define:UNITY_EDITOR -nowarn:1701,1702,0649,0436 -out:"<scratchpad>/helmet.dll" -r:"$U/NetStandard/ref/2.1.0/netstandard.dll" "${REFS[@]}" Assets/Deverop/AT_Miyata/HelmetHUD/Scripts/*.cs && echo OK
```
- シェーダーは Unity を開かないとコンパイルを確かめられない。新しいファイルは CRLF にそろえる（`sed -i 's/\r$//; s/$/\r/' ファイル`）。

## 7. バイザーの内側に映る曲面 UI（`HelmetHudVisorProjection`）
- ファイル：`Scripts/HelmetHudVisorProjection.cs`、`Shaders/HelmetHudVisorProjection.shader`、`Rendering/HelmetHud_Renderer.asset`（PC_Renderer の設定から Renderer Feature を全部抜き、Forward にしたもの）
- 決めたこと（2026-12-08）：最初は World Space などの案（A～C）を出したが、ユーザーから「UI はヘルメットの内側に表示されるイメージ。外側に見えないか」と指摘があった。カメラの前の空間に置くと、景色用のエフェクト（#2・#3）がかかる・壁にめり込むなどで外にあるように見えるため、案D（RenderTexture に描いて Overlay で曲げて貼る）にした。
- 内側に見せる条件：景色用のエフェクトをかけない／めり込まない／バイザーの曲面に沿って端ほど縮む／#4 の汚れは HUD より奥のまま。カメラと一緒に揺れること、#5・#6 の遅れ・慣性は内側らしさとして残す。
- 仕組み：再生中だけ対象の Canvas を Screen Space - Camera にし、HUD 専用のカメラ（正投影、遠くの (0,-1000,0) に置く、Layer 31 だけを映す）で RenderTexture に描く。その画像を専用の Overlay の Canvas（描画順 -50。#4 より手前、PauseMenu より奥）の RawImage に、専用シェーダーで曲げて貼る。止めると Canvas と Layer を元に戻す。
- ほかのカメラ（メインのカメラ・バックミラーなど）からは毎フレーム Layer 31 を外す（止めると戻す）。
- HUD 専用のカメラは `HelmetHud_Renderer` で描く。PC_Renderer のままだと、Full Screen Pass（ノイズ・トライトーン・集中線など）が HUD にもかかってしまう（URP の FullScreenPassRendererFeature は Preview と Reflection のカメラしか除かない）。**`PC_RPAsset` の Renderer List に `HelmetHud_Renderer` を足す必要がある**（2026-12-09 にユーザーの承認をもらって追加済み。Renderer List の 1 番）。足していないときは警告を出して通常の Renderer で描く。
- シェーダー：中心0・端±1の座標で、端ほど広い範囲を読む（横 0.12・縦 0.06。端は端のまま）、左右の端ほど縦にも縮める（0.08）、端ほど薄く（0.25）。曲がりを全部 0 にすると元の HUD と同じ見た目になる。
- RenderTexture は乗算済みアルファとして扱う（UI/Default・TMP は乗算済みで出す）。自前の UI シェーダーで縁が白っぽく・黒っぽくなるなら、ここを疑う。
- #5 `HelmetHudLag` は Canvas の中で入れ物を動かすので、そのまま使える。#8 の視差は Canvas ごとに曲がりを変える形、#9 の傾きはシェーダーで HUD 全体を回す形を考えている。

## 現状と残っていること
- 2026-12-08：#1 を作成。ユーザーが `AT_Miyata/Scenes` に UITest シーンを作って置き、問題ないと確認した。GameScene への配置はまだ。
- 2026-12-08：#2・#3 を作成し、ユーザーが確認して次へ進んだ。
- 2026-12-08：#4 を作成し、ユーザーが確認して次へ進んだ。
- 2026-12-08：#5 を作成し、ユーザーが確認して次へ進んだ。
- 2026-12-08：#6 を作成し、ユーザーが確認して次へ進んだ。
- 2026-12-08：#7 を作成（案D）。C# のコンパイルは確認済み。PC_RPAsset の変更と Unity での確認はまだ。

### 引き継ぎ（2026-12-08 時点）
- できているもの：#1～#7 のスクリプト・シェーダー（すべて `HelmetHUD/` 内、未コミット）。#1～#6 はユーザーが確認済み。
- #7：`PC_RPAsset` への `HelmetHud_Renderer` の追加は済み（2026-12-09）。**2026-12-09、ユーザーが「修正は必要」と言ってセッションを終えた。何を直すかはまだ聞いていない**。次のセッションの最初に、どこが気になったか（見え方・エラー・値など）を聞いてから直す。
- 保存されている `GameScene_UITest.unity` には Helmet 系のコンポーネントが入っていない（2026-12-08 時点）。Unity 上で付けて未保存の可能性がある。
- GameScene（`MainScenes/GameScene.unity`）にはまだ置いていない。置くときはシーンの変更になるので承認をもらう。#5・#7 の `Targets` に RaceHUD を入れる必要がある。
- 未相談のこと：共有の `GameScene_Volume` の Vignette（0.2）と #1 の暗さが二重になる件（チームで相談するとユーザーに伝えてある）。
- 次にやること：#7 の修正内容を聞いて直す → 確認 → #8 の案を見せる → 以降、一覧の順。#20 は、ユーザーが希望した時期に案を見せる。
