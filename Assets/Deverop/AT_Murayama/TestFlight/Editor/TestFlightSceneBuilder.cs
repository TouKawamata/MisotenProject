using UnityEngine;

namespace AT_Murayama.TestFlight.Editor
{
    // テストフライト（チュートリアル）シーンの骨組みを作るための設定（エディタ専用。実行時には使わない）。
    // Projectウィンドウでこのアセットを選ぶと、インスペクターに作業用のボタンが出る（TestFlightSceneBuilderEditor）。
    //
    // 作り方の方針：本編のシーンを丸ごと複製し、本編専用のもの（CPU・ゴール演出・スタート演出・ギミックなど）を無効にして、
    // コースを直線に作り直す。HUD・カメラ・画面演出・トラッキング入力などのつなぎ方を、本編からそのまま引き継ぐため。
    // 無効にするだけで消さない（必要ならシーン上で手で消す）。
    public sealed class TestFlightSceneBuilder : ScriptableObject
    {
        [Header("シーン")]
        [Tooltip("複製元のシーン（本編）")]
        [SerializeField] private string _sourceScenePath = "Assets/MainScenes/GameScene.unity";

        [Tooltip("作るテストフライトシーンの場所。すでにあるときは上書きしない")]
        [SerializeField] private string _outputScenePath = "Assets/Deverop/AT_Murayama/TestFlight/Scenes/TestFlightScene.unity";

        [Header("RaceManager")]
        [Tooltip("ONなら、RaceManagerのCPUの欄を空にする（NPCは後の工程でチュートリアル用に入れる）")]
        [SerializeField] private bool _clearCpuRacers = true;

        [Tooltip("ONなら、RaceManagerのIntro（スタートの演出）を外す（後の工程でチュートリアルの説明に差し替える）")]
        [SerializeField] private bool _clearIntro = true;

        [Tooltip("RaceManagerのRaceSettingsを、テストフライト専用のコピーに差し替える（本編の設定を書き換えないため）。コピーは下の場所に1回だけ作る")]
        [SerializeField] private bool _useOwnRaceSettings = true;

        [Tooltip("テストフライト専用のRaceSettingsのコピーを置く場所")]
        [SerializeField] private string _raceSettingsOutputPath = "Assets/Deverop/AT_Murayama/TestFlight/Data/TestFlight_RaceSettings.asset";

        [Header("無効にする本編専用のもの（コンポーネントの型の名前）")]
        [Tooltip("この型のコンポーネントが付いたGameObjectを、シーン上で無効（SetActive(false)）にする。RaceManager・Player・Course等を含むGameObjectは安全のため無効にしない")]
        [SerializeField] private string[] _disableComponentTypeNames =
        {
            "CPUManager",
            "DummyRacer",
            "RaceGoalDirection",
            "GoalPresentation",
            "TimelineRaceIntro",
            "RaceStatsCounter",
            "CourseGimmickPlacer",
            "CourseSignboardPlacer",
            "SkyTransitionTrigger",
            "AssetSkyTransitionTrigger"
        };

        [Header("直線コース")]
        [Tooltip("ONなら、今のコースの1つ目の制御点を始点にし、1つ目→2つ目の向き（水平）へまっすぐ伸ばす。OFFなら下の始点と向きを使う")]
        [SerializeField] private bool _useExistingStart = true;

        [Tooltip("始点（ワールド座標）。Use Existing Start が OFF のときだけ使う")]
        [SerializeField] private Vector3 _startPosition = Vector3.zero;

        [Tooltip("向き（Y軸の角度。0＝ワールドの+Z）。Use Existing Start が OFF のときだけ使う")]
        [SerializeField] private float _startYaw = 0f;

        [Tooltip("始点を上下にずらす量（m）。建物などと重なるときに空へ上げる")]
        [SerializeField] private float _heightOffset = 0f;

        [Tooltip("コースの長さ（m）。RaceSettingsのゴール（末尾からの距離）より手前にチュートリアルの全区間が収まるようにする")]
        [SerializeField, Min(100f)] private float _courseLength = TutorialDirector.RecommendedCourseLength;

        [Tooltip("制御点の間隔（m）。直線なので粗くてよい")]
        [SerializeField, Min(10f)] private float _pointSpacing = 100f;

        [Tooltip("ONなら、コースのトンネル（CourseTunnelMesh）の区画（本編の地上・空中の距離で区切ったもの）を空にする")]
        [SerializeField] private bool _clearTunnelSections = true;

        public string SourceScenePath => _sourceScenePath;

        public string OutputScenePath => _outputScenePath;

        public bool ClearCpuRacers => _clearCpuRacers;

        public bool ClearIntro => _clearIntro;

        public bool UseOwnRaceSettings => _useOwnRaceSettings;

        public string RaceSettingsOutputPath => _raceSettingsOutputPath;

        public string[] DisableComponentTypeNames => _disableComponentTypeNames;

        public bool UseExistingStart => _useExistingStart;

        public Vector3 StartPosition => _startPosition;

        public float StartYaw => _startYaw;

        public float HeightOffset => _heightOffset;

        public float CourseLength => _courseLength;

        public float PointSpacing => _pointSpacing;

        public bool ClearTunnelSections => _clearTunnelSections;
    }
}
