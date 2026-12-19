# オンライン対戦 設計メモ

LAN でつないだ PC で2人が対戦する機能の仕様・構成・経緯。オンライン対戦の作業を始めるときは、まずこのファイルを読む。
作業ルール（作業場所・既存ファイルを変えるときは承認を得る・コードの書き方・パスの書き方・コンパイル確認）は `AT_Miyata/CPU/CPU_DesignNotes.md` と同じ。
作業の進め方：まず設計を提示して、了承をもらってから実装する。

## 決まったこと（2026-12-03）
- **サーバー機を1台置く**（Host にはしない）。プレイヤーの PC 2台はまったく同じ役割にして、負荷が片方に偏らないようにする。
- **案A：サーバーは「審判」**。各プレイヤーの PC が自分の Player を計算し（`PlayerManager` と入力の仕組みはそのまま）、サーバーは接続・スタートの合図・順位を受け持つ。段階3で CPU・当たりの判定もサーバーへ。
  - 案B（サーバーが全員を計算し、PC は入力を送るだけ）は、操作の遅れ（LAN で50ms前後）と演出の同期の手間から見送った。
- サーバーは **Windows で描画なし**。開発中は普通のビルドを `-batchmode -nographics -server` で起動する。本番は Windows Dedicated Server ビルドも検討（Unity Hub で「Windows Dedicated Server Build Support」が必要）。
- Netcode for GameObjects 2.13.1（Unity 6000.3 に同梱の版）。Unity のクラウドサービス（Relay・Distributed Authority）は使わない（会場の LAN だけで動かすため）。
- トラッキングは、各 PC が自分のカメラと pose_sender.py を使えばよい（Python 側の変更なし）。

## 段階
| 段階 | 内容 | 状態 |
|---|---|---|
| 1 | ロビー → 2人そろったらゲームシーン（3前で Entry → GameScene に変更） → スタートをそろえる → 相手が見えて一緒に走る → ゴールの記録をサーバーで確定。キーボード。**オンラインでは CPU なし** | 完了（2026-12-03、Unity で確認済み） |
| 2 | プレイヤー同士のやりとり（接触・ブーストの体当たり・シールド・妨害弾）、相手の演出（ブーストの炎など） | 完了（2026-12-07、Unity で確認済み） |
| 3前 | 前準備：Entry → GameScene の流れのままオンラインにする（ロビーからの遷移をやめる）。下の「Entry → GameScene でのオンライン」 | 完了（2026-12-07、Unity で確認済み） |
| 3 | CPU（サーバーが計算して位置を送る）、ギミック（爆弾）をそろえる。当たりは「担当の機械が効果をかける」形に変更 | 完了（2026-12-07、Unity で確認済み。順位の表示の人数を直した後も確認）。下の「段階3の設計」「段階3の実装」 |
| 4 | トラッキング入力での確認 | 未着手 |
| 追加 | 1v1モード（CPUなし。プレゼン用） | 完了（2026-12-12、Unity で確認済み）。下の「1v1モード」 |
| 追加 | シングル／マルチの切り替え | 実装済み（2026-12-12、コンパイルのみ。Unity ではまだ）。下の「シングル／マルチの切り替え」 |

## 構成（`AT_Miyata/Network/`）
```
Scripts/
  NetworkSession.cs          接続と通信の窓口（シーンをまたいで残る。static Current）。NetworkManager・UnityTransport は実行時に作る
  NetworkConnector.cs        Entry のシーンで自動で接続する（NetworkConnector プレハブ）。サーバーになる機械ならサーバーを始めて NetworkLobby へ。シングル／マルチの切り替え（M キー）
  NetworkCommandLine.cs      起動オプション -server / -connect <IP> / -port <番号> / -discoveryPort <番号> / -opponentWait <秒> / -noCpu / -single を読む
  NetworkLaunchSettings.cs   起動オプション → 設定ファイル（exe の横の network.txt）→ Inspector の順で、サーバーかどうか・接続先・ポート・相手を待つ秒数・CPUなし（1v1）・シングル／マルチを決める
  NetworkDiscovery.cs        同じ LAN のサーバーを自動で探す（プレイヤーが問い合わせ、サーバーが返事）
  NetworkServerLauncher.cs   ビルドのサーバー機を、起動した直後（タイトルを待たず）にサーバーとして始める
  NetworkFirewallPrompt.cs   ビルドを起動した直後（タイトルより前）に TCP の待ち受けを開いて、ファイアウォールの許可のダイアログを出す（エディタでは何もしない）
  NetworkLobby.cs            NetworkLobby のシーン（OnGUI）：サーバーの待ち場所の表示、デバッグ用の手動接続（「ゲームシーンへ」）
  NetworkRaceBootstrapper.cs ゲームシーンで参加者を差し替え（実行順-6000）、自分の状態（30回/秒）とゴールを送る。シーンの物は自分で探す
  NetworkRaceStartGate.cs    IRaceIntro。準備完了を送り、サーバーが決めた時刻まで待ってから元のスタートの演出を再生する
  RemoteRacer.cs             この機械が担当しないレーサーの代役（IRacer）。番号（NetworkRacerIds）で状態を読み、今の位置を予測して表示。接触・体当たり・妨害弾の「代役」。見た目は CPURacer.prefab（プレイヤー）・シーンの CPU（CPU）から計算の部品を外したもの
  NetworkRemoteJammer.cs     妨害弾のやりとり（担当のレーサーが撃った弾を送る・ほかの機械の弾をこの機械に作る・結果・リング）。Bootstrapper が作る
  NetworkBombSync.cs         段階3。爆弾の爆発をそろえる。Bootstrapper が作る
  NetworkRacerTable.cs       段階3。番号とこの機械のレーサー（担当・代役）の対応表
  NetworkServerScene.cs      段階3。サーバーでゲームシーンの要らない物（Player・カメラ・UIなど）を止める
  NetworkInteractionMessages.cs  やりとりのメッセージの中身と、レーサーの番号（NetworkRacerIds：プレイヤー0・1、CPU 2〜、最大16）
  NetworkRaceHud.cs          仮の表示（OnGUI）：接続の状態・確定した順位
  NetworkRacerSnapshot.cs / NetworkRaceResultEntry.cs  データ
Prefabs/
  NetworkConnector.prefab    Entry のシーンに置く
  NetworkRaceRig.prefab      ゲームシーンに置く（Bootstrapper・StartGate・HUD。Remote Visual Prefab＝CPURacer.prefab）
Editor/
  NetworkSceneCreator.cs     メニュー Tools > Network > Create Network Lobby Scene / Add Network Connector to Open Scene / Add Network Race Rig to Open Scene
Scenes/
  NetworkLobby.unity         サーバーの待ち場所・デバッグ用
```
- NetworkGameScene（GameScene のコピー）は 2026-12-07 に消した。オンラインの部品はプレハブにして、GameScene に置くだけにした（GameScene が変わっても移しやすいように）。

## 通信
- NetworkObject・RPC は使わず、**名前付きメッセージ**（`CustomMessagingManager`）だけ。プレハブの登録が要らない。
- **ゲームシーンへは各プレイヤーがいつもの流れ（Entry → GameScene）で自分のタイミングで移る**（サーバーは読み込みを指示しない。NetworkManager のシーン管理は OFF）。そろえるのはゲームシーンに入ってから（2人の `MR.Ready` とサーバーのゲームシーンの準備がそろったらスタートの時刻を送る）。
- サーバーは NetworkLobby のシーンで待ち、**1人目が参加したら GameScene を読む**（段階3。CPU を動かすため）。レースに使った後は、次のレースの `MR.Ready` が届いたときに読み直す。読めないときはエラーのログを出して CPU なしで進める。
| メッセージ | 向き | 中身 |
|---|---|---|
| `MR.Slot` | S→C | 自分の番号（0/1）。接続した順に空いている番号 |
| `MR.Players` | S→C | 接続しているプレイヤー・レースの参加者（どちらも Slot のビット。参加者はレースをしていなければ0）。変わるたびに全員へ。Client はこれで相手がいるか・抜けたか、自分の入っていないレースをサーバーがしているかを知る |
| `MR.Ready` | C→S | ゲームシーンで配置が終わった（StartGate から）。送るときに Client は前のレースの記録・相手の状態を消す |
| `MR.Start` | S→C | 参加者が決まり、サーバーのゲームシーンがその形で準備できたら、参加者へ：スタートの時刻（サーバーの時刻＋1秒）・参加者。この時刻に画面が明けてスタートの演出 |
| `MR.IntroDone` | C→S | スタートの演出が終わった（StartGate から） |
| `MR.Countdown` | S→C | 接続している全員の IntroDone がそろったら、カウントダウンの時刻（サーバーの時刻＋0.3秒） |
| `MR.State` | C→S→C | [番号]・時刻・位置・向き・速度・ブースト/シールド/スタン（Unreliable。サーバーも持っておき（代役用）、もう1人へ中継） |
| `MR.CpuStates` | S→C | 段階3。CPU 全員分の状態を1回で（数＋[番号・時刻・位置・向き・速度・フラグ]）。30回/秒 |
| `MR.Finish` | C→S | ゴールした瞬間のサーバーの時刻（順位用）と、GOからの秒数（表示用） |
| `MR.Result` | S→C | 番号順（16人分）に：タイム・ゴールしたサーバーの時刻（まだなら NaN）・確定した順位（まだなら0） |
| `MR.BoostHit` | 担当へ | ブーストを当てた（当てた番号・当てられた番号・押す向き・近さ・shild_01に当たったか・速さ・当てた側の予測）。宛先＝当てられたレーサー |
| `MR.JammerFire` | 全員へ | 妨害弾を撃った（撃った番号・狙った番号・種類のアセット名・位置・向き・リングを狙うならリングの位置） |
| `MR.JammerResult` | 担当へ | ほかの機械の弾が担当のレーサーに当たった結果。宛先＝撃ったレーサー |
| `MR.RingSwap` | 全員へ | 担当のレーサーの妨害弾でリングが減速リングに変わった（リングの位置） |
| `MR.Event` | 全員へ | 一度きりの演出（番号・演出。シールドで防いだ＝砕ける演出、妨害弾を撃ち始めた＝体の攻撃モーション） |
| `MR.Bomb` | 全員へ | 段階3。爆弾が爆発した（位置） |
- やりとりのメッセージ（段階3から）：Client は先頭に宛先（レーサーの番号、または全員＝-2）を付けてサーバーへ送る。サーバーは中身を見ずに、プレイヤー宛てならその Client へ、CPU 宛てなら自分で受け取り、全員宛てなら送り主以外の Client へ送って自分でも受け取る（Reliable。レース中だけ）。サーバーが送るときは宛先の Client へ直接。
- サーバーの状態：Lobby（接続を受け付け、2人の Ready を待つ）→ スタートの時刻を送ったら Racing → 接続している全員の順位が確定するか、全員が抜けたら Lobby に戻る（同じ接続のまま次のレースができる）。
  - Racing の間は接続を断る（ConnectionApproval）。満員のときも断る。
  - Racing の途中で Ready が届いたら（レースを抜けてタイトルからやり直した）、前のレースを終わりにして Lobby に戻す（警告のログ）。ゴールの記録は Racing の間だけ受け付ける。
- グリッド：番号の順。PC では自分の Player がグリッド＝自分の Slot、CPU の欄を [相手, CPU の代役…] にすると相手は空いている方へ、CPU は 2 から並ぶ。サーバーは Player なしで [P0の代役, P1の代役, CPU…]。→ どの機械でも同じ並び。
- サーバーの順位の確定：接続しているプレイヤーと CPU（`SetServerSceneReady` で知らせた数）の全員を見る。Lobby に戻るのはプレイヤー全員の順位が確定したとき。

## 既存ファイルの変更（承認済み、2026-12-03）
- `Packages/manifest.json`：`com.unity.netcode.gameobjects` 2.13.1、`com.unity.transport` 2.7.4、`com.unity.multiplayer.playmode` 2.0.2 を追加。
- `AT_Kawamata/Race/Scripts/RaceManager.cs`（どれも呼ばなければ今までどおり）：
  - `OverrideParticipants(int playerGridIndex, GameObject[] otherRacers)`：Initialize の前に Player のグリッド番号と CPU の欄を差し替える。
  - `SetPlayerFinishGate(Func<bool>)`：Player がゴールしても、true が返るまで `RacerFinished` を出さない（その間はレース終了にもしない）。
  - `ConfirmRacerFinish(GameObject, float)`：その参加者をそのタイムでゴールしたことにして、順位を並べ直す（ゴール済みならタイムだけ直す）。
- `AT_Miyata/UI/Scripts/RankImageView.cs`：`SetSuppressed(bool)` を追加（外から一時的に順位を隠す）。
- Build Profiles の Scene List：メニューで NetworkLobby・NetworkGameScene を最後に足す（今の並びは変えない）。

## テストの手順（1台の PC、2026-12-07 から）
準備（一度だけ）：
1. メニュー **Tools > Network > Create Network Lobby Scene**（NetworkLobby が Scene List にあるか確かめ、前の NetworkGameScene を Scene List から外す）。
2. `AT_Miyata/Scenes/EntryTest.unity` を開いて **Tools > Network > Add Network Connector to Open Scene** → 保存。
3. `Assets/MainScenes/GameScene.unity` を開いて **Tools > Network > Add Network Race Rig to Open Scene** → 保存（**GameScene はみんなのシーンなので、置くのはユーザー**。2026-12-07 にユーザーが決めた）。
4. **Window > Multiplayer > Multiplayer Play Mode** で Player 2・Player 3 を有効にし、メインのエディタ（Player 1）にタグ **Server** を付ける（タグが無ければ作る）。
確認：
1. EntryTest を開いて再生。メインのエディタはサーバーになり NetworkLobby へ移る（Entry はしない）。
2. Player 2・3 のウィンドウ：左下に「オンライン：Player N として参加」が出たら、Enter（キャリブレーションを飛ばす）→ Q（合図）で GameScene へ。
3. 先に入った方は、トランジションの真っ黒のまま待つ（文字は出ない）。2人目が入ると同時に明けてスタートの演出 → 演出の後にもう一度そろえて → カウントダウン。相手が見えて一緒に走る（CPU はいない）。
4. サーバーがいないとき（タグなしで普通に再生）：数秒ごとに接続をやり直し、つながらないまま GameScene へ移ると、今までどおり CPU と走る。
- 別の PC どうしのときは、NetworkConnector の Address をサーバーの PC の IP にする（ビルドでは `-connect <IP>`）。サーバーはビルドを `-batchmode -nographics -server` で起動。Windows のファイアウォールで UDP 7777 を許可する。
- NetworkLobby のシーンを直接再生すると、前と同じように手でサーバー・参加を選べる（デバッグ用）。参加した後は「ゲームシーンへ」で GameScene を読む。

## 分かっている制限（段階1）
- ポーズ（Esc）・ヒットストップは自分の PC の時間だけが止まる。タイムは自分の PC の ElapsedTime なので、そのぶんずれる。オンラインでのポーズの扱いは要相談。
- ゴール後の ResultScene への遷移は今までどおり各 PC で行う（接続は残ったまま）。リザルト画面はオンラインの順位を見ていない。
- 同じ PC で複数起動すると、トラッキングの受信（UDP 9000番）は1つしか使えない。
- RaceProgressTracker は相手の進行度を本線の最寄り点で測る（分岐の上ではずれることがある）。

## 現状と残っていること
- 2026-12-03：段階1を実装。コンパイルは確認済み（NGO は実際のシグネチャに合わせた代役でコンパイル）。
- 2026-12-03：Unity で試したところ、僅差のゴールで2台とも1位と表示された（相手の姿は通信＋補間の分だけ過去の位置なので、ローカルの判定ではどちらも自分が先）。→ 下の「ゴールの順位」の方式に変更。**Unity で確認済み（2026-12-03、問題なし）**。
  - 同じ PC で複数起動したときの UDP 9000 のエラー（uOscServer）は害がないので、ポートをずらす対応はしないことになった。

## ゴールの順位（2026-12-03）
1. Player がゴールすると、RaceManager は `RacerFinished` を出さずに待つ（`SetPlayerFinishGate`）。待ち始めたフレームで、ゴールした瞬間のサーバーの時刻を送る。
2. サーバーは、ゴールしてから `FinishConfirmMargin`（0.3秒）たつか、接続している全員がゴールしたら、その人の順位を確定する（順位＝サーバーの時刻でより早くゴールした人の数＋1）。
3. 自分の順位が確定したら、相手のゴールのタイムを「自分のタイム＋サーバーの時刻の差」に直して `ConfirmRacerFinish` で渡し、待ちを解く。RaceManager の順位はタイム順なので確定と同じになり、ゴール演出（RaceGoalDirection）・リザルトの記録（RaceStatsCounter）は今のコードのまま正しい順位を読む。
4. 順位の表示（RankImageView）は、ゴールまで `Hide Rank Distance`（50m）から確定するまで隠す。
- 確定が `Confirm Timeout`（2秒）来ない・サーバーが落ちたときは、自分の画面の順位で進める。
- ゴールの演出は、相手が離れていれば約0.3秒遅れて始まる。

## プレイヤー同士のやりとり（段階2、2026-12-07）
決めたこと：効果は、いつも当てられた側の PC が自分の Player にかける。当たりを決める PC は種類で分ける。他の人のファイルは変えていない。
| 種類 | 当たりを決める PC | 作り |
|---|---|---|
| 通常の接触 | 両方 | `RemoteRacer` が `IRacerContactBody`。`RacerContactResolver` が自分の Player の分だけ直す（相手の分は相手の PC） |
| ブーストの体当たり | 当てた側 | 自分の `BoostHitDetector` → `RemoteRacer.ReceiveBoostHit` が結果を予測してその場で返し、`MR.BoostHit` を送る → 相手の PC が自分の Player の `ReceiveBoostHit` を呼ぶ |
| 妨害弾 | 当てられた側 | 撃った PC の弾は見た目だけ（`RemoteRacer` は `Ignored` を返す）。相手の PC に同じ弾を作り、そこで当たる → 結果を `MR.JammerResult` で返し、撃った側の Player の `NotifyJammerLanded` を呼ぶ |
- **相手の位置**：遅らせて補間すると 60m/s で6～8m 後ろに見えて接触が合わないので、最新の状態から速度で今の位置を予測する（最大 0.25秒先）。外れた分は 0.1秒で寄せる。`RemoteRacer` の Display Delay を 0 より大きくすると段階1の方式に戻る。
  - 項目の名前を `_interpolationDelay` → `_displayDelay`、`_maxExtrapolationTime` → `_maxPredictionTime` に変えた（シーンに残っていた段階1の値 0.1 を使わず、新しい初期値にするため）。
  - **カクつきの修正（2026-12-07、Unity で確認済み：カクつかなくなった）**：各画面で相手がカクついた。原因と直し方：
    1. 外れた分を寄せる処理のバグ：「前のフレームの表示位置」と「今のフレームの予測位置」の差を外れとみなしていたため、1フレーム分の移動（60m/s で約1m）を毎回（30回/秒）引き戻していた → 状態が届いたら「届く前の予測」と「届いた後の予測」を同じ時刻で比べ、その差だけを寄せる。
    2. 時刻の揺れ：NGO の ServerTime は各 PC の推定値で揺れる → `MR.State` の時刻を送った側の PC の時計（`Time.unscaledTimeAsDouble`。`NetworkRacerSnapshot.SenderTime`）にし、受け取った側は届いた時刻（`ReceivedTime`）との差の一番小さい値を「時計のずれ」として自分の時計に直す（大きくなる方へは 1秒に Clock Offset Rise Rate（0.01秒）までしか動かさない）。
    3. 送っている速度（`PlayerFlightController.Velocity`）に押し出し（加速リング・シールドで防いだとき・横ずれ）が入っていない → 速度は届いた最新の2つの位置の差から出す（送られてきた速度は、状態が1つしか無いときだけ）。
    4. 向きが30回/秒で段々に回る → 届いた向きへ Rotation Smooth Time（0.05秒）で寄せる。
- **体当たりの予測**：`RacerManagerBase.ReceiveBoostHit` と同じ順（スタン中・無敵→無視、ブースト中→はじく、シールド中→shild_01に当たれば防がれる、それ以外→スタン）。無敵・はじいた後の間隔は `RemoteRacer` でもまねて、重なっている間に何度も送らない。予測と実際がずれたら、当てられた側のログに出す（直さない）。
- **相手の見た目に残す部品**：アニメーション、`BoostFlameView`・`BoostFlameStunModifier`・`ShieldShellView`・村山さんの電流の部品（状態の変化で直接動かす）、体の Collider、`ShieldShellHitbox`（後ろはシールド中だけ有効）、`BoostHitDetector`（横幅を読むため。`RemoteRacer` は `IBoostAttacker` として常にブーストしていないことにするので、相手の PC 側では当てない）。
- **相手のブーストの演出**（2026-12-07 追加）：CPU と同じブースト中の風（水口さんの `CpuBoostTackleEffect` → `TackleEffect.prefab`）を、相手がブースト中の間だけ出す。`CpuBoostTackleEffect` は CPUManager が前提で見た目から外れるので、外す前に設定（`_effectPrefab`・`_localOffset`）をリフレクションで読み、`RemoteRacer` が自分で出す（Inspector の Boost Effect Prefab を設定すればそちらを使う）。`RemoteRacer` にだけ付くので、自分の Player には出ない。
- **設定のアセット**：`NetworkRaceBootstrapper` の Jammer Profile / Boost Hit Profile は未設定なら、Player の `JammerLauncher._profile`・`RacerManagerBase._boostHitProfile` をリフレクションで読む。そのため、今の NetworkGameScene を作り直さなくても動く（`NetworkSceneCreator` は変えていない）。
- **リング**：相手の PC にもリングを狙う弾を作るのでほとんどは向こうでも当たるが、自分の弾の標的が減速リングに変わったら `MR.RingSwap` でそろえる。リングは位置（3m 以内）で見分ける。

## 分かっている制限（段階2）
- 爆弾・減速エリアなどのギミックは2台でそろえていない（相手が爆発させた爆弾が自分の画面では残る、爆風が相手に届かない）。段階3でサーバーがギミックを動かすときに一緒にやる。
- 体当たりの予測と実際の結果のずれ（ぎりぎりでシールドが間に合ったときなど）は直さない。当てた側では「タックル成功」の演出が出て、相手は防いでいることがある。
- 相手の妨害弾は、届くまでの遅れの分だけ自分の PC で遅れて飛び始める（LAN なら数十ms）。
- 通常の接触で相手の分は直さないので、重なりが2台で少しずつ解ける。
- 妨害弾を当てられた本人の画面に演出が無い（2026-12-07 にユーザーが気づいた）。オンラインの不具合ではなく、オフラインでも無い（視界反転の画面の反転だけ。GameScene の GameAudio の Damage SE などは未設定）。効果は当てられた側の PC でかかっている（ログで Hit を確認）。今は作らないことになった。作るなら JammerHit に付ければオンラインでもそのまま出る。

## 段階2の確認の手順（Unity）
1. NetworkLobby から段階1と同じ手順で2人でレースを始める（シーンの作り直しは不要）。
2. 並んで走る：相手と重ならず押し合える。相手が後ろにずれて見えない。
3. ブーストで相手に当てる：相手がスタンして電流が出る。相手がシールド中なら、後ろの shild_01 が砕けて相手が前へ押し出され、自分のブーストが切れる。お互いにブースト中ならはじき合う。
4. 妨害弾（Q）：相手の画面で弾が飛んでくる。当たると効果、シールドで防げる。当てた側で命中の声が鳴る。リングの弾なら2台とも同じリングが減速リングになる。
5. 相手のブーストの炎・シールド・スタンの電流が見える。
- Console のログ：`RemoteRacer(...)`：「ブーストを当てた → 相手のPCへ送りました」、`NetworkRaceBootstrapper`：「相手のブーストを受けた」「妨害弾…」。

## 段階3の設計（2026-12-07 に了承。実装は下の「段階3の実装」）

### サーバーもゲームシーンを読む
- サーバーも GameScene を読む（描画なし。`-batchmode -nographics`）。今は「サーバーは NetworkLobby のシーンで待つ」ので、読み込むタイミング（例：1人目の Ready が届いたら）を決め、通信の節の説明を直す。NetworkRaceRig はサーバーでも動くようにする（今はオンラインの Client のときだけ動く）。
- サーバーのシーン：自分の Player は使わない（RaceManager を Player なしで動かす）。2人のプレイヤーは代役（`RemoteRacer`）を2つ、CPU は本物の CPUManager がシーンのまま走る。
- スタートは今と同じく、サーバーが決めた時刻にそろえる（サーバーも StartGate で待つ）。

### 当たり：最初の計画（サーバーで判定）から変更
- 最初の計画は「段階3で当たりの判定をサーバーへ」だったが、プレイヤーへの当たりが毎回サーバーを往復し、案A（自分の Player は自分の PC）とも合わないので見送った。
- **レーサーごとに担当の機械を決める**：プレイヤーはそれぞれの PC、CPU はサーバー。**効果は、当てられたレーサーの担当の機械だけがかける**。
- 体当たりは当てた側の機械、妨害弾は当てられた側の機械で当たりを決める（段階2と同じ）。
| 場面 | 当たりを決める機械 | 効果をかける機械 |
|---|---|---|
| プレイヤー → CPU にブースト | プレイヤーの PC | サーバー |
| CPU → プレイヤーにブースト | サーバー | そのプレイヤーの PC |
| CPU の妨害弾 → プレイヤー | プレイヤーの PC | プレイヤーの PC |
| プレイヤーの妨害弾 → CPU | サーバー | サーバー |
| 通常の接触 | それぞれの機械が担当のレーサーの分だけ直す | |
- 妨害弾：撃った機械から全員へ知らせ、どの機械も同じ弾を作る。どの機械の弾も、効果は自分の担当のレーサーにだけかける（代役は `Ignored` を返す）→ 通り道にいた別の人に当たっても効果は必ず1回。結果は撃ったレーサーの担当の機械へ返す。
- メッセージに「どのレーサーから・どのレーサーへ」を付ける。番号（ネットワークの番号）はプレイヤーが Slot（0・1）、CPU は 2 から。RaceManager の RacerId は機械ごとに違うので使わない。サーバーは宛先の担当の機械へ届ける（CPU宛てなら自分で処理）。
- 段階2のコード（`RemoteRacer` の Slot、`MR.BoostHit` などの中継）は、この番号で宛先を持つ形に広げる。`RemoteRacer` はサーバーでも使う（サーバーではプレイヤーの代役。CPU の BoostHitDetector が当たると、そのプレイヤーの PC へ送る）。

### プレイヤーの PC
- CPU は代役（`RemoteRacer`）として置く。サーバーが CPU の状態を30回/秒で送り、プレイヤーの代役と同じく今の位置を予測して表示する。見た目はシーンの CPU のプレハブ。
- グリッド：プレイヤーが 0・1（Slot）、CPU は 2 から順。PC では CPU の欄を [相手, CPU の代役…] の順、サーバーでは Player なしで [P0の代役, P1の代役, CPU…] にすれば、どの機械でも同じ並びになる。

### 順位
- CPU のゴールはサーバーが直接記録する。今の「ゴールした瞬間のサーバーの時刻で確定」を全員分に広げ、確定した CPU のゴールは `ConfirmRacerFinish` で各 PC へ渡す。

### ギミック
- 爆弾（`AT_Takahashi/Gimmick/Script/Bomb.cs`）：どこかの機械で爆発したら全員へ知らせ、ほかの機械でも同じ爆弾を爆発させる。爆風の効果は、各機械が自分の担当のレーサーにだけかかる（爆弾は `Physics.OverlapSphere` で `IGimmickRacer` を探すので、代役は対象にならない）。爆弾の見分けは位置で。
  - `Explode` は private だが、`OnRacerEnter(in GimmickContact)` が public で、触れたレーサーを使わず爆発するので、それで代用した（**Bomb.cs は変えていない**）。
- 減速エリア：動かないので不要。リング：段階2の仕組みに CPU の撃った弾も入れる。

### CPU の判断（`AT_Miyata/CPU/Scripts/CpuPerception.cs`）
- 追い上げ補正は `IsPlayer` のレーサーとの差を使うが、サーバーには Player がいない。**先頭のプレイヤーとの差**を使う（2026-12-07 ユーザーが了承）。

### 他の人のファイルの変更
- `AT_Kawamata/Race/Scripts/RaceManager.cs`（方向は了承。実装するときに差分を見せる）：`OverrideParticipants` の Player のグリッド番号に -1 を渡すと Player なしにする。Player の Initialize を呼ばない、Player の順位のログ（`LogPlayerRankChange`）をしない、レース終了は全員ゴールで、`PlayerData` は null。-1 を渡さなければ今までどおり。
- `Bomb.cs`：変えずに済んだ。

### 入れないもの
- オンラインでのポーズ、トラッキング入力での確認（段階4）。

### 妨害弾の狙う相手（2026-12-07 ユーザーと相談）
- 今は**撃った機械の順位**で選ぶ（今の JammerLauncher のまま。PC では自分の画面の順位、CPU はサーバーの順位）。代役の位置は通信の分だけ遅れるので、僅差だと「1つ前」の判断が機械ごとに違うことがある。
- ~~案：サーバーの順位を基準にする~~ → **しないことにした**（2026-12-07 ユーザー）。

## 段階3の実装（2026-12-07、Unity で確認済み）
- **NetworkSession**：状態の入れ物・ゴールの記録を番号（16人分）にした。`SendCpuStates`・`RecordCpuFinish`・`SetServerSceneReady(cpuCount)`・`SendBombExploded`。やりとりの宛先の振り分け（上の「通信」）。サーバーの GameScene の読み込み（`StartServer(port, frameRate, gameSceneName)`）。読み直すときは前のレースのスタート・カウントダウンの時刻を消す。終わったレースのシーンの CPU の状態は送らない。
- **NetworkRaceBootstrapper**：
  - PC：自分の Player（担当）＋相手の代役＋CPU の代役（`RemoteRacer.Create(シーンのCPU, 番号, 名前)`。シーンの CPU は止める）。CPU の代役の Boost Hit Profile はその CPU のものをリフレクションで読む。
  - サーバー：`NetworkServerScene.Strip` で要らない物を止め（止めた物をログに出す）、P0・P1 の代役＋本物の CPU。CPU の状態を30回/秒送る。CPU のゴール（`RacerFinished`）をサーバーの時刻に直して記録。StartGate はサーバーモード（演出なし、時刻まで待つだけ）。
  - 両方：届いたブーストは宛先が担当のレーサーなら `ReceiveBoostHit`。担当のレーサーのシールドで防いだ → `MR.Event`。代役のゴールは、サーバーに記録された時刻をこの機械の時間に直して `ConfirmRacerFinish`（毎フレーム確認。順位が確定したら前後を直す）。
- **人数**（2026-12-07、Unity で試した後）：オンラインは全員で8人まで（`NetworkRaceBootstrapper.MaxOnlineRacers`）。GameScene の CPU 7体＋2人＝9人だと、順位の数字の画像（`UI_number1`〜`8`）が足りず、人数・スラッシュ・9位が出なかったため。RaceManager の CPU の並びの後ろから外す（ユーザーが選んだ）。画像を増やしたら定数を変える。
- **RemoteRacer**：Slot → 番号。`ICpuHumanRacer` を実装（プレイヤーの代役なら true）。シーンの CPU を写すとき、位置を自分に合わせ、止まっている見た目を動かす。ブーストを当てたら [当てた番号（PC なら自分の Slot、サーバーなら None）, 当てられた番号] を付けて送る。
- **NetworkRemoteJammer**：担当のレーサー全員（PC は Player、サーバーは CPU 全員）の発射台を見る。種類はアセットの名前で送る（Player と CPU で発射台の種類の並びが違うため）。ほかの機械の弾の撃ち主はその代役、コースのガイドは担当のレーサーのものを借りる。
- **NetworkBombSync**：爆弾の `Exploded` を見て全員へ知らせる（1秒ごとに爆弾を探し直す）。届いたら、3m 以内のまだ爆発していない（Collider が有効な）爆弾を `OnRacerEnter(default)` で爆発させる（それは知らせ返さない）。
- **CPU**（`AT_Miyata/CPU`）：`ICpuHumanRacer.cs` を追加。`CpuPerception.UpdateOthers` は、人（`IsPlayer` か `ICpuHumanRacer.IsHumanRacer`）のうち先頭との差を `GapToPlayer` にする。オフライン（Player 1人）では今までと同じ。
- **NetworkConnector / NetworkLobby**：`StartServer` にゲームシーンの名前を渡す（Connector は Server Game Scene Name、初期値 `GameScene`。Lobby は Game Scene Name）。
- **RaceManager.cs**（2026-12-07 承認）：`OverrideParticipants` の Player のグリッド番号に -1 を渡すと Player なし（Player の Initialize・順位のログをしない、`PlayerData` は null、レース終了の判定で Player を見ない）。

## 分かっている制限（段階3）
- 妨害弾はどの機械でも作るので、通り道の別のレーサーに機械ごとに当たることがある（効果は担当の機械だけなので、1つの弾が2人に効くことはありうる）。
- CPU は各 PC では予測の位置（通信の分だけ遅れる）。CPU との僅差の接触・体当たりは、PC とサーバーで食い違うことがある（段階2の相手と同じ）。
- 妨害弾の狙う相手は撃った機械の順位（上の「妨害弾の狙う相手」）。
- サーバーの GameScene で要らない物を止めるのは部品の種類で決めている。GameScene に新しい種類の大事な物（レースに要る物）が増えたら、`NetworkServerScene.KeepTypes` に足す。サーバーのログ「要らない物を止めました」で確かめられる。
- サーバーで GameLifetimeScope（VContainer）が、止めた物（カメラ・UI など）を登録していると、エラーになるかもしれない（Unity で確認する）。
- 減速エリアはそろえない（動かないので不要）。爆弾以外の動くギミックが増えたら、同じようにそろえる必要がある。

## 段階3の確認の手順（Unity）
1. 準備は「テストの手順」と同じ（GameScene に NetworkRaceRig、Multiplayer Play Mode で Player 2・3、メインに Server タグ）。**GameScene が Scene List にあること**（サーバーが読む）。
2. 再生 → メインのエディタはサーバーになって NetworkLobby へ。1人目が参加すると、サーバーが GameScene を読む（ログ「GameScene を読み込みます」「要らない物を止めました（…）」「ゲームシーンの準備ができました（CPU N体）」）。
3. 2人が GameScene へ入ると、そろってスタート。**CPU が両方の画面で同じように走る**（グリッドの並びも同じ）。
4. CPU にブーストを当てる → CPU がスタン（サーバーのログ「… のブーストを CPU N が受けた」）。CPU に当てられる → 自分がスタン。
5. CPU の妨害弾が飛んでくる・自分の弾が CPU に当たる。爆弾を爆発させると、もう1台の画面でも爆発する。
6. ゴール：CPU も含めて、2台で同じ順位になる。もう一度レースをすると、サーバーが GameScene を読み直す。
7. CPU の追い上げ補正：先頭のプレイヤーとの差で動く（遅れている人ではなく、先頭の人に合わせる）。

## Entry → GameScene でのオンライン（段階3の前準備、2026-12-07 実装）
ユーザーの要望：ビルドの流れ（`TitleScene → EntryScene → GameScene → ResultScene`、`Assets/MainScenes`）を変えずにオンラインにする。ロビーからゲームシーンへ移る形はやめる。MainScenes の GameScene はこれから変わるので、オンラインの部品を移しやすくする。まずは EntryTest（キーボードで遷移できる）で試す。
決めたこと（2026-12-07 にユーザーの返事）：
- 接続は **Entry の中で自動**（Entry の前に接続用のシーンは挟まない）。
- GameScene に NetworkRaceRig を置くのは**ユーザー**（Claude はプレハブとメニューまで）。
- NetworkLobby のシーンは**デバッグ用に残す**（サーバーの待ち場所にも使う）。
作り：
1. **NetworkConnector**（Entry のシーンに置く）：起動すると裏で Client として接続を始め、Slot をもらう（参加する）まで、Connect Timeout（5秒）で打ち切って Retry Interval（3秒）後にやり直す。やり直しの間は NetworkSession のログを出さない。
   - 参加する前にシーンを出たら、つながりかけの接続を切る（ゲームの途中でつながると、相手の PC とオンラインかどうかが食い違うため）。参加済みなら接続はシーンをまたいで残り、レースの後に Entry へ戻ってきても何もしない。
   - サーバーになる機械：起動オプション `-server`、またはエディタで Multiplayer Play Mode のタグ（Server Tag、初期値 `Server`。`Unity.Multiplayer.PlayMode.CurrentPlayer.Tags`）。Entry をせずにすぐサーバーを始め、Server Scene（NetworkLobby）へ移る。フレームレートの上限（60）は `NetworkSession.StartServer` が決める。
   - 画面の左下に接続の状態を小さく出す（仮の OnGUI。Show Status で消せる）。
2. **Entry → GameScene**：Entry のコードは変えていない。各プレイヤーが自分のタイミングで GameScene へ移り、StartGate が2人の Ready を待つ。相手がいつまでも来ないときは待ち続ける（1人で始める仕組みは入れていない）。
3. **NetworkRaceRig**（GameScene に置く）：Bootstrapper は実行順 -6000 の Awake で RaceManager を `FindAnyObjectByType` で探し、`PlayerManager`・`CpuRacers`・`Intro` を RaceManager から読む。オンライン（`NetworkSession.IsJoined`）のときだけ、CPU を止め、RemoteRacer を `RemoteRacer.Create(CPURacer.prefab)` で作り、`OverrideParticipants`、`OverrideIntro(StartGate)`（元の演出は `StartGate.SetInnerIntro`）。オンラインでないときは何もしない。
4. `RaceManager.cs` に足したもの（2026-12-07 承認）：読むだけの `PlayerManager`・`CpuRacers`・`Intro`、`OverrideIntro(MonoBehaviour)`（Initialize の前）。
6. **待つ場所**（2026-12-07 ユーザーの希望で追加）：Entry からの画面トランジションの**真っ黒の中で相手を待ち**、そろったら同じ時刻に明けてスタートの演出 → 演出の後、**カウントダウンの前にももう一度待つ**。
   - `ScreenTransition`（AT_Miyata/Entry）に `FindBeforeReveal()`・`HoldReveal()`・`ReleaseReveal()` を足した。止めている間は明けず、外れてから Reveal Delay 後に明ける。
   - Bootstrapper の Awake（オンラインのときだけ）で `StartGate.HoldScreen()`。StartGate は `MR.Start` の時刻で離す。接続が切れた・シーンを出たときも離す（真っ黒のまま残さない）。
   - 待っている間の文字は出さない（2026-12-07 ユーザーの希望）。
   - トランジションが無いとき（GameScene を直接再生・NetworkLobby の「ゲームシーンへ」）は、ゲーム画面のまま待つ。
5. 消したもの：NetworkGameScene（シーン・Scene List）、`MR.Load`（`MR.Left` は `MR.Players` に置き換え）、NetworkSceneCreator のゲームシーンを作る部分。

## ビルドでの接続先（2026-12-07 実装。エディタ（Multiplayer Play Mode）で確認済み。ビルド・複数の PC ではまだ）
ユーザーの希望：ビルドした後に IP アドレスを指定する手間をなくす。決めたこと：**自動で探す＋設定ファイル**（起動オプションも残す）。
本番の構成（ユーザー）：ゲーム用 PC 2台、トラッキング用 PC 2台、サーバー機 1台を、自分たちのスイッチングハブでつなぐ（ルーターなし）。
- **自動で探す**（`NetworkDiscovery`）：プレイヤーの PC が「サーバーはいますか」（`MR.FindServer.1`）を UDP 7778 番へ送り、サーバーが「います（ゲームのポート）」と返す。
  - 送り先：255.255.255.255、PC のネットワークごとのブロードキャストのアドレス（有線と Wi-Fi の両方があっても届くように）、127.0.0.1（同じ PC のサーバー。Multiplayer Play Mode のテスト）。
  - 問い合わせた側への返事なので、**プレイヤーの PC ではファイアウォールで 7778 を開けなくてよい**（Windows は問い合わせの返事を通す）。サーバーは 7777・7778 を受ける。最初は「サーバーが合図を流し、プレイヤーが聞く」案だったが、プレイヤーの PC で開けるポートを減らすため逆にした（2026-12-07 ユーザーと相談）。
  - NetworkConnector の Address が `auto`（プレハブの初期値。前は 127.0.0.1）なら、Retry Interval ごとに問い合わせ、返事が来たらその IP へ接続する。接続に失敗したら探し直す。サーバーが複数あるときは最初に返事をしたもの。
  - サーバーは `NetworkSession.StartServer` で返事の受け付けを始める（別スレッド）。7778 が開けないときは警告だけ出してサーバーは続ける。
- **設定ファイル**（`NetworkLaunchSettings`）：exe と同じフォルダの `network.txt`。無ければ初回の起動時にひな形を作る。エディタでは読まない。
  ```
  role = client          # server にするとサーバー機になる（起動オプション -server が要らない）
  mode = multi           # single にすると、起動したときはシングルプレイ（下の「シングル／マルチの切り替え」）
  server = auto          # IP を書けばそこへつなぐ
  port = 7777
  discoveryPort = 7778
  opponentWait = 15
  cpu = on               # off にすると CPU なしの1v1（下の「1v1モード」）
  ```
- **優先の順**：起動オプション → 設定ファイル → Inspector。
- **サーバー機**（`NetworkServerLauncher`）：ビルドでは、`-server` か `role = server` なら起動した直後にサーバーを始めて NetworkLobby へ移る（最初のシーンはタイトルなので、Entry の NetworkConnector を待たない）。エディタでは今までどおり Entry の NetworkConnector（Server Tag）。

### 本番の準備（ネットワーク）
- **固定 IP**：ルーターが無いと IP が配られない（Windows が 169.254.x.x を自分で付ける）。トラッキング用 PC の送り先（pose_sender.py）がゲーム用 PC の IP なので、固定にする。例（サブネットマスク 255.255.255.0、ゲートウェイは空）：サーバー 192.168.10.1、ゲーム用 PC 192.168.10.11・12、トラッキング用 PC 192.168.10.21・22。
- **pose_sender.py の送信先**：組になっているゲーム用 PC の IP（127.0.0.1 ではない。トラッキングが別の PC のため）。
- **ファイアウォール**：ゲートウェイの無いネットワークは「識別されていないネットワーク」＝パブリック扱い。
  - 一番かんたん：各 PC でゲームを一度起動し、Windows の「アクセスを許可しますか」で **パブリックにチェック**して許可（管理者の権限が要る）。その exe の受信はポートに関係なく全部通る（7777・7778・9000）。送るだけの pose_sender.py は設定不要。
  - 許可のダイアログは**起動した直後（タイトルより前）に出る**（2026-12-19、ユーザーの希望。`NetworkFirewallPrompt`）。前は Entry でサーバーを探し始めたとき（`NetworkDiscovery` がソケットを開いたとき）まで出なかった。起動した直後に TCP の待ち受け（すべてのアドレス・空いているポート、接続は受け付けない）を開き、ゲームが終わるときに閉じる。シングル・サーバー機でも開く。最初は UDP のソケット（NetworkDiscovery と同じ形）を開くだけにしたが、ビルドでダイアログが出なかった（UDP は開くだけでは聞かれない）。TCP にしてビルドで起動した直後に出ることを確認済み（2026-12-19）。
  - キャンセルした・ダイアログが出なかったとき：「Windows Defender ファイアウォールを介したアプリまたは機能を許可」でその exe のパブリックにチェック。または、ネットワークの種類をプライベートにする。
  - 許可は exe の場所ごと。フォルダを移す・別の場所にビルドすると、また聞かれる → 本番用のフォルダを決めて上書きする。
  - ウイルス対策ソフトのファイアウォール、学校の管理の設定、「すべての着信接続をブロックする」があると、そちらが優先される。
- サーバー機の設定ファイルは `role = server`。ゲーム用 PC は `role = client`・`server = auto` のまま（自動で見つからないときだけ `server = 192.168.10.1`）。

### 確認の手順（エディタ）
1. いつもどおり Multiplayer Play Mode で再生（メインに Server タグ）。Player 2・3 の左下が「サーバーを探しています…」→「Player N として参加」になる。Console に「サーバーが見つかりました：127.0.0.1:7777」（または LAN の IP）。
2. EntryTest の NetworkConnector の Address を `auto` 以外（IP）にすると、前と同じく直接つなぐ。

### 確認の手順（ビルド。PC が複数そろったら）
1. ビルドして各 PC にコピー → 一度起動して `network.txt` ができることと、ファイアウォールのダイアログを確かめる。
2. サーバー機の `network.txt` を `role = server` にして起動（画面なしなら `-batchmode -nographics` を付ける）。
3. ゲーム用 PC を起動し、Entry の間に「参加」になるか。

## 相手が来ないとき（2026-12-07 実装、Unity で確認済み）
ユーザーの希望：相手を15秒ほど（変えられる）待って、来なければ進める。来なかった人の枠は CPU にして、オフラインと同じ状態にする。遅れて来た人は、その回は1人で走る。
- **待つ時間**：サーバーが、最初の `MR.Ready` から Opponent Wait 秒（初期値15）数える。2人そろえばすぐ始める。そろわなければ、準備ができた人だけを参加者にする。
  - 設定：NetworkConnector・NetworkLobby の Opponent Wait Seconds、`network.txt` の `opponentWait`、起動オプション `-opponentWait <秒>`。
- **参加者を決める**（サーバー）：参加者（Slot のビット）を `MR.Players` で全員へ知らせる。ゲームシーンがその形で読み込まれていなければ読み込み直し（1人のときは数秒長く待つ）、準備ができたら参加者へ `MR.Start`（参加者つき）。
  - 参加者が決まる前は、接続している人の形でゲームシーンを読み込んでおく（2人そろえば読み直さずに始められる）。
  - 決まった後（スタート前）に参加者が抜けたら、決め直す。
  - 順位の確定・カウントダウン・やりとりは参加者だけ。参加者が全員ゴールするか抜けたら Lobby に戻り、参加者を0にする。
- **来なかった人の枠＝予備の CPU**：オンラインは8人までなので、GameScene の CPU 7体のうち最後の1体は2人のときは走らない。来なかった人の枠（グリッド）をその CPU が走る（自分＋CPU 7体＝オフラインと同じ）。
  - 番号：ふつうの CPU が 2〜7、予備の CPU は 8（FirstCpu＋ふつうの CPU の数＋来なかった枠の順番）。サーバーはその形でゲームシーンを読み込み直す（`ServerSceneParticipantMask`）。
  - プレイヤーの PC：`MR.Start` の参加者に相手がいなければ、相手の代役を予備の CPU の代役に付け替える（`RemoteRacer.ChangeRacerId`・`NetworkRacerTable.RemapProxy`）。見た目は CPURacer.prefab のまま（予備の CPU の見た目ではない）。
  - 予備の CPU が無いシーンでは、空いた枠の代役を止める（その枠は空く）。
- **遅れて来た人**：GameScene に入ったとき、サーバーが自分の入っていないレースをしていれば（`IsExcludedFromRace`）、Bootstrapper は何もしない＝その回はオフライン（自分の PC の CPU と）。準備完了がぎりぎり間に合わなかったときは、StartGate がゲームシーンを読み直してオフラインにする。接続は残るので、次のレースからまたオンライン。
- 確認の手順：Multiplayer Play Mode で Player 2 だけ GameScene へ → 15秒後（＋読み直しの数秒）にスタート。グリッドの相手の位置を CPU が走り、全部で8人。Player 3 がその後に GameScene へ入ると、オフライン（自分の CPU と）で走る。Player 2 のレースが終わってから2人で入ると、またオンラインになる。

## 1v1モード（CPUなし、2026-12-12 実装。Unity で確認済み（2026-12-12 ユーザー））
ユーザーの希望：プレゼン用に、オンラインでプレイヤー2人だけ（CPUなし）で対戦するモード。決めたこと（2026-12-12 ユーザー）：
- **切り替えはサーバーの設定1か所**：`network.txt` の `cpu = off`、起動オプション `-noCpu`、エディタでは NetworkConnector（サーバーになる機械の Inspector）・NetworkLobby の **No Cpu** にチェック。優先の順はほかの設定と同じ（`NetworkLaunchSettings.GetNoCpu`）。
- **相手が来ないときはずっと待つ**（Opponent Wait は使わない。空いた枠を走らせる CPU がいないため）。
作り：
- サーバーは `MR.Slot` に「CPUなしか」（bool）を足して送る → プレイヤーの PC は Entry の間に知る（`NetworkSession.IsNoCpu`）。PC ごとの設定は要らない（ずれない）。
- `NetworkRaceBootstrapper.CollectCpus` が CPU なしなら空を返す → どの機械でもシーンの CPU は全部止まり、CPU の代役も作らない。サーバーは P0・P1 の代役だけ（`SetServerSceneReady(0)`）。
- サーバーは、はじめから2人の形（`AllPlayersMask`）でゲームシーンを読み込む（そろったときに読み直さない）。`UpdateOpponentWait` は何もしない。
- 注意：前に作った `network.txt` には `cpu` の行が無い（ひな形は無いときだけ作る）。サーバー機の `network.txt` に `cpu = off` を書き足す（無ければ `on` と同じ）。
確認の手順（エディタ）：
1. EntryTest の NetworkConnector の No Cpu にチェック（サーバーになるメインのエディタが読む）。Multiplayer Play Mode で再生。
2. サーバーのログ「サーバーとして起動しました（…CPUなしの1v1…）」、Player 2・3 の左下「Player N として参加しました（CPUなしの1v1）」。
3. Player 2 だけ GameScene へ → 15秒たっても始まらず待ち続ける。Player 3 が入るとそろってスタート。CPU はどちらの画面にもいない。順位は「1/2」「2/2」。
4. ゴールで2台とも同じ順位。もう一度レースできる。

## シングル／マルチの切り替え（2026-12-12 実装。コンパイル確認済み、Unity ではまだ）
ユーザーの希望：シングルプレイ（1人でCPUと走る）とマルチプレイ（オンライン）を切り替えたい。決めたこと（2026-12-12 ユーザー）：
- **キーと設定ファイルの両方**：起動したときのモードは設定で決め、Entry の間はキーで切り替える。
- **起動したときはマルチ**（今までと同じ）。
作り（`NetworkConnector` と `NetworkLaunchSettings` だけ）：
- Entry の間に **M キー**（NetworkConnector の Play Mode Key。None なら切り替えなし）を押すたびに切り替える。サーバーになる機械では何もしない。
- シングル：サーバーにつながない（参加していても切る）→ GameScene は今までのオフラインのレース。マルチ：今までどおり自動でつなぐ。
- モードは static に持つので、ゲームを閉じるまで残る（レースの後に Entry へ戻っても同じ）。エディタで再生し直すと、起動したときのモードに戻る。
- 起動したときのモード：起動オプション `-single` → `network.txt` の `mode = single / multi` → Inspector の Start In Single Play。前に作った `network.txt` には `mode` の行が無い（無ければマルチ）。
- 左下の表示：「シングルプレイ（1人でCPUと走ります）［M：マルチにする］」「マルチプレイ：…［M：シングルにする］」。参加中で 1v1 なら「CPUなしの1v1」も出す。
- 注意：サーバーが 1v1（CPUなし）のときに片方がシングルにすると、もう片方は相手が来るまで待ち続ける（1v1 は相手を待ち続けるため）。そのときは待っている方もシングルにしてやり直す。
確認の手順（エディタ）：
1. Multiplayer Play Mode で再生。Player 2 の Entry で M → 左下が「シングルプレイ」になり、Console に「シングルプレイにしました」。サーバーのログに Player の切断。
2. そのまま GameScene へ → 1人で CPU と走る。レースの後に Entry へ戻っても、シングルのまま。
3. もう一度 M → 「マルチプレイ：サーバーを探しています…」→「Player N として参加」。2人で GameScene へ入るとオンライン。

## 代役の体のモーション（2026-12-16 実装。Unity ではまだ）

- 前は、代役の体の攻撃・ガード・ブースト・スタンのモーションが出ていなかった（`RacerAnimationController` は状態を `RacerManagerBase` から読むが、代役では外しているため）。
- `RemoteRacer` が、届いた状態を `RacerAnimationController` の手動オーバーライド（`UseManualTestOverride`・`Manual～`）へ毎フレーム渡す。レースが始まったかは、自分の機械の `RaceManager.State` で決める。
- 攻撃：撃つ人の機械で残弾を減らした瞬間（`JammerLauncher.FireStarted`。弾が出る `Fire Delay` 秒前）に `MR.Event`（`JammerFireStarted`）を送り、代役は `PlayJammerFire()` でモーションを始める。弾は今までどおり `MR.JammerFire` で別に届く。
- 左右・上下に動くときの体の傾きは、まだ送っていない（代役はまっすぐの姿勢で飛ぶ）。
- 1人称の腕（`AT_Kawamata/FirstPersonArm`）は Player のカメラの子にだけあるので、代役には出ない。
- **全部の機械を同じバージョンにする**（前のバージョンの機械では、相手の攻撃モーションが出ない）。

## 次のセッションへの引き継ぎ（2026-12-12）
- **ここから読む。** 2026-12-12 に2つ足した：
  1. 「1v1モード」（CPUなし。サーバーの設定 `cpu = off` / `-noCpu` / Inspector の No Cpu）。**Unity で確認済み**（2026-12-12 ユーザー）。
  2. 「シングル／マルチの切り替え」（Entry で M キー、`mode = single / multi` / `-single`）。**コンパイルは通ったが、Unity ではまだ確認していない** → 次は「シングル／マルチの切り替え」の「確認の手順（エディタ）」を試してもらう。
- コミットはまだ（2026-12-12 の変更：Network の Scripts 7つ・このメモ）。`AT_Miyata/Scenes/EntryTest.unity` の変更は、ユーザーが NetworkConnector の No Cpu にチェックを入れたもの（`_noCpu = 1`。1v1 のテスト用）。CPU ありで試すときは外す。
- 前に作った `network.txt` には `mode`・`cpu` の行が無い（ひな形は無いときだけ作る）。無ければマルチ・CPU ありになる。本番では、サーバー機に `cpu = off`（1v1 にするなら）を書き足す。
- 残り：シングル／マルチの Unity での確認、ビルド・複数の PC での確認（PC がそろってから。「確認の手順（ビルド）」）、段階4。

### 前のセッション（2026-12-07）から引き続き
- 段階3まで完了し、Unity で問題なく動いた（2026-12-07 ユーザーが確認）。「ビルドでの接続先」（自動で探す＋設定ファイル）はエディタでつながることを確認、「相手が来ないとき」は Unity で確認（2026-12-07）。
- ヒットストップ（川又さんの `HitStopEffect`。timeScale を 0.05 にする）は、オンラインではその PC だけ遅くなるが、今の MainScenes/GameScene には置かれていないので、そのまま（2026-12-07 ユーザー）。置かれたら考える。
- 試すときの注意：Entry で接続が終わる前に GameScene へ移ると、その PC はオフラインになる（1人で CPU と走る。不具合ではない）。
- 問題があれば、まずサーバーのログ（止めた物・CPU の数・順位の確定）を見る。
- 段階4（トラッキング入力）：オンライン用の修正は要らない見込み（2026-12-07 ユーザーと相談）。本番は PC ごとにカメラと pose_sender.py があり、それぞれ自分の PC の 9000番へ送るので混ざらない。サーバーは Entry を通らず、GameScene の TrackingInput は止めるので 9000番を開かない（サーバーのログ「止めました」に入っているかで確かめる）。混ざるのは1台で2人を動かすテストのときだけ（制限に書いたとおり）。PC が2台そろったら試す。
