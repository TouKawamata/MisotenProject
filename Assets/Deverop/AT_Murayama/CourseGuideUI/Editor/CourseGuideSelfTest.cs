using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace AT_Murayama.CourseGuideUI.Editor
{
    /// <summary>
    /// CourseGuideUI の自動単体テスト（全10項目）。
    /// CustomEditor のボタンから実行でき、一時生成した GameObject はすべて finally で確実に破棄する。
    /// </summary>
    public static class CourseGuideSelfTest
    {
        public static bool RunAll(out string summary)
        {
            StringBuilder sb = new StringBuilder();
            int passed = 0;
            int total = 0;

            RunCase("01_DirectionClassification_CardinalSnap", TestDirectionClassification, sb, ref passed, ref total);
            RunCase("02_AutoBranchDetection_SingleSideDefault", TestAutoBranchSingleSide, sb, ref passed, ref total);
            RunCase("03_AutoBranchDetection_ForkZoneContinuity", TestAutoBranchForkZoneContinuity, sb, ref passed, ref total);
            RunCase("04_AutoBranchDetection_SplitBothAndHighlight", TestAutoBranchSplitAndHighlight, sb, ref passed, ref total);
            RunCase("05_AutoBranchDetection_MainSideOverride", TestAutoBranchMainSideOverride, sb, ref passed, ref total);
            RunCase("06_ManualPoint_UnderpassDistanceAndExit", TestManualUnderpassDistance, sb, ref passed, ref total);
            RunCase("07_ManualPoint_AnchorTransformProjection", TestManualAnchorTransformProjection, sb, ref passed, ref total);
            RunCase("08_ManualPoint_TimeToArrivalSpeedScaling", TestTimeToArrivalScaling, sb, ref passed, ref total);
            RunCase("09_ViewFlip_ThreeBehaviorModes", TestViewFlipModes, sb, ref passed, ref total);
            RunCase("10_PatternCatalog_And_HierarchyBuild", TestPatternCatalogAndHierarchy, sb, ref passed, ref total);

            bool allPassed = passed == total;
            sb.Insert(0, allPassed
                ? $"PASS ({passed}/{total}) 全テスト合格\n"
                : $"FAIL ({passed}/{total}) 失敗項目あり\n");

            summary = sb.ToString().TrimEnd();
            if (allPassed)
            {
                Debug.Log($"[CourseGuideSelfTest] {summary}");
            }
            else
            {
                Debug.LogError($"[CourseGuideSelfTest] {summary}");
            }

            return allPassed;
        }

        private static void RunCase(string name, Action test, StringBuilder sb, ref int passed, ref int total)
        {
            total++;
            try
            {
                test();
                passed++;
                sb.AppendLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[FAIL] {name}: {ex.Message}");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        // 01: 4方向スナップ優先＆斜めフォールバック検証
        private static void TestDirectionClassification()
        {
            CourseGuideDirection nearRight = CourseGuideDirectionUtility.ClassifyVector(
                new Vector2(0.98f, 0.15f), true, 25f, out Vector2 resolvedRight);
            Assert(nearRight == CourseGuideDirection.Right, $"Expected Right, got {nearRight}");
            Assert(Vector2.Distance(resolvedRight, Vector2.right) < 0.001f, "Expected snapped (1,0)");

            CourseGuideDirection diag = CourseGuideDirectionUtility.ClassifyVector(
                new Vector2(0.707f, 0.707f), true, 25f, out Vector2 resolvedDiag);
            Assert(diag == CourseGuideDirection.UpRight, $"Expected UpRight, got {diag}");
            Assert(resolvedDiag.x > 0.65f && resolvedDiag.y > 0.65f, "Expected normalized diagonal vector");
            Assert(!CourseGuideDirectionUtility.IsCardinal(diag), "Diagonal must not be cardinal");
        }

        // 02: 分岐自動検出（既定：片側・分岐側）＆右分岐の方向自動算出
        private static void TestAutoBranchSingleSide()
        {
            using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: 45f))
            {
                CourseGuideEvaluator evaluator = new CourseGuideEvaluator();
                CourseGuideEvaluationConfig cfg = CreateDefaultConfig();
                cfg.TimingMode = CourseGuideTriggerTimingMode.FixedDistance;
                cfg.DefaultLeadInDistance = 120f;

                CourseGuidePlayerState state = new CourseGuidePlayerState
                {
                    MainDistance = 140f, // Fork at 200m -> 60m before fork
                    ForwardSpeed = 50f,
                    Time = 1f
                };

                CourseGuideSignal sig = evaluator.Evaluate(rig.Network, rig.MainSpline, null, null, in state, in cfg, out _);
                Assert(sig.IsActive, "Branch guide should be active 60m before fork");
                Assert(sig.DisplayMode == CourseGuideDisplayMode.SingleDirection, "Default branch mode must be SingleDirection");
                Assert(sig.PrimaryDirection == CourseGuideDirection.Right, $"Expected Right branch, got {sig.PrimaryDirection}");
                Assert(sig.ContextKind == CourseGuideContextKind.Branch, "ContextKind must be Branch");
                Assert(Mathf.Abs(sig.Proximity - 0.5f) < 0.08f, $"Expected proximity ~0.5, got {sig.Proximity}");
            }
        }

        // 03: ForkZone 突入後も途切れず維持され、RouteCommitted 後に非表示になること
        private static void TestAutoBranchForkZoneContinuity()
        {
            using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: 45f))
            {
                CourseGuideEvaluator evaluator = new CourseGuideEvaluator();
                CourseGuideEvaluationConfig cfg = CreateDefaultConfig();
                cfg.TimingMode = CourseGuideTriggerTimingMode.FixedDistance;
                cfg.DefaultLeadInDistance = 100f;

                float insideForkZoneDist = rig.Branch.ForkDistance + 5f;
                CourseGuidePlayerState inZone = new CourseGuidePlayerState
                {
                    MainDistance = insideForkZoneDist,
                    IsInForkZone = true,
                    CurrentBranch = null,
                    HasCommittedCurrentFork = false,
                    Time = 2f
                };

                CourseGuideSignal sigInZone = evaluator.Evaluate(rig.Network, rig.MainSpline, null, null, in inZone, in cfg, out _);
                Assert(sigInZone.IsActive, "Guide must stay active inside ForkZone before route commit");

                inZone.HasCommittedCurrentFork = true;
                inZone.LastCommittedForkDistance = rig.Branch.ForkDistance;
                CourseGuideSignal sigAfterCommit = evaluator.Evaluate(rig.Network, rig.MainSpline, null, null, in inZone, in cfg, out _);
                Assert(!sigAfterCommit.IsActive, "Guide must hide after RouteCommitted for the same fork");
            }
        }

        // 04: 両ルート分岐表示＆強調側切替・無効上書き
        private static void TestAutoBranchSplitAndHighlight()
        {
            using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: -45f)) // Left branch
            {
                CourseGuideEvaluator evaluator = new CourseGuideEvaluator();
                CourseGuideEvaluationConfig cfg = CreateDefaultConfig();
                cfg.TimingMode = CourseGuideTriggerTimingMode.FixedDistance;
                cfg.DefaultLeadInDistance = 120f;
                cfg.DefaultBranchGuidanceMode = CourseGuideBranchGuidanceMode.SplitHighlightBranch;

                CourseGuidePlayerState state = new CourseGuidePlayerState
                {
                    MainDistance = 150f,
                    Time = 1f
                };

                CourseGuideSignal sig = evaluator.Evaluate(rig.Network, rig.MainSpline, null, null, in state, in cfg, out _);
                Assert(sig.IsActive, "Split guide should be active");
                Assert(sig.DisplayMode == CourseGuideDisplayMode.SplitTwoWay, "Expected SplitTwoWay");
                Assert(sig.PrimaryDirection == CourseGuideDirection.Left, $"Expected Left primary, got {sig.PrimaryDirection}");
                Assert(sig.SecondaryVector.x > 0.5f, "Expected opposite Right secondary vector");
                Assert(sig.HighlightSide == CourseGuideHighlightSide.Primary, "Expected Primary highlight");

                List<BranchGuideOverride> overrides = new List<BranchGuideOverride>
                {
                    new BranchGuideOverride
                    {
                        Branch = rig.Branch,
                        OverrideGuidanceMode = true,
                        GuidanceMode = CourseGuideBranchGuidanceMode.Disabled
                    }
                };
                CourseGuideSignal disabledSig = evaluator.Evaluate(rig.Network, rig.MainSpline, overrides, null, in state, in cfg, out _);
                Assert(!disabledSig.IsActive, "Disabled branch override must suppress guide");
            }
        }

        // 05: 個別上書きで本線側のみ指示
        private static void TestAutoBranchMainSideOverride()
        {
            using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: 45f)) // Right branch -> Main is Left
            {
                CourseGuideEvaluator evaluator = new CourseGuideEvaluator();
                CourseGuideEvaluationConfig cfg = CreateDefaultConfig();
                cfg.TimingMode = CourseGuideTriggerTimingMode.FixedDistance;
                cfg.DefaultLeadInDistance = 120f;

                List<BranchGuideOverride> overrides = new List<BranchGuideOverride>
                {
                    new BranchGuideOverride
                    {
                        Branch = rig.Branch,
                        OverrideGuidanceMode = true,
                        GuidanceMode = CourseGuideBranchGuidanceMode.MainSideOnly
                    }
                };

                CourseGuidePlayerState state = new CourseGuidePlayerState { MainDistance = 150f, Time = 1f };
                CourseGuideSignal sig = evaluator.Evaluate(rig.Network, rig.MainSpline, overrides, null, in state, in cfg, out _);
                Assert(sig.IsActive, "MainSideOnly guide should be active");
                Assert(sig.PrimaryDirection == CourseGuideDirection.Left, $"Expected Left (Main side), got {sig.PrimaryDirection}");
            }
        }

        // 06: 橋の下手動ポイント（距離・余韻・区間外）
        private static void TestManualUnderpassDistance()
        {
            using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: 45f))
            {
                CourseGuideEvaluator evaluator = new CourseGuideEvaluator();
                CourseGuideEvaluationConfig cfg = CreateDefaultConfig();
                cfg.AutoDetectBranches = false;
                cfg.TimingMode = CourseGuideTriggerTimingMode.FixedDistance;

                List<ManualGuidePoint> points = new List<ManualGuidePoint>
                {
                    new ManualGuidePoint
                    {
                        Enabled = true,
                        Note = "Bridge_01",
                        PositionMode = CourseGuidePointPositionMode.SplineDistance,
                        TargetDistance = 300f,
                        UseCustomTiming = true,
                        LeadInDistance = 80f,
                        ExitAfterDistance = 20f,
                        PrimaryDirection = CourseGuideDirection.Down,
                        ContextKind = CourseGuideContextKind.Underpass
                    }
                };

                // 開始前 (210m < 220m)
                CourseGuidePlayerState before = new CourseGuidePlayerState { MainDistance = 210f };
                Assert(!evaluator.Evaluate(null, rig.MainSpline, null, points, in before, in cfg, out _).IsActive, "Should be inactive before lead-in");

                // 接近中 (260m -> proximity 0.5)
                CourseGuidePlayerState approaching = new CourseGuidePlayerState { MainDistance = 260f };
                CourseGuideSignal sig = evaluator.Evaluate(null, rig.MainSpline, null, points, in approaching, in cfg, out _);
                Assert(sig.IsActive, "Should be active while approaching underpass");
                Assert(sig.PrimaryDirection == CourseGuideDirection.Down, "Expected Down");
                Assert(sig.ContextKind == CourseGuideContextKind.Underpass, "Expected Underpass");

                // 通過余韻中 (315m <= 320m)
                CourseGuidePlayerState passing = new CourseGuidePlayerState { MainDistance = 315f };
                Assert(evaluator.Evaluate(null, rig.MainSpline, null, points, in passing, in cfg, out _).IsActive, "Should remain active inside exit margin");

                // 通過完了後 (325m > 320m)
                CourseGuidePlayerState passed = new CourseGuidePlayerState { MainDistance = 325f };
                Assert(!evaluator.Evaluate(null, rig.MainSpline, null, points, in passed, in cfg, out _).IsActive, "Should hide after exit margin");
            }
        }

        // 07: 橋 Transform からの最寄りスプライン距離投影
        private static void TestManualAnchorTransformProjection()
        {
            GameObject bridgeMarker = new GameObject("TempBridgeMarker");
            try
            {
                using (TestCourseRig rig = new TestCourseRig(branchOffsetRight: 45f))
                {
                    // 本線は +Z 方向に 0..600m。Z=350m、少し横へずらした位置に橋を置く
                    bridgeMarker.transform.position = new Vector3(12f, 8f, 350f);

                    ManualGuidePoint point = new ManualGuidePoint
                    {
                        Enabled = true,
                        PositionMode = CourseGuidePointPositionMode.AnchorTransform,
                        AnchorTransform = bridgeMarker.transform,
                        TargetDistance = 0f
                    };

                    bool ok = CourseGuideEvaluator.TryResolveManualPointDistance(rig.MainSpline, point, true, out _, out float dist);
                    Assert(ok, "AnchorTransform projection failed");
                    Assert(Mathf.Abs(dist - 350f) < 2f, $"Expected projected distance ~350m, got {dist:F1}m");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(bridgeMarker);
            }
        }

        // 08: 到達予測時間モードでの速度連動とクランプ
        private static void TestTimeToArrivalScaling()
        {
            float slowLead = CourseGuideEvaluator.ResolveLeadInDistance(
                CourseGuideTriggerTimingMode.TimeToArrival, 150f, 2.5f, 10f, 60f, 240f);
            Assert(Mathf.Abs(slowLead - 60f) < 0.01f, $"Slow speed should clamp to min 60m, got {slowLead}");

            float normalLead = CourseGuideEvaluator.ResolveLeadInDistance(
                CourseGuideTriggerTimingMode.TimeToArrival, 150f, 2.5f, 50f, 60f, 240f);
            Assert(Mathf.Abs(normalLead - 125f) < 0.01f, $"50m/s * 2.5s should be 125m, got {normalLead}");

            float boostLead = CourseGuideEvaluator.ResolveLeadInDistance(
                CourseGuideTriggerTimingMode.TimeToArrival, 150f, 2.5f, 140f, 60f, 240f);
            Assert(Mathf.Abs(boostLead - 240f) < 0.01f, $"Boost speed should clamp to max 240m, got {boostLead}");
        }

        // 09: ViewFlip 3モードの変換検証
        private static void TestViewFlipModes()
        {
            CourseGuideSignal baseSig = CourseGuideSignal.CreateInactive(0f);
            baseSig.IsActive = true;
            baseSig.Visibility = 1f;
            baseSig.PrimaryDirection = CourseGuideDirection.Right;
            baseSig.PrimaryVector = Vector2.right;

            CourseGuideSignal keep = baseSig;
            CourseGuideEvaluator.ApplyViewFlipPolicy(ref keep, EViewFlip.Horizontal, CourseGuideViewFlipBehavior.KeepPhysicalInput);
            Assert(keep.IsActive && keep.PrimaryDirection == CourseGuideDirection.Right, "KeepPhysicalInput must keep Right");

            CourseGuideSignal match = baseSig;
            CourseGuideEvaluator.ApplyViewFlipPolicy(ref match, EViewFlip.Horizontal, CourseGuideViewFlipBehavior.MatchVisualView);
            Assert(match.IsActive && match.PrimaryDirection == CourseGuideDirection.Left && match.PrimaryVector.x < -0.9f,
                "MatchVisualView must flip Right -> Left under Horizontal ViewFlip");

            CourseGuideSignal hidden = baseSig;
            CourseGuideEvaluator.ApplyViewFlipPolicy(ref hidden, EViewFlip.Horizontal, CourseGuideViewFlipBehavior.HideDuringViewFlip);
            Assert(!hidden.IsActive && hidden.Visibility <= 0f, "HideDuringViewFlip must deactivate guide");
        }

        // 10: 全8パターンカタログ＆UI階層構築・CustomFreeRect保護検証
        private static void TestPatternCatalogAndHierarchy()
        {
            Assert(CourseGuidePatternCatalog.BuiltInPatterns.Length >= 8, "Expected at least 8 built-in patterns");
            for (int i = 0; i < CourseGuidePatternCatalog.BuiltInPatterns.Length; i++)
            {
                CourseGuidePatternCatalog.PatternDescriptor desc = CourseGuidePatternCatalog.BuiltInPatterns[i];
                Assert(!string.IsNullOrEmpty(desc.ShaderName), $"Pattern {desc.Type} missing shader name");
            }

            GameObject go = new GameObject("TempCourseGuideUI_Test");
            try
            {
                CourseGuideUIController ctrl = go.AddComponent<CourseGuideUIController>();
                ctrl.BuildOrRepairUI();
                Assert(ctrl.VisualView != null && ctrl.VisualView.HasValidHierarchy, "BuildOrRepairUI must build valid Canvas hierarchy");

                // CustomFreeRect 中は人間が動かした RectTransform を上書きしないこと
                ctrl.ScreenAnchor = CourseGuideScreenAnchor.CustomFreeRect;
                RectTransform container = ctrl.VisualView.AnchoredContainer;
                Vector2 manualPos = new Vector2(123f, -456f);
                container.anchoredPosition = manualPos;
                ctrl.VisualView.ApplyLayout(50, CourseGuideScreenAnchor.CustomFreeRect, Vector2.zero, new Vector2(200f, 200f), 1f);
                Assert(Vector2.Distance(container.anchoredPosition, manualPos) < 0.01f, "CustomFreeRect must preserve user RectTransform position");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        private static CourseGuideEvaluationConfig CreateDefaultConfig()
        {
            return new CourseGuideEvaluationConfig
            {
                AutoDetectBranches = true,
                DefaultBranchGuidanceMode = CourseGuideBranchGuidanceMode.BranchSideOnly,
                BranchGroupTolerance = 15f,
                BranchDirectionProbeDistance = 25f,
                BranchExitAfterDistance = 10f,
                SnapNearCardinalDirections = true,
                CardinalSnapThresholdDegrees = 25f,
                TimingMode = CourseGuideTriggerTimingMode.FixedDistance,
                DefaultLeadInDistance = 120f,
                DefaultLeadInSeconds = 2.5f,
                MinTimeBasedLeadDistance = 60f,
                MaxTimeBasedLeadDistance = 240f,
                ViewFlipBehavior = CourseGuideViewFlipBehavior.KeepPhysicalInput,
                PrimaryColor = Color.cyan,
                SecondaryColor = Color.white,
                WarningColor = Color.yellow
            };
        }

        /// <summary>
        /// テスト用の直線本線（0..600m）と 200m→400m で横へ逸れる分岐をメモリ上に構築・自動破棄するリグ。
        /// </summary>
        private sealed class TestCourseRig : IDisposable
        {
            public readonly GameObject Root;
            public readonly CourseSpline MainSpline;
            public readonly CourseBranch Branch;
            public readonly CourseNetwork Network;

            public TestCourseRig(float branchOffsetRight)
            {
                Root = new GameObject("TempCourseGuideRig");

                GameObject mainGo = new GameObject("MainSpline");
                mainGo.transform.SetParent(Root.transform, false);
                MainSpline = mainGo.AddComponent<CourseSpline>();
                AddSplinePoint(mainGo.transform, "P0", new Vector3(0f, 0f, 0f));
                AddSplinePoint(mainGo.transform, "P1", new Vector3(0f, 0f, 200f));
                AddSplinePoint(mainGo.transform, "P2", new Vector3(0f, 0f, 400f));
                AddSplinePoint(mainGo.transform, "P3", new Vector3(0f, 0f, 600f));
                InvokePrivateMethod(MainSpline, "RebuildSamplesAndCacheHash");

                GameObject branchGo = new GameObject("TestBranch");
                branchGo.transform.SetParent(Root.transform, false);
                CourseSpline branchSpline = branchGo.AddComponent<CourseSpline>();
                AddSplinePoint(branchGo.transform, "B0", new Vector3(0f, 0f, 200f));
                AddSplinePoint(branchGo.transform, "B1", new Vector3(branchOffsetRight, 0f, 270f));
                AddSplinePoint(branchGo.transform, "B2", new Vector3(branchOffsetRight, 0f, 330f));
                AddSplinePoint(branchGo.transform, "B3", new Vector3(0f, 0f, 400f));
                InvokePrivateMethod(branchSpline, "RebuildSamplesAndCacheHash");

                Branch = branchGo.AddComponent<CourseBranch>();
                SetPrivateField(Branch, "_mainSpline", MainSpline);
                Branch.Rebuild();

                GameObject netGo = new GameObject("TestNetwork");
                netGo.transform.SetParent(Root.transform, false);
                Network = netGo.AddComponent<CourseNetwork>();
                SetPrivateField(Network, "_mainSpline", MainSpline);
                SetPrivateField(Network, "_branches", new CourseBranch[] { Branch });
                Network.EnsureBuilt();
            }

            public void Dispose()
            {
                if (Root != null)
                {
                    UnityEngine.Object.DestroyImmediate(Root);
                }
            }

            private static void AddSplinePoint(Transform parent, string name, Vector3 pos)
            {
                GameObject pt = new GameObject(name);
                pt.transform.SetParent(parent, false);
                pt.transform.position = pos;
                pt.AddComponent<CourseSplinePoint>();
            }

            private static void InvokePrivateMethod(object target, string methodName)
            {
                MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
                if (method != null)
                {
                    method.Invoke(target, null);
                }
            }

            private static void SetPrivateField(object target, string fieldName, object value)
            {
                FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
                if (field != null)
                {
                    field.SetValue(target, value);
                }
            }
        }
    }
}
