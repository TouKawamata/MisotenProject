using System;
using UnityEngine;

namespace AT_Murayama.CourseGuideUI
{
    /// <summary>
    /// 進路ガイドUIのビジュアルパターン種別。
    /// 将来パターンを追加する場合は、ここへ項目を追加し CourseGuidePatternCatalog に1件登録する。
    /// </summary>
    public enum CourseGuidePatternType
    {
        [InspectorName("01. バイザー軌道アーク＆収束ブラケット (Visor Arc)")]
        VisorArc = 0,

        [InspectorName("02. フライトディレクター枠＆ピッチラダー (Flight Gate)")]
        FlightGate = 1,

        [InspectorName("03. 周辺視野エッジ光スイープ (Edge Sweep)")]
        EdgeSweep = 2,

        [InspectorName("04. ホログラフィック状況グリフ (Holo Glyph)")]
        HoloGlyph = 3,

        [InspectorName("05. 多層サイバー・シェブロン波 (Cyber Chevron)")]
        CyberChevron = 4,

        [InspectorName("06. ホログラム・プリズムスピア (Prism Spear)")]
        PrismSpear = 5,

        [InspectorName("07. キネティックLEDフェザー・アロー (Pulse Ribbon)")]
        PulseRibbon = 6,

        [InspectorName("08. オービタル・コンパス指針 (Orbital Pointer)")]
        OrbitalPointer = 7,

        [InspectorName("Custom: シェーダー直接指定 (CourseGuideCommon準拠)")]
        CustomShader = 100,

        [InspectorName("Custom: 外部 ICourseGuideVisual 実装")]
        CustomVisual = 101
    }

    /// <summary>
    /// パターンが使用するレイアウト領域種別。
    /// </summary>
    public enum CourseGuidePatternLayout
    {
        /// <summary>人間が位置・サイズを自由調整できる固定配置ボックス内に描画。</summary>
        AnchoredBox = 0,

        /// <summary>画面四辺いっぱいにフィットする全画面オーバーレイ領域に描画。</summary>
        FullScreenEdge = 1
    }

    /// <summary>
    /// 単一方向誘導か、2方向分岐表示か。
    /// </summary>
    public enum CourseGuideDisplayMode
    {
        [InspectorName("片側・単一方向 (Single Direction)")]
        SingleDirection = 0,

        [InspectorName("両ルート分岐 (Split Two-Way)")]
        SplitTwoWay = 1
    }

    /// <summary>
    /// 進路方向（4方向を最優先、斜め・任意角もフォールバック対応）。
    /// </summary>
    public enum CourseGuideDirection
    {
        [InspectorName("右 (Right)")]
        Right = 0,

        [InspectorName("左 (Left)")]
        Left = 1,

        [InspectorName("上 (Up)")]
        Up = 2,

        [InspectorName("下 (Down)")]
        Down = 3,

        [InspectorName("右上 (Up-Right)")]
        UpRight = 4,

        [InspectorName("左上 (Up-Left)")]
        UpLeft = 5,

        [InspectorName("右下 (Down-Right)")]
        DownRight = 6,

        [InspectorName("左下 (Down-Left)")]
        DownLeft = 7,

        [InspectorName("任意角度 (Custom Angle)")]
        CustomAngle = 8
    }

    /// <summary>
    /// ガイドの状況種別（状況グリフや橋の下専用表現の切り替えに使用）。
    /// </summary>
    public enum CourseGuideContextKind
    {
        [InspectorName("汎用方向ガイド (Generic)")]
        Generic = 0,

        [InspectorName("分岐地点 (Branch)")]
        Branch = 1,

        [InspectorName("橋の下くぐり (Underpass / Dive)")]
        Underpass = 2,

        [InspectorName("上越え (Overpass / Climb)")]
        Overpass = 3,

        [InspectorName("急カーブ・旋回 (Turn)")]
        Turn = 4
    }

    /// <summary>
    /// 両ルート分岐表示時にどちら側を強調するか。
    /// </summary>
    public enum CourseGuideHighlightSide
    {
        [InspectorName("強調なし（両側均等）")]
        None = 0,

        [InspectorName("主方向側を強調 (Primary)")]
        Primary = 1,

        [InspectorName("副方向側を強調 (Secondary)")]
        Secondary = 2
    }

    /// <summary>
    /// 自動検出した CourseBranch に対する案内方式。
    /// </summary>
    public enum CourseGuideBranchGuidanceMode
    {
        [InspectorName("片側：分岐側を示す（既定）")]
        BranchSideOnly = 0,

        [InspectorName("片側：本線側を示す")]
        MainSideOnly = 1,

        [InspectorName("両側：両ルート分岐表示（均等）")]
        SplitBothRoutes = 2,

        [InspectorName("両側：分岐側を強調")]
        SplitHighlightBranch = 3,

        [InspectorName("両側：本線側を強調")]
        SplitHighlightMain = 4,

        [InspectorName("表示しない（無効）")]
        Disabled = 5
    }

    /// <summary>
    /// 目標地点の手前でいつ表示開始するかの基準。
    /// </summary>
    public enum CourseGuideTriggerTimingMode
    {
        [InspectorName("固定距離ベース (m手前から表示)")]
        FixedDistance = 0,

        [InspectorName("到達予測時間ベース (秒前から表示・速度連動)")]
        TimeToArrival = 1
    }

    /// <summary>
    /// 視界反転妨害（ViewFlip）を受けている間のガイド挙動。
    /// </summary>
    public enum CourseGuideViewFlipBehavior
    {
        [InspectorName("体の操作方向のまま維持（反転しない）")]
        KeepPhysicalInput = 0,

        [InspectorName("反転したカメラ映像に合わせてUI方向も反転")]
        MatchVisualView = 1,

        [InspectorName("視界反転中はガイドを非表示にする")]
        HideDuringViewFlip = 2
    }

    /// <summary>
    /// 固定配置ボックスの画面基準アンカー。
    /// CustomFreeRect を選ぶとコントローラーが位置を上書きせず、RectTransform を直接ドラッグ調整できる。
    /// </summary>
    public enum CourseGuideScreenAnchor
    {
        [InspectorName("画面上中央 (Top Center - 既定)")]
        TopCenter = 0,

        [InspectorName("画面中央 (Center)")]
        Center = 1,

        [InspectorName("画面下中央 (Bottom Center)")]
        BottomCenter = 2,

        [InspectorName("左上 (Top Left)")]
        TopLeft = 3,

        [InspectorName("右上 (Top Right)")]
        TopRight = 4,

        [InspectorName("左下 (Bottom Left)")]
        BottomLeft = 5,

        [InspectorName("右下 (Bottom Right)")]
        BottomRight = 6,

        [InspectorName("自由配置（RectTransform を直接ドラッグ調整）")]
        CustomFreeRect = 7
    }

    /// <summary>
    /// 矢印・ポインターのクイック基本色プリセット。
    /// </summary>
    public enum CourseGuideColorPreset
    {
        [InspectorName("シアン（SF標準）")]
        Cyan = 0,

        [InspectorName("警告イエロー")]
        WarningYellow = 1,

        [InspectorName("警告オレンジ")]
        WarningAmber = 2,

        [InspectorName("警戒レッド")]
        AlertRed = 3,

        [InspectorName("ネオングリーン")]
        NeonGreen = 4
    }

    /// <summary>
    /// 手動ガイド地点の位置指定方式。
    /// </summary>
    public enum CourseGuidePointPositionMode
    {
        [InspectorName("スプライン距離を直接指定 (m)")]
        SplineDistance = 0,

        [InspectorName("基準 Transform からスプライン最寄り距離へ自動投影")]
        AnchorTransform = 1
    }

    /// <summary>
    /// データ計算層からビジュアル描画層へ毎フレーム渡される純粋な信号構造体（値型・0 GC）。
    /// </summary>
    public struct CourseGuideSignal
    {
        public bool IsActive;
        public float Visibility;
        public float Proximity;
        public CourseGuideDisplayMode DisplayMode;
        public CourseGuideDirection PrimaryDirection;
        public Vector2 PrimaryVector;
        public Vector2 SecondaryVector;
        public CourseGuideContextKind ContextKind;
        public CourseGuideHighlightSide HighlightSide;
        public Color PrimaryColor;
        public Color SecondaryColor;
        public Color WarningColor;
        public float Time;
        public bool IsCardinalPrimary;

        public static CourseGuideSignal CreateInactive(float time)
        {
            return new CourseGuideSignal
            {
                IsActive = false,
                Visibility = 0f,
                Proximity = 0f,
                DisplayMode = CourseGuideDisplayMode.SingleDirection,
                PrimaryDirection = CourseGuideDirection.Right,
                PrimaryVector = Vector2.right,
                SecondaryVector = Vector2.left,
                ContextKind = CourseGuideContextKind.Generic,
                HighlightSide = CourseGuideHighlightSide.None,
                PrimaryColor = new Color(0.25f, 0.92f, 1.0f, 1.0f),
                SecondaryColor = new Color(0.55f, 0.95f, 1.0f, 0.85f),
                WarningColor = new Color(1.0f, 0.58f, 0.14f, 1.0f),
                Time = time,
                IsCardinalPrimary = true
            };
        }
    }

    /// <summary>
    /// 手動でスプライン上に登録する進路ガイド地点（橋の下・任意カーブ等）。
    /// </summary>
    [Serializable]
    public class ManualGuidePoint
    {
        [Tooltip("この地点のガイドを有効にするか")]
        public bool Enabled = true;

        [Tooltip("エディタ整理用のメモ名（ゲーム画面には表示されません）")]
        public string Note = "Bridge Underpass";

        [Tooltip("対象分岐。未設定（null）なら本線（MainSpline）上に配置されます")]
        public CourseBranch TargetBranch;

        [Tooltip("位置の決め方（距離直接指定 または 基準Transformから最寄り距離へ自動投影）")]
        public CourseGuidePointPositionMode PositionMode = CourseGuidePointPositionMode.SplineDistance;

        [Tooltip("対象スプライン上の目標地点距離（m）")]
        [Min(0f)]
        public float TargetDistance = 150f;

        [Tooltip("PositionMode が AnchorTransform のときに参照する橋・目印などの Transform")]
        public Transform AnchorTransform;

        [Tooltip("ONで全体既定の表示開始距離/時間を上書き")]
        public bool UseCustomTiming = false;

        [Tooltip("目標地点の何m手前から表示開始するか（固定距離モード時）")]
        [Min(1f)]
        public float LeadInDistance = 140f;

        [Tooltip("目標地点の何秒前から表示開始するか（到達予測時間モード時）")]
        [Min(0.1f)]
        public float LeadInSeconds = 2.5f;

        [Tooltip("目標地点を通過した後も残す距離（m）。橋の下など通過完了まで見せたい場合に設定")]
        [Min(0f)]
        public float ExitAfterDistance = 15f;

        [Tooltip("片側誘導か両ルート分岐か")]
        public CourseGuideDisplayMode DisplayMode = CourseGuideDisplayMode.SingleDirection;

        [Tooltip("主方向（上下左右を最優先、斜めも任意対応）")]
        public CourseGuideDirection PrimaryDirection = CourseGuideDirection.Down;

        [Tooltip("PrimaryDirection が CustomAngle のときの角度（度。0=右、90=上、180=左、-90=下）")]
        public float CustomPrimaryAngleDeg = 0f;

        [Tooltip("DisplayMode が SplitTwoWay のときの副方向")]
        public CourseGuideDirection SecondaryDirection = CourseGuideDirection.Up;

        [Tooltip("SecondaryDirection が CustomAngle のときの角度（度）")]
        public float CustomSecondaryAngleDeg = 180f;

        [Tooltip("状況種別（橋の下くぐり／分岐／旋回など。状況特化パターンの表現に反映）")]
        public CourseGuideContextKind ContextKind = CourseGuideContextKind.Underpass;

        [Tooltip("両ルート分岐表示時の強調側")]
        public CourseGuideHighlightSide HighlightSide = CourseGuideHighlightSide.None;

        [Tooltip("ONで全体既定カラーを上書き")]
        public bool UseCustomColors = false;

        public Color CustomPrimaryColor = new Color(0.25f, 0.92f, 1.0f, 1.0f);
        public Color CustomWarningColor = new Color(1.0f, 0.58f, 0.14f, 1.0f);

        // 実行時キャッシュ（ドメインリロード対策で非シリアライズ）
        [NonSerialized] public bool HasResolvedDistance;
        [NonSerialized] public float ResolvedDistance;
    }

    /// <summary>
    /// 自動検出された CourseBranch ごとの個別上書き設定。
    /// </summary>
    [Serializable]
    public class BranchGuideOverride
    {
        [Tooltip("上書き対象の CourseBranch")]
        public CourseBranch Branch;

        [Tooltip("ONで全体既定の分岐案内方式を上書き")]
        public bool OverrideGuidanceMode = true;

        [Tooltip("この分岐での案内方式")]
        public CourseGuideBranchGuidanceMode GuidanceMode = CourseGuideBranchGuidanceMode.BranchSideOnly;

        [Tooltip("ONで自動算出した分岐方向を手動指定で上書き")]
        public bool OverrideDirection = false;

        [Tooltip("手動指定する主方向")]
        public CourseGuideDirection ManualPrimaryDirection = CourseGuideDirection.Right;

        [Tooltip("手動指定する副方向（両ルート表示時）")]
        public CourseGuideDirection ManualSecondaryDirection = CourseGuideDirection.Left;

        [Tooltip("ONで全体既定の表示開始距離/時間を上書き")]
        public bool OverrideTiming = false;

        [Min(1f)]
        public float LeadInDistance = 160f;

        [Min(0.1f)]
        public float LeadInSeconds = 2.8f;

        [Tooltip("ONで全体既定カラーを上書き")]
        public bool UseCustomColors = false;

        public Color CustomPrimaryColor = new Color(0.25f, 0.92f, 1.0f, 1.0f);
    }

    /// <summary>
    /// 方向変換・4方向スナップ・視界反転変換の純粋ヘルパー（0 GC）。
    /// </summary>
    public static class CourseGuideDirectionUtility
    {
        private const float InvSqrt2 = 0.70710678f;

        public static bool IsCardinal(CourseGuideDirection direction)
        {
            return direction == CourseGuideDirection.Right
                || direction == CourseGuideDirection.Left
                || direction == CourseGuideDirection.Up
                || direction == CourseGuideDirection.Down;
        }

        public static Vector2 ToVector(CourseGuideDirection direction, float customAngleDeg = 0f)
        {
            switch (direction)
            {
                case CourseGuideDirection.Right:
                    return Vector2.right;
                case CourseGuideDirection.Left:
                    return Vector2.left;
                case CourseGuideDirection.Up:
                    return Vector2.up;
                case CourseGuideDirection.Down:
                    return Vector2.down;
                case CourseGuideDirection.UpRight:
                    return new Vector2(InvSqrt2, InvSqrt2);
                case CourseGuideDirection.UpLeft:
                    return new Vector2(-InvSqrt2, InvSqrt2);
                case CourseGuideDirection.DownRight:
                    return new Vector2(InvSqrt2, -InvSqrt2);
                case CourseGuideDirection.DownLeft:
                    return new Vector2(-InvSqrt2, -InvSqrt2);
                case CourseGuideDirection.CustomAngle:
                {
                    float rad = customAngleDeg * Mathf.Deg2Rad;
                    return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                }
                default:
                    return Vector2.right;
            }
        }

        /// <summary>
        /// 2Dベクトルから方向種別を判定する。4方向に近い角度は優先して4方向へスナップする。
        /// </summary>
        public static CourseGuideDirection ClassifyVector(
            Vector2 rawVector,
            bool snapNearCardinal,
            float cardinalSnapDegrees,
            out Vector2 resolvedVector)
        {
            if (rawVector.sqrMagnitude < 1e-6f)
            {
                resolvedVector = Vector2.right;
                return CourseGuideDirection.Right;
            }

            Vector2 n = rawVector.normalized;
            float angleDeg = Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg;
            float threshold = Mathf.Clamp(cardinalSnapDegrees, 0f, 44f);

            if (snapNearCardinal)
            {
                if (Mathf.Abs(Mathf.DeltaAngle(angleDeg, 0f)) <= threshold)
                {
                    resolvedVector = Vector2.right;
                    return CourseGuideDirection.Right;
                }
                if (Mathf.Abs(Mathf.DeltaAngle(angleDeg, 180f)) <= threshold)
                {
                    resolvedVector = Vector2.left;
                    return CourseGuideDirection.Left;
                }
                if (Mathf.Abs(Mathf.DeltaAngle(angleDeg, 90f)) <= threshold)
                {
                    resolvedVector = Vector2.up;
                    return CourseGuideDirection.Up;
                }
                if (Mathf.Abs(Mathf.DeltaAngle(angleDeg, -90f)) <= threshold)
                {
                    resolvedVector = Vector2.down;
                    return CourseGuideDirection.Down;
                }
            }

            resolvedVector = n;
            if (n.x >= 0f && n.y >= 0f)
            {
                return CourseGuideDirection.UpRight;
            }
            if (n.x < 0f && n.y >= 0f)
            {
                return CourseGuideDirection.UpLeft;
            }
            if (n.x >= 0f && n.y < 0f)
            {
                return CourseGuideDirection.DownRight;
            }
            return CourseGuideDirection.DownLeft;
        }

        public static Vector2 ApplyViewFlip(Vector2 vector, EViewFlip flip)
        {
            if ((flip & EViewFlip.Horizontal) != 0)
            {
                vector.x = -vector.x;
            }
            if ((flip & EViewFlip.Vertical) != 0)
            {
                vector.y = -vector.y;
            }
            return vector;
        }

        public static CourseGuideDirection FlipDirection(CourseGuideDirection direction, EViewFlip flip)
        {
            if (flip == EViewFlip.None)
            {
                return direction;
            }

            if (direction == CourseGuideDirection.CustomAngle)
            {
                return CourseGuideDirection.CustomAngle;
            }

            Vector2 v = ToVector(direction);
            Vector2 flipped = ApplyViewFlip(v, flip);
            return ClassifyVector(flipped, true, 22.5f, out _);
        }
    }
}
