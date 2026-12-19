# ゲームパッド入力 設計メモ

ゲームパッドでレースを操作する機能（本体の傾きで移動）の仕様・構成・経緯。ゲームパッドの作業を始めるときは、まずこのファイルを読む。
作業ルール（作業場所・既存ファイルを変えるときは承認を得る・コードの書き方・パスの書き方・コンパイル確認）は `AT_Miyata/CPU/CPU_DesignNotes.md` と同じ。

## なぜ JoyShockLibrary か
- Unity の Input System（1.20）は PS4・PS5・Switch Pro のジャイロを読めない（`DualShockGamepadHID.cs` に TODO とだけある。前処理 `PreProcessEvent` でセンサーのバイトを捨て、`InputSystem.onEvent` はその後に呼ばれるので拾えない）。
- 自分で HID を読む案は、機種・USB/Bluetooth ごとにデータの形が違い、Bluetooth ではセンサーを送らせる命令も要るため見送った。
- JoyShockLibrary v3.0（MIT License、Julian Smart。https://github.com/JibbSmart/JoyShockLibrary ）を使う（2026-12-19 にユーザーが決定）。展示用の PC は Windows。
  - `Plugins/x64/JoyShockLibrary.dll`（Windows 64bit）。ライセンスは `Plugins/JoyShockLibrary_LICENSE.md`（配布するビルドにも著作権表示を残すこと）。
  - Windows 以外・DLL が無いときは、警告を1回出して傾きを使わない（スティックとボタンは動く）。

## 構成（`AT_Miyata/Gamepad/Scripts/`）
```
JoyShockLibraryNative.cs        DLL の関数の宣言（使う分だけ）
GamepadMotionSource.cs          MonoBehaviour。パッドを探し（2秒ごと・別スレッド）、重力の向きを毎フレーム読む
GamepadRaceInput.cs             IRaceInput。傾き／左スティック → Move、ボタン（Input System）
GamepadRaceInputSettings.cs     調整値
GamepadRaceInputDebugViewer.cs  確認用の表示（OnGUI、F6）。テストシーンに置く
```
- `TrackingRaceInputBootstrapper` の `_allowGamepad`（初期値 ON）で、決めた入力（トラッキング＋キーボードなど）に `CombinedRaceInput` でゲームパッドを足す。`GamepadMotionSource` が無ければ Bootstrapper のオブジェクトに自動で追加する（Prefab・シーンは変えていない）。調整値は Bootstrapper の `_gamepadSettings`。
- AT_Kawamata のファイルは変えていない。

## 操作
| 入力 | 割り当て |
|---|---|
| 移動 | 本体の傾き（左右 → x、奥側を上げる → y＋）。左スティックでも動く（大きい方を使う） |
| ブースト | 下のボタン（×・A・Switch は B）／右トリガー |
| シールド | 右のボタン（○・B・Switch は A）／左トリガー |
| 妨害弾 | 左のボタン（□・X・Switch は Y）／右ショルダー |
| まっすぐを測り直す | 上のボタン（△・Y・Switch は X） |
- ボタン・スティックは Input System の `Gamepad.current`（Xbox でも同じ）。傾きは JoyShockLibrary（ボタンは読んでいない）。

## 傾きの計算
- `JslGetMotionState` の `grav`（ジャイロと加速度を合わせた、パッドから見た重力の向き）を使う。ジャイロだけと違ってずれがたまらない。
- ニュートラル：パッドをつないだ・切り替えたときの重力の向き（`recenterOnConnect`）か、上のボタンを押したときの向き。
- ニュートラル g0 → 今 g の回転（外積の向き × 角度）を、パッドの Z 軸まわり → 左右、X 軸まわり → 上下に分ける。重力の向きの符号が逆でも結果は同じ。
- 角度を `tiltDeadZoneAngle`（4度）〜`maxTiltAngle`（30度）で 0～1 にし、カーブ `tiltResponseCurve`（0.8）、平滑化 `tiltSmoothingTime`（0.05秒）。
- **JoyShockLibrary の軸の向きは資料に書かれていない**。X＝右・Y＝上・Z＝手前（右手系）と仮定している。逆に動いたら `invertHorizontal` / `invertVertical` を入れる。

## 現状と残っていること
- 2026-12-19：実装・コンパイル確認まで。パッド無しで、PowerShell（64bit）から DLL を読み、使う関数をすべて呼べることを確認した（接続0台、検索は 13〜25ms、構造体の戻り値も正しく受け取れる）。傾きの符号は、軸の仮定どおりなら「右側を下げる → x＋」になることを計算で確認した。**実機（Unity でパッドを使った動作）の確認はまだ**。
  - 確かめること：DLL が読めるか、PS4/PS5/Switch Pro がつながるか（USB・Bluetooth）、左右・上下の向き、角度の調整、Input System と JoyShockLibrary が同じパッドを同時に開いても問題ないか（特に Switch Pro）。
