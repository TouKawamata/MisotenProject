using System;
using System.Collections.Generic;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアルの移動区間に、障害物（TutorialObstacle）をコースの距離で並べる。
    // 置く場所（距離と塞ぐ側）の一覧だけを持ち、障害物の生成はインスペクターのボタン（エディタ）で行う。生成したものは子のコンテナにまとめる。
    // 実行時は、子の障害物に正面から当たったのがプレイヤーなら PlayerFrontHit を出す（進行役が、どの区間の障害物かを見て失敗にする）。
    public sealed class TutorialObstaclePlacer : MonoBehaviour
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("コースの始点からの距離（m）")]
            public float Distance;

            [Tooltip("塞ぐ側（反対側が通り道）")]
            public ETutorialObstacleSide Side;

            public Entry(float distance, ETutorialObstacleSide side)
            {
                Distance = distance;
                Side = side;
            }
        }

        [Header("参照")]
        [SerializeField] private CourseSpline _courseSpline;
        [SerializeField] private TutorialDirector _director;

        [Tooltip("進行役の区間の番号（0から）。この区間を走っているときに当たったら失敗にする")]
        [SerializeField, Min(0)] private int _sectionIndex;

        [Header("配置")]
        [SerializeField] private List<Entry> _entries = new List<Entry>();

        [Tooltip("塞ぐ幅÷直径（0.5でちょうど半分）")]
        [SerializeField, Range(0.5f, 0.95f)] private float _coverRatio = 0.6f;

        [Tooltip("当たり判定の厚み（m）")]
        [SerializeField, Min(0.1f)] private float _thickness = 2f;

        [Tooltip("生成した障害物をまとめる子の名前。作り直すと中身は消える")]
        [SerializeField] private string _containerName = "_Obstacles";

        [Header("見た目（塞ぐ側ごとの色）")]
        [SerializeField] private Material _leftMaterial;
        [SerializeField] private Material _rightMaterial;
        [SerializeField] private Material _upMaterial;
        [SerializeField] private Material _downMaterial;

        private readonly List<TutorialObstacle> _obstacles = new List<TutorialObstacle>();

        // 子の障害物に、プレイヤーが正面から当たった瞬間。
        public event Action<TutorialObstaclePlacer> PlayerFrontHit;

        public CourseSpline CourseSpline => _courseSpline;

        public TutorialDirector Director => _director;

        public int SectionIndex => _sectionIndex;

        public List<Entry> Entries => _entries;

        public float CoverRatio => _coverRatio;

        public float Thickness => _thickness;

        public string ContainerName => string.IsNullOrEmpty(_containerName) ? "_Obstacles" : _containerName;

        public IReadOnlyList<TutorialObstacle> Obstacles => _obstacles;

        private void Awake()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            GetComponentsInChildren(true, _obstacles);
            foreach (TutorialObstacle obstacle in _obstacles)
            {
                obstacle.FrontHit += OnObstacleFrontHit;
            }
        }

        private void OnDestroy()
        {
            foreach (TutorialObstacle obstacle in _obstacles)
            {
                if (obstacle != null)
                {
                    obstacle.FrontHit -= OnObstacleFrontHit;
                }
            }
        }

        // 子の障害物を出す・隠す（隠している間は当たり判定も無い）。今の区間以外の障害物が、遠くに見えないようにするため。
        // 区間を切り替えるときだけ呼ぶ（障害物は出すときに見た目を作り直すので、毎フレームは呼ばない）。
        public void SetObstaclesVisible(bool visible)
        {
            foreach (TutorialObstacle obstacle in _obstacles)
            {
                if (obstacle != null && obstacle.gameObject.activeSelf != visible)
                {
                    obstacle.gameObject.SetActive(visible);
                }
            }
        }

        // 子の障害物すべての、当たったときのノックバックを切り替える。
        public void SetKnockbackEnabled(bool enabled)
        {
            foreach (TutorialObstacle obstacle in _obstacles)
            {
                if (obstacle != null)
                {
                    obstacle.SetKnockbackEnabled(enabled);
                }
            }
        }

        public Material GetMaterial(ETutorialObstacleSide side)
        {
            switch (side)
            {
                case ETutorialObstacleSide.Right:
                    return _rightMaterial;
                case ETutorialObstacleSide.Up:
                    return _upMaterial;
                case ETutorialObstacleSide.Down:
                    return _downMaterial;
                default:
                    return _leftMaterial;
            }
        }

        private void OnObstacleFrontHit(TutorialObstacle obstacle, IGimmickRacer racer)
        {
            IReadOnlyRacerData data = racer.Data;
            if (data != null && data.IsPlayer)
            {
                PlayerFrontHit?.Invoke(this);
            }
        }
    }
}
