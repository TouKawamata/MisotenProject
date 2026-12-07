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
| 1 | ロビー → 2人そろったらゲームシーン → スタートをそろえる → 相手が見えて一緒に走る → ゴールの記録をサーバーで確定。キーボード。**オンラインでは CPU なし** | 完了（2026-12-03、Unity で確認済み） |
| 2 | プレイヤー同士のやりとり（接触・ブーストの体当たり・シールド・妨害弾）、相手の演出（ブーストの炎など） | 実装済み・コンパイル確認済み（2026-12-07）。**Unity での確認はまだ** |
| 3 | CPU（サーバーが計算して位置を送る）、当たりの判定をサーバーへ | 未着手 |
| 4 | トラッキング入力での確認 | 未着手 |

## 構成（`AT_Miyata/Network/`）
```
Scripts/
  NetworkSession.cs          接続と通信の窓口（シーンをまたいで残る。static Current）。NetworkManager・UnityTransport は実行時に作る
  NetworkLobby.cs            仮のロビー（OnGUI）。起動オプション -server / -connect <IP> / -port <番号>
  NetworkRaceBootstrapper.cs ゲームシーンで参加者を差し替え（実行順-6000）、自分の状態（30回/秒）とゴールを送る
  NetworkRaceStartGate.cs    IRaceIntro。準備完了を送り、サーバーが決めた時刻まで待ってから元のスタートの演出を再生する
  RemoteRacer.cs             相手のプレイヤー（IRacer）。今の位置を予測して表示。接触・体当たり・妨害弾の「代役」。見た目は CPURacer.prefab から計算の部品を外したもの
  NetworkRemoteJammer.cs     妨害弾のやりとり（自分が撃った弾を送る・相手の弾を自分のPCに作る・結果・リング）。Bootstrapper が作る
  NetworkInteractionMessages.cs  段階2のメッセージの中身
  NetworkRaceHud.cs          仮の表示（OnGUI）：接続の状態・確定した順位
  NetworkRacerSnapshot.cs / NetworkRaceResultEntry.cs  データ
Editor/
  NetworkSceneCreator.cs     メニュー Tools > Network > Create Network Scenes
Scenes/（メニューで作る）
  NetworkLobby.unity         ロビー
  NetworkGameScene.unity     MainScenes/GameScene のコピー＋オンライン用の部品
```

## 通信
- NetworkObject・RPC は使わず、**名前付きメッセージ**（`CustomMessagingManager`）だけ。プレハブの登録が要らない。
- **ゲームシーンは各 Client が自分で読み込む**（NetworkManager のシーン管理は OFF）。サーバーはロビーのシーンのまま（重いゲームシーンを読まない）。段階3でサーバーがゲームシーンを動かすときに見直す。
| メッセージ | 向き | 中身 |
|---|---|---|
| `MR.Slot` | S→C | 自分の番号（0/1）。接続した順に空いている番号 |
| `MR.Load` | S→C | 2人そろったら、読み込むシーンの名前 |
| `MR.Ready` | C→S | 配置が終わった（StartGate から） |
| `MR.Start` | S→C | 2人とも Ready になったら、スタートの時刻（サーバーの時刻＋1秒） |
| `MR.State` | C→S→C | 位置・向き・ブースト/シールド/スタン（Unreliable。サーバーがもう1人へ中継） |
| `MR.Finish` | C→S | ゴールした瞬間のサーバーの時刻（順位用）と、GOからの秒数（表示用） |
| `MR.Result` | S→C | Slot 順に：タイム・ゴールしたサーバーの時刻（まだなら NaN）・確定した順位（まだなら0） |
| `MR.Left` | S→C | 相手が切断した |
| `MR.BoostHit` | C→S→C | 段階2。ブーストを当てた（押す向き・近さ・shild_01に当たったか・速さ・当てた側の予測） |
| `MR.JammerFire` | C→S→C | 段階2。妨害弾を撃った（種類の番号・位置・向き・リングを狙うならリングの位置） |
| `MR.JammerResult` | C→S→C | 段階2。相手の妨害弾が当たった結果（撃った側へ返す） |
| `MR.RingSwap` | C→S→C | 段階2。自分の妨害弾でリングが減速リングに変わった（リングの位置） |
| `MR.Event` | C→S→C | 段階2。一度きりの演出（今はシールドで防いだ＝砕ける演出だけ） |
- `MR.State` には段階2から速度も入れている。段階2のメッセージは、サーバーが中身を見ずに送り主の Slot を付けてもう1人へ中継する（Reliable。レース中だけ）。
- レース中・満員のときは接続を断る（ConnectionApproval）。全員が抜けたら次の対戦を受け付ける。
- グリッド：自分の Player はグリッド＝自分の Slot。相手は CPU の欄に入るので空いている方へ並ぶ → 2台の PC で並びがそろう。

## 既存ファイルの変更（承認済み、2026-12-03）
- `Packages/manifest.json`：`com.unity.netcode.gameobjects` 2.13.1、`com.unity.transport` 2.7.4、`com.unity.multiplayer.playmode` 2.0.2 を追加。
- `AT_Kawamata/Race/Scripts/RaceManager.cs`（どれも呼ばなければ今までどおり）：
  - `OverrideParticipants(int playerGridIndex, GameObject[] otherRacers)`：Initialize の前に Player のグリッド番号と CPU の欄を差し替える。
  - `SetPlayerFinishGate(Func<bool>)`：Player がゴールしても、true が返るまで `RacerFinished` を出さない（その間はレース終了にもしない）。
  - `ConfirmRacerFinish(GameObject, float)`：その参加者をそのタイムでゴールしたことにして、順位を並べ直す（ゴール済みならタイムだけ直す）。
- `AT_Miyata/UI/Scripts/RankImageView.cs`：`SetSuppressed(bool)` を追加（外から一時的に順位を隠す）。
- Build Profiles の Scene List：メニューで NetworkLobby・NetworkGameScene を最後に足す（今の並びは変えない）。

## テストの手順（1台の PC）
1. Unity でメニュー **Tools > Network > Create Network Scenes** を実行。
2. **Window > Multiplayer > Multiplayer Play Mode** で Player 2・Player 3 を有効にする（仮想のプレイヤー）。
3. NetworkLobby を開いて再生。メインのエディタで「サーバーとして起動」、Player 2・3 のウィンドウで「プレイヤーとして参加」（IP は 127.0.0.1）。
4. 2人そろうと、Player 2・3 がゲームシーンを読み込み、「相手を待っています…」の後、同時にスタートの演出 → カウントダウン。
- 別の PC どうしのときは、サーバーの PC の IP を入れる。Windows のファイアウォールで UDP 7777 を許可する。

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

## 段階2の確認の手順（Unity）
1. NetworkLobby から段階1と同じ手順で2人でレースを始める（シーンの作り直しは不要）。
2. 並んで走る：相手と重ならず押し合える。相手が後ろにずれて見えない。
3. ブーストで相手に当てる：相手がスタンして電流が出る。相手がシールド中なら、後ろの shild_01 が砕けて相手が前へ押し出され、自分のブーストが切れる。お互いにブースト中ならはじき合う。
4. 妨害弾（Q）：相手の画面で弾が飛んでくる。当たると効果、シールドで防げる。当てた側で命中の声が鳴る。リングの弾なら2台とも同じリングが減速リングになる。
5. 相手のブーストの炎・シールド・スタンの電流が見える。
- Console のログ：`RemoteRacer(...)`：「ブーストを当てた → 相手のPCへ送りました」、`NetworkRaceBootstrapper`：「相手のブーストを受けた」「妨害弾…」。
