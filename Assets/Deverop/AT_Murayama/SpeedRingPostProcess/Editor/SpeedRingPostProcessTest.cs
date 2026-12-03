using System;
using System.Text;
using NUnit.Framework;
using UnityEngine;

namespace AT_Murayama.SpeedRingPostProcess.Editor
{
    /// <summary>
    /// SpeedRingPostProcessEffect（案A専用）の EditMode 自動単体テスト（全10項目）。
    /// Test Runner からも、インスペクターの「🧪 自動単体テスト実行」ボタンからも実行可能。
    /// </summary>
    public sealed class SpeedRingPostProcessTest
    {
        private GameObject _go;
        private SpeedRingPostProcessEffect _effect;

        [SetUp]
        public void SetUp()
        {
            SpeedRingPostProcessGlobals.Reset();
            _go = new GameObject("SpeedRingPostProcessTestObj");
            _effect = _go.AddComponent<SpeedRingPostProcessEffect>();
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null)
            {
                UnityEngine.Object.DestroyImmediate(_go);
                _go = null;
                _effect = null;
            }
            SpeedRingPostProcessGlobals.Reset();
        }

        [Test]
        public void T01_InitialState_IsIdleAndZeroGlobals()
        {
            Assert.IsFalse(_effect.IsPlaying);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.None, _effect.CurrentVisualMode);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T02_DurationSpeedUp_ActivatesAndAutoExpires()
        {
            _effect.PlaySpeedUp(1.0f, 1.0f);
            Assert.IsTrue(_effect.IsPlaying);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Accel, _effect.CurrentVisualMode);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentMode(), 0.001f);

            Simulate(_effect, 0.5f);
            Assert.Greater(SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.9f);

            Simulate(_effect, 1.2f);
            Assert.IsFalse(_effect.IsPlaying);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.None, _effect.CurrentVisualMode);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T03_DurationSlowDown_SetsDecelModeAndAutoExpires()
        {
            _effect.PlaySlowDown(0.8f, 1.0f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Decel, _effect.CurrentVisualMode);
            Assert.AreEqual(1f, SpeedRingPostProcessGlobals.GetCurrentMode(), 0.001f);

            Simulate(_effect, 0.3f);
            Assert.Greater(SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.9f);

            Simulate(_effect, 1.0f);
            Assert.IsFalse(_effect.IsPlaying);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T04_ConsecutiveSameRing_ExtendsDurationAndRetriggersImpact()
        {
            _effect.PlaySpeedUp(1.0f, 1.0f);
            Simulate(_effect, 0.5f);
            Assert.Less(_effect.CurrentImpact, 0.05f);
            Assert.Less(_effect.AccelRemainingTime, 0.6f);

            _effect.PlaySpeedUp(1.2f, 1.0f);
            Assert.Greater(_effect.AccelRemainingTime, 1.15f);
            Assert.Greater(_effect.CurrentImpact, 0.95f);
        }

        [Test]
        public void T05_LatestWins_AccelToDecelSwitchClearsOldTimer()
        {
            _effect.ConflictPolicy = SpeedRingConflictPolicy.LatestWins;
            _effect.PlaySpeedUp(2.0f, 1.0f);
            Simulate(_effect, 0.2f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Accel, _effect.CurrentVisualMode);

            _effect.PlaySlowDown(0.5f, 1.0f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Decel, _effect.CurrentVisualMode);
            Assert.AreEqual(0f, _effect.AccelRemainingTime, 0.0001f);

            Simulate(_effect, 1.2f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.None, _effect.CurrentVisualMode);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T06_OwnerPlayStop_KeepsEffectWhileAnyOwnerActive()
        {
            object ownerA = new object();
            object ownerB = new object();

            _effect.PlaySpeedUp(ownerA, 0.5f);
            _effect.PlaySpeedUp(ownerB, 1.0f);
            Simulate(_effect, 0.3f);
            Assert.Greater(_effect.CurrentStrength, 0.95f);

            _effect.StopSpeedUp(ownerB);
            Simulate(_effect, 0.5f);
            Assert.AreEqual(0.5f, _effect.CurrentStrength, 0.05f);

            _effect.StopSpeedUp(ownerA);
            Simulate(_effect, 0.6f);
            Assert.IsFalse(_effect.IsPlaying);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T07_SlowDownPriority_PrefersDecelWhenBothOwnersActive()
        {
            object accelOwner = new object();
            object decelOwner = new object();
            _effect.ConflictPolicy = SpeedRingConflictPolicy.SlowDownPriority;

            _effect.PlaySpeedUp(accelOwner, 1.0f);
            _effect.PlaySlowDown(decelOwner, 1.0f);
            Simulate(_effect, 0.2f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Decel, _effect.CurrentVisualMode);

            _effect.StopSlowDown(decelOwner);
            Simulate(_effect, 0.1f);
            Assert.AreEqual(SpeedRingPostProcessEffect.ActiveMode.Accel, _effect.CurrentVisualMode);

            _effect.StopSpeedUp(accelOwner);
            Simulate(_effect, 0.6f);
            Assert.IsFalse(_effect.IsPlaying);
        }

        [Test]
        public void T08_ResetAndColorPreset_PreserveValidDirectionAndUpdateColors()
        {
            _effect.ResetToDefault(SpeedRingColorPreset.RingSynced_GreenRed);
            Color greenVig = _effect.EffectiveAccelConfig.vignetteColor;

            _effect.ApplyColorPresetOnly(SpeedRingColorPreset.Plasma_CyanViolet);
            Assert.AreNotEqual(greenVig, _effect.EffectiveAccelConfig.vignetteColor);
            Assert.AreEqual(SpeedRingFlowDirection.Upward, _effect.EffectiveAccelConfig.flowDirection);
            Assert.AreEqual(SpeedRingFlowDirection.Downward, _effect.EffectiveDecelConfig.flowDirection);
        }

        [Test]
        public void T09_OnDisableAndStopAllImmediate_ResetsGlobalsSafely()
        {
            _effect.PlaySlowDown(2.0f, 1.0f);
            Simulate(_effect, 0.2f);
            Assert.Greater(SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.5f);

            _effect.StopAll(immediate: true);
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
            Assert.IsFalse(_effect.IsPlaying);

            _effect.PlaySpeedUp(2.0f, 1.0f);
            Simulate(_effect, 0.2f);
            Assert.Greater(SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.5f);

            _effect.enabled = false;
            Assert.AreEqual(0f, SpeedRingPostProcessGlobals.GetCurrentStrength(), 0.0001f);
        }

        [Test]
        public void T10_AllColorPresets_ProduceValidPatternAParameters()
        {
            foreach (SpeedRingColorPreset c in Enum.GetValues(typeof(SpeedRingColorPreset)))
            {
                SpeedRingVisualConfig acc = SpeedRingVisualConfig.CreateDefaultAccel(c);
                SpeedRingVisualConfig dec = SpeedRingVisualConfig.CreateDefaultDecel(c);

                Assert.AreEqual(SpeedRingFlowDirection.Upward, acc.flowDirection);
                Assert.AreEqual(SpeedRingFlowDirection.Downward, dec.flowDirection);
                Assert.Greater(acc.centerClearRadius, 0.5f);
                Assert.Greater(dec.centerClearRadius, 0.5f);
                Assert.Greater(acc.patternIntensity, 0f);
                Assert.Greater(dec.patternIntensity, 0f);
                Assert.GreaterOrEqual(acc.sideWidth, 0.05f);
                Assert.LessOrEqual(acc.sideWidth, 0.50f);
                Assert.GreaterOrEqual(dec.sideWidth, 0.05f);
                Assert.LessOrEqual(dec.sideWidth, 0.50f);
            }
        }

        private static void Simulate(SpeedRingPostProcessEffect effect, float totalSeconds)
        {
            const float dt = 1f / 60f;
            int steps = Mathf.CeilToInt(totalSeconds / dt);
            for (int i = 0; i < steps; i++)
            {
                effect.Tick(dt);
            }
        }

        /// <summary>
        /// CustomEditor のボタンから全10テストを即時実行するためのランナー。
        /// </summary>
        public static bool RunAllFromInspector(out string summary)
        {
            SpeedRingPostProcessTest suite = new SpeedRingPostProcessTest();
            Action[] tests =
            {
                suite.T01_InitialState_IsIdleAndZeroGlobals,
                suite.T02_DurationSpeedUp_ActivatesAndAutoExpires,
                suite.T03_DurationSlowDown_SetsDecelModeAndAutoExpires,
                suite.T04_ConsecutiveSameRing_ExtendsDurationAndRetriggersImpact,
                suite.T05_LatestWins_AccelToDecelSwitchClearsOldTimer,
                suite.T06_OwnerPlayStop_KeepsEffectWhileAnyOwnerActive,
                suite.T07_SlowDownPriority_PrefersDecelWhenBothOwnersActive,
                suite.T08_ResetAndColorPreset_PreserveValidDirectionAndUpdateColors,
                suite.T09_OnDisableAndStopAllImmediate_ResetsGlobalsSafely,
                suite.T10_AllColorPresets_ProduceValidPatternAParameters
            };

            int passed = 0;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < tests.Length; i++)
            {
                string testName = tests[i].Method.Name;
                try
                {
                    suite.SetUp();
                    tests[i]();
                    passed++;
                }
                catch (Exception ex)
                {
                    sb.AppendLine("FAIL: " + testName + " -> " + ex.Message);
                    Debug.LogError("[SpeedRingPostProcessTest] FAIL: " + testName + "\n" + ex);
                }
                finally
                {
                    suite.TearDown();
                }
            }

            if (passed == tests.Length)
            {
                summary = string.Format("✅ 全 {0}/{1} テスト PASS！（案A状態遷移・連続延長・競合解決・0リセット・全パレット整合性OK）", passed, tests.Length);
                Debug.Log("[SpeedRingPostProcessTest] " + summary);
                return true;
            }

            summary = string.Format("❌ {0}/{1} PASS\n{2}", passed, tests.Length, sb.ToString());
            return false;
        }
    }
}
