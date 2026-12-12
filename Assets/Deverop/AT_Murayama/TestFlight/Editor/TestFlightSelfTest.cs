using System;
using System.Collections.Generic;
using System.Text;
using AT_Murayama.PauseMenu;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using PauseMenuComponent = AT_Murayama.PauseMenu.PauseMenu;

namespace AT_Murayama.TestFlight.Editor
{
    // テストフライトの自動テスト（EditMode）。Unity の Test Runner からも、ビルダーの「⑦ 自動テスト」ボタンからも動かせる。
    // シーンや再生には頼らず、計算・判定・初期値だけを確かめる（実際の飛行・当たり判定は再生して確かめる）。
    public class TestFlightSelfTest
    {
        // テストの一覧（名前と中身）。ボタンから動かすときに使う。
        private static readonly (string Name, Action<TestFlightSelfTest> Run)[] Tests =
        {
            ("入力ゲート：禁止中も元の入力を読み、値は止める", t => t.Test_InputGate_MasksButStillReadsInner()),
            ("NPC：1発目は待ち時間の後に警告し、警告から決めた秒数で撃つ", t => t.Test_NpcInput_WarnsThenFires()),
            ("NPC：シールドが使えない間と、戻ってからの待ちの間は撃たない", t => t.Test_NpcInput_WaitsForShieldRecovery()),
            ("NPC：狙っている間に相手がいなくなったら取り消す", t => t.Test_NpcInput_CancelsAimWithoutTarget()),
            ("NPC：警告の秒数が0なら、すぐ撃つ", t => t.Test_NpcInput_NoAimFiresImmediately()),
            ("NPC：撃つのをやめたら、狙いも取り消す", t => t.Test_NpcInput_StopShootingCancelsAim()),
            ("実時間：ポーズの間は進まない", t => t.Test_Realtime_StopsWhilePaused()),
            ("区間：既定の区間の順番・距離・能力", t => t.Test_DefaultSections_OrderRangeAbilities()),
            ("区間：シールドの区間に推奨値を入れる", t => t.Test_ApplyRecommendedShieldSettings()),
            ("区間：推奨の並び（移動の区間は障害物の間隔が広い・コースに収まる）", t => t.Test_ApplyRecommendedLayout()),
            ("進行役：妨害弾に当たってよい数の切り替え", t => t.Test_JammerHitRule()),
            ("進行役：ポーズメニューへの登録内容の初期値", t => t.Test_PauseContext_Defaults()),
            ("ポーズメニュー：登録した側が止めているときは Esc で開かない", t => t.Test_PauseMenu_ContextBlocksEscape()),
            ("障害物：当たり判定が塞ぐ側を覆い、中心を越えて通り道との境目まで届く", t => t.Test_Obstacle_ColliderCoversBlockedSide()),
            ("仮の警告：説明UIより手前、ポーズメニューより奥に出る", t => t.Test_JammerWarning_CanvasOrder()),
            ("フォント：チュートリアル専用のフォントは Dynamic・Multi Atlas", t => t.Test_TutorialFont_MultiAtlas()),
        };

        public static int TestCount => Tests.Length;

        // ---------------------------------------------------------------
        // 入力ゲート
        // ---------------------------------------------------------------

        [Test]
        public void Test_InputGate_MasksButStillReadsInner()
        {
            FakeRaceInput inner = new FakeRaceInput();
            TutorialInputGate gate = new TutorialInputGate();
            gate.SetInner(inner);
            gate.SetAbilities(false, false, false);

            Assert.IsFalse(gate.BoostPressed);
            Assert.IsFalse(gate.BoostHeld);
            Assert.IsFalse(gate.ShieldPressed);
            Assert.IsFalse(gate.ShieldHeld);
            Assert.IsFalse(gate.JammerPressed);
            Assert.AreEqual(5, inner.ReadCount, "禁止中でも元の入力を読む（トラッキング入力の判定を進めるため）");

            gate.SetAbilities(true, true, true);
            Assert.IsTrue(gate.BoostPressed);
            Assert.IsTrue(gate.ShieldHeld);
            Assert.IsTrue(gate.JammerPressed);

            gate.AllowMove = false;
            Assert.AreEqual(Vector2.zero, gate.Move);
            gate.AllowMove = true;
            Assert.AreEqual(inner.Move, gate.Move);

            gate.SetInner(gate);
            Assert.AreSame(inner, gate.Inner, "自分自身は包まない（無限に呼び合わない）");
        }

        // ---------------------------------------------------------------
        // NPCの台本
        // ---------------------------------------------------------------

        private const float Dt = 0.05f;

        [Test]
        public void Test_NpcInput_WarnsThenFires()
        {
            TutorialNpcInput input = new TutorialNpcInput();
            float aimStartedAt = -1f;
            float time = 0f;
            input.AimStarted += () => aimStartedAt = time;
            input.BeginShooting(3, 2f, 3f, null, 0f, 1.5f);

            float firedAt = -1f;
            for (int i = 0; i < 200 && firedAt < 0f; i++)
            {
                time += Dt;
                if (input.Step(Dt, true, true, 0f))
                {
                    firedAt = time;
                }
            }

            Assert.AreEqual(2f, aimStartedAt, Dt * 1.5f, "最初の待ち時間（2秒）の後に警告する");
            Assert.AreEqual(1.5f, firedAt - aimStartedAt, Dt * 1.5f, "警告から1.5秒後に撃つ（1フレームのずれは許す）");

            input.OnFired();
            Assert.AreEqual(2, input.ShotsRemaining);
            Assert.IsFalse(input.IsAiming);
        }

        [Test]
        public void Test_NpcInput_WaitsForShieldRecovery()
        {
            TutorialNpcInput input = new TutorialNpcInput();
            float time = 0f;
            float aimStartedAt = -1f;
            input.AimStarted += () => aimStartedAt = time;
            input.BeginShooting(2, 0f, 1f, null, 0.5f, 1f);

            // 1発目：すぐ警告 → 1秒後に撃つ。
            for (int i = 0; i < 100 && !input.Step(Dt, true, true, 0f); i++)
            {
                time += Dt;
            }

            input.OnFired();
            aimStartedAt = -1f;
            time = 0f;

            // 防いだので、3秒シールドが使えない。間隔（1秒）が過ぎても撃たない。
            float broken = 3f;
            for (int i = 0; i < 400 && aimStartedAt < 0f; i++)
            {
                time += Dt;
                broken = Mathf.Max(0f, broken - Dt);
                input.Step(Dt, true, true, broken);
            }

            Assert.AreEqual(3.5f, aimStartedAt, Dt * 2f, "シールドが戻って（3秒）から、さらに0.5秒後に警告する");
        }

        [Test]
        public void Test_NpcInput_CancelsAimWithoutTarget()
        {
            TutorialNpcInput input = new TutorialNpcInput();
            int canceled = 0;
            input.AimCanceled += () => canceled++;
            input.BeginShooting(1, 0f, 1f, null, 0f, 1f);

            input.Step(Dt, true, true, 0f);
            Assert.IsTrue(input.IsAiming);

            bool fired = input.Step(Dt, false, true, 0f);
            Assert.IsFalse(fired);
            Assert.IsFalse(input.IsAiming);
            Assert.AreEqual(1, canceled);
            Assert.AreEqual(1, input.ShotsRemaining, "撃っていないので、残りは減らない");
        }

        [Test]
        public void Test_NpcInput_NoAimFiresImmediately()
        {
            TutorialNpcInput input = new TutorialNpcInput();
            int aimed = 0;
            input.AimStarted += () => aimed++;
            input.BeginShooting(1, 0f, 1f, null, 0f, 0f);

            Assert.IsTrue(input.Step(Dt, true, true, 0f));
            Assert.AreEqual(0, aimed, "警告の秒数が0なら、狙わずに撃つ");
            Assert.IsFalse(input.Step(Dt, true, false, 0f), "発射台が撃てないときは押さない");
        }

        [Test]
        public void Test_NpcInput_StopShootingCancelsAim()
        {
            TutorialNpcInput input = new TutorialNpcInput();
            int canceled = 0;
            input.AimCanceled += () => canceled++;
            input.BeginShooting(3, 0f, 1f, null, 0f, 1f);
            input.Step(Dt, true, true, 0f);
            Assert.IsTrue(input.IsAiming);

            input.StopShooting();
            Assert.AreEqual(1, canceled);
            Assert.AreEqual(0, input.ShotsRemaining);
            Assert.IsFalse(input.Step(10f, true, true, 0f));
        }

        // ---------------------------------------------------------------
        // 実時間
        // ---------------------------------------------------------------

        [Test]
        public void Test_Realtime_StopsWhilePaused()
        {
            FakePauseMenu pause = new FakePauseMenu();
            TutorialRealtime.SetPauseMenu(pause);
            try
            {
                pause.IsOpen = true;
                Assert.IsTrue(TutorialRealtime.IsPaused);
                Assert.AreEqual(0f, TutorialRealtime.DeltaTime);

                pause.IsOpen = false;
                Assert.IsFalse(TutorialRealtime.IsPaused);
                Assert.LessOrEqual(TutorialRealtime.DeltaTime, TutorialRealtime.MaxDeltaTime);
            }
            finally
            {
                TutorialRealtime.ClearPauseMenu(pause);
            }

            Assert.IsFalse(TutorialRealtime.IsPaused, "見張るのをやめたら、ポーズ扱いにしない");
        }

        // ---------------------------------------------------------------
        // 区間・進行役
        // ---------------------------------------------------------------

        // 既定のコースの長さ（TestFlightSceneBuilder の既定）と、RaceManager のゴールとの余白（推奨値のボタンと同じ）。
        private const float DefaultCourseLength = TutorialDirector.RecommendedCourseLength;
        private const float RaceGoalMargin = 20f;

        [Test]
        public void Test_DefaultSections_OrderRangeAbilities()
        {
            WithDirector(director =>
            {
                IReadOnlyList<TutorialSection> sections = director.Sections;
                ETutorialSectionKind[] expected =
                {
                    ETutorialSectionKind.MoveLateral, ETutorialSectionKind.MoveVertical, ETutorialSectionKind.Boost, ETutorialSectionKind.Jammer,
                    ETutorialSectionKind.Shield
                };
                Assert.AreEqual(expected.Length, sections.Count);

                float previousGoal = 0f;
                for (int i = 0; i < sections.Count; i++)
                {
                    TutorialSection section = sections[i];
                    Assert.AreEqual(expected[i], section.Kind, $"{i + 1}番目の区間の種類");
                    Assert.Greater(section.GoalDistance, section.StartDistance, $"{section.Name}：ゴールがスタートより先");
                    Assert.GreaterOrEqual(section.StartDistance, previousGoal, $"{section.Name}：前の区間と重ならない");
                    Assert.IsFalse(string.IsNullOrEmpty(section.DetailedText), $"{section.Name}：細かい説明がある");
                    Assert.IsFalse(string.IsNullOrEmpty(section.ShortText), $"{section.Name}：簡単な説明がある");
                    previousGoal = section.GoalDistance;
                }

                Assert.LessOrEqual(previousGoal, DefaultCourseLength - RaceGoalMargin, "最後の区間がコースの末尾に近すぎない");

                Assert.IsTrue(sections[0].IsMovementSection && sections[1].IsMovementSection);
                Assert.IsFalse(sections[0].UsesNpc || sections[1].UsesNpc);
                Assert.IsTrue(sections[2].UsesNpc && sections[3].UsesNpc && sections[4].UsesNpc);
                Assert.IsTrue(sections[4].NpcShoots, "シールドの区間だけ NPC が撃つ");
                Assert.IsFalse(sections[2].NpcShoots || sections[3].NpcShoots);
                Assert.Greater(sections[2].NpcOffset, 0f, "ブーストの区間の NPC は前");
                Assert.Greater(sections[3].NpcOffset, 0f, "妨害弾の区間の NPC は前");
                Assert.Less(sections[4].NpcOffset, 0f, "シールドの区間の NPC は後ろ");

                AssertAbilities(sections[2], true, false, false);
                AssertAbilities(sections[3], false, false, true);
                AssertAbilities(sections[4], false, true, false);
            });
        }

        [Test]
        public void Test_ApplyRecommendedShieldSettings()
        {
            WithDirector(director =>
            {
                TutorialSection shield = director.Sections[director.Sections.Count - 1];
                shield.WithNpc(0f).WithShieldRecoveryWait(false, 0f).WithWarningLead(0f);
                shield.SetGoalDistance(shield.StartDistance + 10f);

                int count = director.ApplyRecommendedShieldSettings();

                Assert.AreEqual(1, count);
                Assert.AreEqual(shield.StartDistance + TutorialDirector.RecommendedShieldSectionLength, shield.GoalDistance, 0.001f);
                Assert.AreEqual(TutorialDirector.RecommendedShieldNpcOffset, shield.NpcOffset, 0.001f);
                Assert.AreEqual(TutorialDirector.RecommendedShieldShotCount, shield.NpcShotCount);
                Assert.AreEqual(TutorialDirector.RecommendedShieldFirstShotDelay, shield.NpcFirstShotDelay, 0.001f);
                Assert.AreEqual(TutorialDirector.RecommendedShieldShotInterval, shield.NpcShotInterval, 0.001f);
                Assert.AreEqual(TutorialDirector.RecommendedShieldNpcSpeedMultiplier, shield.NpcSpeedMultiplier, 0.001f);
                Assert.IsTrue(shield.NpcWaitShieldRecovery);
                Assert.AreEqual(TutorialDirector.RecommendedShieldDelayAfterRecovery, shield.NpcShotDelayAfterShieldRecovery, 0.001f);
                Assert.AreEqual(TutorialDirector.RecommendedShieldWarningLeadTime, shield.NpcWarningLeadTime, 0.001f);

                // ほかの区間は変えない。
                Assert.AreEqual(0, director.Sections[2].NpcShotCount);
            });
        }

        [Test]
        public void Test_ApplyRecommendedLayout()
        {
            WithDirector(director =>
            {
                // わざと崩してから、推奨の並びに戻す。
                foreach (TutorialSection section in director.Sections)
                {
                    section.SetStartDistance(5f);
                    section.SetGoalDistance(10f);
                }

                float lastGoal = director.ApplyRecommendedLayout();

                float previousGoal = float.NegativeInfinity;
                foreach (TutorialSection section in director.Sections)
                {
                    Assert.AreEqual(TutorialDirector.GetRecommendedSectionLength(section.Kind), section.GoalDistance - section.StartDistance, 0.001f,
                        $"{section.Name}：長さ");
                    if (previousGoal > float.NegativeInfinity)
                    {
                        Assert.AreEqual(TutorialDirector.RecommendedSectionGap, section.StartDistance - previousGoal, 0.001f, $"{section.Name}：前の区間との間");
                    }

                    if (section.IsMovementSection)
                    {
                        // ⑤の既定の配置は、4枚を区間の長さの1/5ずつの間隔で置く。
                        Assert.GreaterOrEqual((section.GoalDistance - section.StartDistance) / 5f, 120f, $"{section.Name}：障害物の間隔が広い（120m以上）");
                    }

                    previousGoal = section.GoalDistance;
                }

                Assert.AreEqual(previousGoal, lastGoal, 0.001f);
                Assert.LessOrEqual(lastGoal, TutorialDirector.RecommendedCourseLength - RaceGoalMargin, "推奨のコースの長さに収まる");
            });
        }

        [Test]
        public void Test_JammerHitRule()
        {
            WithDirector(director =>
            {
                Assert.AreEqual(ETutorialJammerHitRule.FailOnFirstHit, director.JammerHitRule, "既定は1発で失敗");
                Assert.AreEqual(0, director.AllowedJammerHits);

                director.JammerHitRule = ETutorialJammerHitRule.AllowOneHit;
                Assert.AreEqual(1, director.AllowedJammerHits);
            });
        }

        [Test]
        public void Test_PauseContext_Defaults()
        {
            WithDirector(director =>
            {
                IPauseMenuContext context = director;
                Assert.AreEqual(TutorialDirector.EPhase.NotStarted, director.Phase);
                Assert.IsFalse(context.IsHoldingTime, "始まる前は時間を止めていない");
                Assert.IsFalse(context.BlocksUserPause, "始まる前は Esc でポーズできる");
                Assert.AreEqual(director.gameObject.scene.name, context.RestartSceneName, "リスタートはこのシーンを読み直す");
            });
        }

        [Test]
        public void Test_PauseMenu_ContextBlocksEscape()
        {
            GameObject go = new GameObject("Test_TF_PauseMenu") { hideFlags = HideFlags.DontSave };
            try
            {
                PauseMenuComponent menu = go.AddComponent<PauseMenuComponent>();
                menu.EnsureUiBuilt();
                FakePauseContext context = new FakePauseContext { BlocksUserPause = true };
                menu.SetContext(context);
                Assert.AreSame(context, menu.Context);

                Assert.IsFalse(menu.TryOpenByEscapeKey(), "登録した側が止めているときは開かない");
                Assert.IsFalse(menu.IsOpen);

                menu.ClearContext(new FakePauseContext());
                Assert.AreSame(context, menu.Context, "違うものを外そうとしても外れない");

                menu.ClearContext(context);
                Assert.IsNull(menu.Context);

                // 登録が無ければ今までどおり（ゴール後・再開カウントダウン中でなければ開く）。
                if (menu.TryOpenByEscapeKey())
                {
                    Assert.IsTrue(menu.IsOpen);
                    menu.Close();
                    Assert.IsFalse(menu.IsOpen);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------
        // 障害物・UI・フォント
        // ---------------------------------------------------------------

        [Test]
        public void Test_Obstacle_ColliderCoversBlockedSide()
        {
            const float radius = 10f;
            const float cover = 0.6f;
            float edge = radius * (2f * cover - 1f);

            foreach (ETutorialObstacleSide side in (ETutorialObstacleSide[])Enum.GetValues(typeof(ETutorialObstacleSide)))
            {
                GameObject go = new GameObject("Test_TF_Obstacle") { hideFlags = HideFlags.DontSave };
                int obstacleLayer = LayerMask.NameToLayer("Obstacle");
                if (obstacleLayer >= 0)
                {
                    go.layer = obstacleLayer;
                }

                try
                {
                    TutorialObstacle obstacle = go.AddComponent<TutorialObstacle>();
                    obstacle.Configure(side, radius, cover, 2f);
                    BoxCollider box = go.GetComponent<BoxCollider>();
                    Assert.IsNotNull(box);
                    Assert.IsTrue(box.isTrigger);

                    Vector2 direction = GetSideDirection(side);
                    bool horizontal = Mathf.Abs(direction.x) > 0.5f;
                    float centerAlong = Vector2.Dot(new Vector2(box.center.x, box.center.y), direction);
                    float half = (horizontal ? box.size.x : box.size.y) * 0.5f;

                    Assert.Greater(centerAlong, 0f, $"{side}：塞ぐ側に寄っている");
                    Assert.GreaterOrEqual(centerAlong + half, radius, $"{side}：トンネルの外側まで覆う");
                    Assert.AreEqual(-edge, centerAlong - half, 0.01f, $"{side}：中心を越えて、通り道との境目まで届く");
                    Assert.AreEqual(2f, box.size.z, 0.001f, $"{side}：厚み");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void Test_JammerWarning_CanvasOrder()
        {
            GameObject go = new GameObject("Test_TF_Warning") { hideFlags = HideFlags.DontSave };
            try
            {
                TutorialJammerWarningTemporary warning = go.AddComponent<TutorialJammerWarningTemporary>();
                warning.NotifyIncoming(null);
                warning.SetTutorialHighlight(true);
                warning.SetTutorialHighlight(false);
                warning.NotifyResolved();
                warning.ClearAll();

                Canvas canvas = go.GetComponentInChildren<Canvas>(true);
                Assert.IsNotNull(canvas, "警告の Canvas が作られる");
                Assert.Greater(canvas.sortingOrder, 150, "説明UI（150）より手前");
                Assert.Less(canvas.sortingOrder, 200, "ポーズメニュー（200）より奥");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Test_TutorialFont_MultiAtlas()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TutorialFontAssetUtility.TutorialFontPath);
            if (font == null)
            {
                // まだ作っていない（ビルダーの ④ で作る）ときは確かめない。
                return;
            }

            Assert.AreEqual(AtlasPopulationMode.Dynamic, font.atlasPopulationMode);
            Assert.IsTrue(font.isMultiAtlasTexturesEnabled, "一杯になったら2枚目を足す（文字が □ にならない）");
            Assert.IsNotNull(font.sourceFontFile, "元のフォント（.ttf）を参照している");
        }

        // ---------------------------------------------------------------
        // まとめて動かす（ビルダーのボタン用）
        // ---------------------------------------------------------------

        // すべて動かし、結果の文を返す。failed：失敗した数。
        public static string RunAll(out int passed, out int failed)
        {
            TestFlightSelfTest tester = new TestFlightSelfTest();
            StringBuilder builder = new StringBuilder();
            passed = 0;
            failed = 0;
            foreach ((string name, Action<TestFlightSelfTest> run) in Tests)
            {
                try
                {
                    run(tester);
                    builder.AppendLine($"✅ {name}");
                    passed++;
                }
                catch (Exception exception)
                {
                    string message = exception is AssertionException ? exception.Message.Trim() : exception.ToString();
                    builder.AppendLine($"❌ {name}\n    {message}");
                    failed++;
                }
            }

            return builder.ToString();
        }

        // ---------------------------------------------------------------
        // 補助
        // ---------------------------------------------------------------

        private static void WithDirector(Action<TutorialDirector> action)
        {
            GameObject go = new GameObject("Test_TF_Director") { hideFlags = HideFlags.DontSave };
            try
            {
                action(go.AddComponent<TutorialDirector>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static void AssertAbilities(TutorialSection section, bool boost, bool shield, bool jammer)
        {
            Assert.AreEqual(boost, section.AllowBoost, $"{section.Name}：ブースト");
            Assert.AreEqual(shield, section.AllowShield, $"{section.Name}：シールド");
            Assert.AreEqual(jammer, section.AllowJammer, $"{section.Name}：妨害弾");
        }

        private static Vector2 GetSideDirection(ETutorialObstacleSide side)
        {
            switch (side)
            {
                case ETutorialObstacleSide.Right:
                    return Vector2.right;
                case ETutorialObstacleSide.Up:
                    return Vector2.up;
                case ETutorialObstacleSide.Down:
                    return Vector2.down;
                default:
                    return Vector2.left;
            }
        }

        // 読まれた回数を数える入力（すべて押している）。
        private sealed class FakeRaceInput : IRaceInput
        {
            public int ReadCount;

            public Vector2 Move => new Vector2(0.5f, -0.25f);

            public bool BoostPressed => Read();

            public bool BoostHeld => Read();

            public bool ShieldPressed => Read();

            public bool ShieldHeld => Read();

            public bool JammerPressed => Read();

            private bool Read()
            {
                ReadCount++;
                return true;
            }
        }

        private sealed class FakePauseMenu : IPauseMenuController
        {
            public bool IsOpen { get; set; }

            public bool IsCalibrating => false;

            public EPauseReason CurrentReason => EPauseReason.UserRequest;

            public void Open(EPauseReason reason = EPauseReason.UserRequest)
            {
                IsOpen = true;
            }

            public void Close()
            {
                IsOpen = false;
            }
        }

        private sealed class FakePauseContext : IPauseMenuContext
        {
            public bool IsHoldingTime { get; set; }

            public bool BlocksUserPause { get; set; }

            public string RestartSceneName { get; set; }
        }
    }
}
