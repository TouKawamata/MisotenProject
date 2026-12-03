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
| 2 | プレイヤー同士のやりとり（接触・ブーストの体当たり・シールド・妨害弾）、相手の演出（ブーストの炎など） | 未着手 |
| 3 | CPU（サーバーが計算して位置を送る）、当たりの判定をサーバーへ | 未着手 |
| 4 | トラッキング入力での確認 | 未着手 |

## 構成（`AT_Miyata/Network/`）
```
Scripts/
  NetworkSession.cs          接続と通信の窓口（シーンをまたいで残る。static Current）。NetworkManager・UnityTransport は実行時に作る
  NetworkLobby.cs            仮のロビー（OnGUI）。起動オプション -server / -connect <IP> / -port <番号>
  NetworkRaceBootstrapper.cs ゲームシーンで参加者を差し替え（実行順-6000）、自分の状態（30回/秒）とゴールを送る
  NetworkRaceStartGate.cs    IRaceIntro。準備完了を送り、サーバーが決めた時刻まで待ってから元のスタートの演出を再生する
  RemoteRacer.cs             相手のプレイヤー（IRacer）。届いた状態を0.1秒遅らせて補間。見た目は CPURacer.prefab から計算の部品を外したもの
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
- 相手とはすり抜ける（接触・体当たり・妨害弾は段階2）。相手のブースト・シールドの演出は出ない。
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
