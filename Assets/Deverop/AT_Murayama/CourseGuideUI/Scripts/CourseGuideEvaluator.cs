using System.Collections.Generic;
using UnityEngine;

namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// 評価に必要な設定パラメータの読み取り専用スナップショット（値型・0 GC）。
    /// </summary>
    public struct CourseGuideEvaluationConfig
    {
        public bool AutoDetectBranches;
        public CourseGuideBranchGuidanceMode DefaultBranchGuidanceMode;
        public float BranchGroupTolerance;
        public float BranchDirectionProbeDistance;
        public float BranchExitAfterDistance;
        public bool SnapNearCardinalDirections;
        public float CardinalSnapThresholdDegrees;

        public CourseGuideTriggerTimingMode TimingMode;
        public float DefaultLeadInDistance;
        public float DefaultLeadInSeconds;
        public float MinTimeBasedLeadDistance;
        public float MaxTimeBasedLeadDistance;

        public CourseGuideViewFlipBehavior ViewFlipBehavior;

        public Color PrimaryColor;
        public Color SecondaryColor;
        public Color WarningColor;
    }

    /// <summary>
    /// 毎フレームのプレイヤー走行状態スナップショット（値型・0 GC）。
    /// </summary>
    public struct CourseGuidePlayerState
    {
        public float MainDistance;
        public float BranchDistance;
        public CourseBranch CurrentBranch;
        public bool IsInForkZone;
        public float ForwardSpeed;
        public EViewFlip ViewFlip;
        public bool HasCommittedCurrentFork;
        public float LastCommittedForkDistance;
        public float Time;
    }

    /// <summary>
    /// 自動分岐検出・手動スプライン地点評価・ViewFlip変換を行う純粋ロジッククラス（0 GC Alloc・EditModeテスト可能）。
    /// </summary>
    public sealed class CourseGuideEvaluator
    {
        private const float ForkCommitSuppressRadius = 25f;

        // 同一地点分岐のグルーピング用・事前確保バッファ（0 GC）
        private readonly List<CourseBranch> _groupScratch = new List<CourseBranch>(4);

        /// <summary>
        /// 現在のプレイヤー状態から、最も優先度の高い進路ガイド信号を1つ算出する（0 GC）。
        /// </summary>
        public CourseGuideSignal Evaluate(
            CourseNetwork network,
            CourseSpline mainSpline,
            IReadOnlyList<BranchGuideOverride> branchOverrides,
            IReadOnlyList<ManualGuidePoint> manualPoints,
            in CourseGuidePlayerState playerState,
            in CourseGuideEvaluationConfig config,
            out string activeSourceSummary)
        {
            activeSourceSummary = null;
            CourseGuideSignal bestSignal = CourseGuideSignal.CreateInactive(playerState.Time);
            float bestSortKey = float.PositiveInfinity;

            // 1. 自動分岐の走査（本線上 or ForkZone中のみ。すでに分岐確定済みなら本線分岐は出さない）
            if (config.AutoDetectBranches
                && network != null
                && network.MainSpline != null
                && playerState.CurrentBranch == null)
            {
                network.EnsureBuilt();
                IReadOnlyList<CourseBranch> branches = network.Branches;
                EvaluateBranches(
                    network.MainSpline,
                    branches,
                    branchOverrides,
                    in playerState,
                    in config,
                    ref bestSignal,
                    ref bestSortKey,
                    ref activeSourceSummary);
            }

            // 2. 手動スプライン地点の走査（本線・分岐どちらにも対応）
            if (manualPoints != null && manualPoints.Count > 0)
            {
                EvaluateManualPoints(
                    mainSpline != null ? mainSpline : (network != null ? network.MainSpline : null),
                    manualPoints,
                    in playerState,
                    in config,
                    ref bestSignal,
                    ref bestSortKey,
                    ref activeSourceSummary);
            }

            // 3. 視界反転（ViewFlip）変換を最終段で適用
            if (bestSignal.IsActive)
            {
                ApplyViewFlipPolicy(ref bestSignal, playerState.ViewFlip, config.ViewFlipBehavior);
            }

            return bestSignal;
        }

        /// <summary>
        /// 1本の分岐について、本線からどちらの2D方向（Right, Up）へ分かれるかを算出する。
        /// </summary>
        public static Vector2 ComputeBranchSplitVector(
            CourseSpline mainSpline,
            CourseBranch branch,
            float probeDistanceFallback)
        {
            if (mainSpline == null || branch == null || branch.Spline == null || branch.Spline.TotalLength <= 0.01f)
            {
                return Vector2.right;
            }

            float branchLen = branch.Spline.TotalLength;
            float probeOnBranch = branch.ForkZoneEnd > 1f
                ? Mathf.Min(branchLen, branch.ForkZoneEnd)
                : Mathf.Min(branchLen, Mathf.Max(5f, probeDistanceFallback));

            Vector3 branchPos = branch.Spline.EvaluatePositionByDistance(probeOnBranch);
            float mainNearest = mainSpline.FindNearestDistance(branchPos);
            Vector3 mainPos = mainSpline.EvaluatePositionByDistance(mainNearest);
            Vector3 delta = branchPos - mainPos;

            Vector3 mainRight = mainSpline.EvaluateRightByDistance(branch.ForkDistance);
            Vector3 mainUp = mainSpline.EvaluateUpByDistance(branch.ForkDistance);

            Vector2 projected = new Vector2(
                Vector3.Dot(delta, mainRight),
                Vector3.Dot(delta, mainUp));

            if (projected.sqrMagnitude < 1e-4f)
            {
                // 座標差が極小なら接線差分から推定
                Vector3 branchForward = branch.Spline.EvaluateForwardByDistance(Mathf.Min(branchLen, 5f));
                Vector3 mainForward = mainSpline.EvaluateForwardByDistance(branch.ForkDistance);
                Vector3 tangentDelta = branchForward - mainForward;
                projected = new Vector2(
                    Vector3.Dot(tangentDelta, mainRight),
                    Vector3.Dot(tangentDelta, mainUp));
            }

            return projected.sqrMagnitude >= 1e-6f ? projected.normalized : Vector2.right;
        }

        /// <summary>
        /// 手動ポイントの対象距離を解決する（AnchorTransform 時は最寄り距離へ投影）。
        /// </summary>
        public static bool TryResolveManualPointDistance(
            CourseSpline mainSpline,
            ManualGuidePoint point,
            bool forceRefreshAnchor,
            out CourseSpline resolvedSpline,
            out float resolvedDistance)
        {
            resolvedSpline = null;
            resolvedDistance = 0f;

            if (point == null)
            {
                return false;
            }

            resolvedSpline = point.TargetBranch != null ? point.TargetBranch.Spline : mainSpline;
            if (resolvedSpline == null || resolvedSpline.TotalLength <= 0f)
            {
                return false;
            }

            if (point.PositionMode == CourseGuidePointPositionMode.AnchorTransform && point.AnchorTransform != null)
            {
                if (forceRefreshAnchor || !point.HasResolvedDistance)
                {
                    point.ResolvedDistance = resolvedSpline.FindNearestDistance(point.AnchorTransform.position);
                    point.HasResolvedDistance = true;
                }

                resolvedDistance = Mathf.Clamp(point.ResolvedDistance, 0f, resolvedSpline.TotalLength);
                return true;
            }

            resolvedDistance = Mathf.Clamp(point.TargetDistance, 0f, resolvedSpline.TotalLength);
            return true;
        }

        /// <summary>
        /// タイミングモードに応じた表示開始リード距離（m）を算出する。
        /// </summary>
        public static float ResolveLeadInDistance(
            CourseGuideTriggerTimingMode timingMode,
            float leadInDistance,
            float leadInSeconds,
            float forwardSpeed,
            float minTimeLeadDistance,
            float maxTimeLeadDistance)
        {
            if (timingMode == CourseGuideTriggerTimingMode.TimeToArrival)
            {
                float speed = Mathf.Max(1f, forwardSpeed);
                float minD = Mathf.Max(1f, minTimeLeadDistance);
                float maxD = Mathf.Max(minD, maxTimeLeadDistance);
                return Mathf.Clamp(speed * Mathf.Max(0.1f, leadInSeconds), minD, maxD);
            }

            return Mathf.Max(1f, leadInDistance);
        }

        private void EvaluateBranches(
            CourseSpline mainSpline,
            IReadOnlyList<CourseBranch> branches,
            IReadOnlyList<BranchGuideOverride> overrides,
            in CourseGuidePlayerState playerState,
            in CourseGuideEvaluationConfig config,
            ref CourseGuideSignal bestSignal,
            ref float bestSortKey,
            ref string activeSourceSummary)
        {
            if (branches == null || branches.Count == 0)
            {
                return;
            }

            float groupTolerance = Mathf.Max(0f, config.BranchGroupTolerance);
            int index = 0;

            while (index < branches.Count)
            {
                CourseBranch anchor = branches[index];
                index++;

                if (anchor == null || !anchor.IsValid)
                {
                    continue;
                }

                _groupScratch.Clear();
                _groupScratch.Add(anchor);

                // 同一地点から複数分岐が分かれている場合は1グループとしてまとめる
                while (index < branches.Count)
                {
                    CourseBranch next = branches[index];
                    if (next == null || !next.IsValid)
                    {
                        index++;
                        continue;
                    }

                    if (Mathf.Abs(next.ForkDistance - anchor.ForkDistance) <= groupTolerance)
                    {
                        _groupScratch.Add(next);
                        index++;
                    }
                    else
                    {
                        break;
                    }
                }

                BranchGuideOverride ov = FindBranchOverride(overrides, anchor);
                CourseGuideBranchGuidanceMode mode = (ov != null && ov.OverrideGuidanceMode)
                    ? ov.GuidanceMode
                    : config.DefaultBranchGuidanceMode;

                if (mode == CourseGuideBranchGuidanceMode.Disabled)
                {
                    continue;
                }

                float forkDistance = anchor.ForkDistance;
                float forkZoneEndOnMain = anchor.ForkZoneEndOnMain;
                for (int g = 1; g < _groupScratch.Count; g++)
                {
                    forkZoneEndOnMain = Mathf.Max(forkZoneEndOnMain, _groupScratch[g].ForkZoneEndOnMain);
                }

                // この分岐で既にルート確定済みなら表示を終了
                if (playerState.HasCommittedCurrentFork
                    && Mathf.Abs(playerState.LastCommittedForkDistance - forkDistance) <= ForkCommitSuppressRadius)
                {
                    continue;
                }

                float leadDistSetting = (ov != null && ov.OverrideTiming) ? ov.LeadInDistance : config.DefaultLeadInDistance;
                float leadSecSetting = (ov != null && ov.OverrideTiming) ? ov.LeadInSeconds : config.DefaultLeadInSeconds;
                float leadIn = ResolveLeadInDistance(
                    config.TimingMode,
                    leadDistSetting,
                    leadSecSetting,
                    playerState.ForwardSpeed,
                    config.MinTimeBasedLeadDistance,
                    config.MaxTimeBasedLeadDistance);

                float startDist = forkDistance - leadIn;
                float endDist = Mathf.Max(forkZoneEndOnMain, forkDistance + Mathf.Max(0f, config.BranchExitAfterDistance));

                if (playerState.MainDistance < startDist || playerState.MainDistance > endDist)
                {
                    continue;
                }

                float remainingToFork = Mathf.Max(0f, forkDistance - playerState.MainDistance);
                if (remainingToFork >= bestSortKey)
                {
                    continue;
                }

                float proximity = Mathf.Clamp01(1f - remainingToFork / Mathf.Max(1f, leadIn));

                Vector2 primaryVec;
                Vector2 secondaryVec;
                CourseGuideDirection primaryDir;
                CourseGuideDisplayMode displayMode;
                CourseGuideHighlightSide highlightSide;

                if (ov != null && ov.OverrideDirection)
                {
                    primaryDir = ov.ManualPrimaryDirection;
                    primaryVec = CourseGuideDirectionUtility.ToVector(primaryDir);
                    secondaryVec = CourseGuideDirectionUtility.ToVector(ov.ManualSecondaryDirection);
                    ResolveBranchModeFlags(mode, out displayMode, out highlightSide);
                }
                else
                {
                    Vector2 rawBranchVec = ComputeBranchSplitVector(mainSpline, anchor, config.BranchDirectionProbeDistance);
                    Vector2 branchDirVec;
                    CourseGuideDirection branchDirEnum = CourseGuideDirectionUtility.ClassifyVector(
                        rawBranchVec,
                        config.SnapNearCardinalDirections,
                        config.CardinalSnapThresholdDegrees,
                        out branchDirVec);

                    Vector2 mainDirVec = -branchDirVec;
                    CourseGuideDirection mainDirEnum = CourseGuideDirectionUtility.ClassifyVector(
                        mainDirVec,
                        config.SnapNearCardinalDirections,
                        config.CardinalSnapThresholdDegrees,
                        out mainDirVec);

                    // 同一地点に2本目の分岐がある場合は副方向を2本目の分岐方向にする
                    if (_groupScratch.Count >= 2)
                    {
                        Vector2 rawSecond = ComputeBranchSplitVector(mainSpline, _groupScratch[1], config.BranchDirectionProbeDistance);
                        CourseGuideDirectionUtility.ClassifyVector(
                            rawSecond,
                            config.SnapNearCardinalDirections,
                            config.CardinalSnapThresholdDegrees,
                            out mainDirVec);
                    }

                    ResolveBranchModeFlags(mode, out displayMode, out highlightSide);
                    if (mode == CourseGuideBranchGuidanceMode.MainSideOnly)
                    {
                        primaryDir = mainDirEnum;
                        primaryVec = mainDirVec;
                        secondaryVec = branchDirVec;
                    }
                    else
                    {
                        primaryDir = branchDirEnum;
                        primaryVec = branchDirVec;
                        secondaryVec = mainDirVec;
                    }
                }

                bestSortKey = remainingToFork;
                bestSignal = new CourseGuideSignal
                {
                    IsActive = true,
                    Visibility = 1f,
                    Proximity = proximity,
                    DisplayMode = displayMode,
                    PrimaryDirection = primaryDir,
                    PrimaryVector = primaryVec,
                    SecondaryVector = secondaryVec,
                    ContextKind = CourseGuideContextKind.Branch,
                    HighlightSide = highlightSide,
                    PrimaryColor = (ov != null && ov.UseCustomColors) ? ov.CustomPrimaryColor : config.PrimaryColor,
                    SecondaryColor = config.SecondaryColor,
                    WarningColor = config.WarningColor,
                    Time = playerState.Time,
                    IsCardinalPrimary = CourseGuideDirectionUtility.IsCardinal(primaryDir)
                };
                activeSourceSummary = anchor.name;
            }
        }

        private void EvaluateManualPoints(
            CourseSpline mainSpline,
            IReadOnlyList<ManualGuidePoint> manualPoints,
            in CourseGuidePlayerState playerState,
            in CourseGuideEvaluationConfig config,
            ref CourseGuideSignal bestSignal,
            ref float bestSortKey,
            ref string activeSourceSummary)
        {
            for (int i = 0; i < manualPoints.Count; i++)
            {
                ManualGuidePoint point = manualPoints[i];
                if (point == null || !point.Enabled)
                {
                    continue;
                }

                // 本線用ポイントは本線/ForkZone走行時のみ、分岐用ポイントはその分岐走行時のみ評価
                float currentDistance;
                if (point.TargetBranch == null)
                {
                    if (playerState.CurrentBranch != null)
                    {
                        continue;
                    }
                    currentDistance = playerState.MainDistance;
                }
                else
                {
                    if (playerState.CurrentBranch != point.TargetBranch)
                    {
                        continue;
                    }
                    currentDistance = playerState.BranchDistance;
                }

                if (!TryResolveManualPointDistance(mainSpline, point, false, out _, out float targetDistance))
                {
                    continue;
                }

                float leadDistSetting = point.UseCustomTiming ? point.LeadInDistance : config.DefaultLeadInDistance;
                float leadSecSetting = point.UseCustomTiming ? point.LeadInSeconds : config.DefaultLeadInSeconds;
                float leadIn = ResolveLeadInDistance(
                    config.TimingMode,
                    leadDistSetting,
                    leadSecSetting,
                    playerState.ForwardSpeed,
                    config.MinTimeBasedLeadDistance,
                    config.MaxTimeBasedLeadDistance);

                float startDist = targetDistance - leadIn;
                float endDist = targetDistance + Mathf.Max(0f, point.ExitAfterDistance);

                if (currentDistance < startDist || currentDistance > endDist)
                {
                    continue;
                }

                float remaining = Mathf.Max(0f, targetDistance - currentDistance);
                if (remaining >= bestSortKey)
                {
                    continue;
                }

                float proximity = Mathf.Clamp01(1f - remaining / Mathf.Max(1f, leadIn));
                Vector2 primaryVec = CourseGuideDirectionUtility.ToVector(point.PrimaryDirection, point.CustomPrimaryAngleDeg);
                Vector2 secondaryVec = CourseGuideDirectionUtility.ToVector(point.SecondaryDirection, point.CustomSecondaryAngleDeg);

                bestSortKey = remaining;
                bestSignal = new CourseGuideSignal
                {
                    IsActive = true,
                    Visibility = 1f,
                    Proximity = proximity,
                    DisplayMode = point.DisplayMode,
                    PrimaryDirection = point.PrimaryDirection,
                    PrimaryVector = primaryVec,
                    SecondaryVector = secondaryVec,
                    ContextKind = point.ContextKind,
                    HighlightSide = point.DisplayMode == CourseGuideDisplayMode.SplitTwoWay
                        ? point.HighlightSide
                        : CourseGuideHighlightSide.None,
                    PrimaryColor = point.UseCustomColors ? point.CustomPrimaryColor : config.PrimaryColor,
                    SecondaryColor = config.SecondaryColor,
                    WarningColor = point.UseCustomColors ? point.CustomWarningColor : config.WarningColor,
                    Time = playerState.Time,
                    IsCardinalPrimary = CourseGuideDirectionUtility.IsCardinal(point.PrimaryDirection)
                };
                activeSourceSummary = point.Note;
            }
        }

        private static void ResolveBranchModeFlags(
            CourseGuideBranchGuidanceMode mode,
            out CourseGuideDisplayMode displayMode,
            out CourseGuideHighlightSide highlightSide)
        {
            switch (mode)
            {
                case CourseGuideBranchGuidanceMode.SplitBothRoutes:
                    displayMode = CourseGuideDisplayMode.SplitTwoWay;
                    highlightSide = CourseGuideHighlightSide.None;
                    break;

                case CourseGuideBranchGuidanceMode.SplitHighlightBranch:
                    displayMode = CourseGuideDisplayMode.SplitTwoWay;
                    highlightSide = CourseGuideHighlightSide.Primary;
                    break;

                case CourseGuideBranchGuidanceMode.SplitHighlightMain:
                    displayMode = CourseGuideDisplayMode.SplitTwoWay;
                    highlightSide = CourseGuideHighlightSide.Secondary;
                    break;

                default:
                    displayMode = CourseGuideDisplayMode.SingleDirection;
                    highlightSide = CourseGuideHighlightSide.None;
                    break;
            }
        }

        private static BranchGuideOverride FindBranchOverride(
            IReadOnlyList<BranchGuideOverride> overrides,
            CourseBranch branch)
        {
            if (overrides == null || branch == null)
            {
                return null;
            }

            for (int i = 0; i < overrides.Count; i++)
            {
                BranchGuideOverride ov = overrides[i];
                if (ov != null && ov.Branch == branch)
                {
                    return ov;
                }
            }

            return null;
        }

        public static void ApplyViewFlipPolicy(
            ref CourseGuideSignal signal,
            EViewFlip flip,
            CourseGuideViewFlipBehavior behavior)
        {
            if (flip == EViewFlip.None)
            {
                return;
            }

            switch (behavior)
            {
                case CourseGuideViewFlipBehavior.KeepPhysicalInput:
                    return;

                case CourseGuideViewFlipBehavior.MatchVisualView:
                    signal.PrimaryVector = CourseGuideDirectionUtility.ApplyViewFlip(signal.PrimaryVector, flip);
                    signal.SecondaryVector = CourseGuideDirectionUtility.ApplyViewFlip(signal.SecondaryVector, flip);
                    signal.PrimaryDirection = CourseGuideDirectionUtility.FlipDirection(signal.PrimaryDirection, flip);
                    signal.IsCardinalPrimary = CourseGuideDirectionUtility.IsCardinal(signal.PrimaryDirection);
                    return;

                case CourseGuideViewFlipBehavior.HideDuringViewFlip:
                    signal.IsActive = false;
                    signal.Visibility = 0f;
                    return;
            }
        }
    }
}
