using System;
using UnityEngine;

namespace AT_Murayama.TestFlight
{
    // チュートリアル用の障害物。コースギミックの継承元（CourseGimmickBase）を継承した「体を止める」ギミック。
    // トンネル（円）の断面の片側を、半分より少し大きく塞ぐ（Cover Ratio＝塞ぐ幅÷直径）。反対側が通り道になる。
    //
    // ・当たり判定：このGameObjectのBoxCollider（レイヤーはObstacle）。円の外へはみ出す分は、プレイヤーが円の外に出られないので関係ない。
    // ・見た目：円の一部を切り取った形の板のメッシュを、OnEnableで作る（シーンには保存しない。エディタでも見える）。
    // ・当たったとき：正面（コースの進行方向から）に当たったときだけ FrontHit を出す（側面をかすめただけでは出さない）。
    //   ノックバックがONなら、短いスタン・減速・後ろへの押し出しをかける（暗転しないパターン用。考え方は既存の車両ギミックと同じ）。
    //   体は面に沿って滑らせる（よけない限り前へ進めない）。
    // レーサーとの判定はレーサー側（RacerGimmickSensor）が行い、OnRacerHitを呼ぶ。
    [ExecuteAlways]
    [RequireComponent(typeof(BoxCollider), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class TutorialObstacle : CourseGimmickBase
    {
        [Header("形")]
        [Tooltip("塞ぐ側（反対側が通り道）")]
        [SerializeField] private ETutorialObstacleSide _side = ETutorialObstacleSide.Left;

        [Tooltip("この場所のトンネル半径（m）。配置ツールがコースから入れる")]
        [SerializeField, Min(0.1f)] private float _radius = 15f;

        [Tooltip("塞ぐ幅÷直径。0.5でちょうど半分、0.6なら中心を越えて直径の10%分まで塞ぐ")]
        [SerializeField, Range(0.5f, 0.95f)] private float _coverRatio = 0.6f;

        [Tooltip("当たり判定の厚み（m）。速いので薄すぎないようにする")]
        [SerializeField, Min(0.1f)] private float _thickness = 2f;

        [Tooltip("当たり判定を円の外側へ広げる量（m）。円の縁のすき間をなくすため")]
        [SerializeField, Min(0f)] private float _colliderMargin = 3f;

        [Tooltip("見た目の円弧の分割数")]
        [SerializeField, Range(8, 128)] private int _arcSegments = 48;

        [Header("当たったときの効果（ノックバックがONのときだけ）")]
        [Tooltip("進行役が、移動区間の失敗の扱い（暗転しないパターン）に合わせて切り替える")]
        [SerializeField] private bool _knockbackEnabled;

        [Tooltip("行動できない秒数")]
        [SerializeField, Min(0f)] private float _stunDuration = 0.3f;

        [Tooltip("当たった後の最高速度の倍率")]
        [SerializeField, Range(0f, 1f)] private float _maxSpeedMultiplier = 0.35f;

        [Tooltip("減速の秒数")]
        [SerializeField, Min(0f)] private float _slowDuration = 1f;

        [Tooltip("減速をかける・戻すときのフェードの秒数")]
        [SerializeField, Min(0f)] private float _slowFadeDuration = 0.1f;

        [Tooltip("後ろへ押し戻す距離（m）")]
        [SerializeField, Min(0f)] private float _backPushDistance = 6f;

        [Tooltip("押し戻しにかける秒数")]
        [SerializeField, Min(0.01f)] private float _pushDuration = 0.35f;

        [Header("判定")]
        [Tooltip("正面から当たったとみなす下限（当たった面の向きと進行方向の逆向きの内積）。側面をかすめただけでは数えない")]
        [SerializeField, Range(0f, 1f)] private float _frontHitMinDot = 0.5f;

        [Tooltip("同じレーサーに続けて効果を出さない秒数（当たり続けている間は毎Tick呼ばれるため）")]
        [SerializeField, Min(0f)] private float _hitCooldown = 0.5f;

        private Mesh _mesh;
        private IGimmickRacer _lastHitRacer;
        private float _lastHitTime = float.NegativeInfinity;

        // 正面から当たった瞬間（クールダウン中は出さない）。引数はこの障害物と、当たったレーサー。
        public event Action<TutorialObstacle, IGimmickRacer> FrontHit;

        public override bool IsSolid => true;

        public ETutorialObstacleSide Side => _side;

        public bool KnockbackEnabled => _knockbackEnabled;

        private void OnEnable()
        {
            Rebuild();
        }

        private void OnDisable()
        {
            DestroyMesh();
        }

        private void OnDestroy()
        {
            DestroyMesh();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // OnValidateの中でColliderを変えると警告が出ることがあるので、次の更新で作り直す。
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null && isActiveAndEnabled)
                {
                    Rebuild();
                }
            };
        }
#endif

        // 配置ツールから形を決める。
        public void Configure(ETutorialObstacleSide side, float radius, float coverRatio, float thickness)
        {
            _side = side;
            _radius = Mathf.Max(0.1f, radius);
            _coverRatio = Mathf.Clamp(coverRatio, 0.5f, 0.95f);
            _thickness = Mathf.Max(0.1f, thickness);
            Rebuild();
        }

        public void SetKnockbackEnabled(bool enabled)
        {
            _knockbackEnabled = enabled;
        }

        public void Rebuild()
        {
            ConfigureCollider();
            BuildMesh();
        }

        public override EGimmickBlockResponse OnRacerHit(in GimmickContact contact)
        {
            IGimmickRacer racer = contact.Racer;
            if (racer == null)
            {
                return EGimmickBlockResponse.Slide;
            }

            // 面の向き（障害物の外向き）が進行方向の逆向きに近いときだけ、正面から当たったとみなす。
            bool isFrontHit = -Vector3.Dot(contact.Normal, transform.forward) >= _frontHitMinDot;
            if (!isFrontHit)
            {
                return EGimmickBlockResponse.Slide;
            }

            if (ReferenceEquals(racer, _lastHitRacer) && Time.time - _lastHitTime < _hitCooldown)
            {
                return EGimmickBlockResponse.Slide;
            }

            _lastHitRacer = racer;
            _lastHitTime = Time.time;

            if (_knockbackEnabled && !racer.IsInvincible)
            {
                ApplyKnockback(racer);
            }

            NotifyActivated(racer);
            FrontHit?.Invoke(this, racer);
            return EGimmickBlockResponse.Slide;
        }

        private void ApplyKnockback(IGimmickRacer racer)
        {
            if (_stunDuration > 0f)
            {
                racer.Stun(_stunDuration);
            }

            racer.Effects.SetMaxSpeedMultiplier(this, _maxSpeedMultiplier, _slowDuration, _slowFadeDuration);

            if (_backPushDistance > 0f)
            {
                racer.ApplyForwardPush(-_backPushDistance, _pushDuration);
            }
        }

        // 塞ぐ側の向き（ローカルのx＝コースの右、y＝コースの上）。
        private Vector2 GetSideVector()
        {
            switch (_side)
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

        // 塞ぐ側の端（円の外側＋余白）から、通り道との境目（中心から通り道側へedge）までを箱で覆う。
        private void ConfigureCollider()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
            {
                return;
            }

            box.isTrigger = true;

            Vector2 side = GetSideVector();
            float outer = _radius + _colliderMargin;
            float edge = GetEdgeOffset();
            float along = outer + edge;
            Vector2 center = side * ((outer - edge) * 0.5f);
            bool isHorizontal = Mathf.Abs(side.x) > 0.5f;

            box.center = new Vector3(center.x, center.y, 0f);
            box.size = isHorizontal
                ? new Vector3(along, outer * 2f, _thickness)
                : new Vector3(outer * 2f, along, _thickness);
        }

        // 中心から通り道側へ、どこまで塞ぐか（m）。0.5なら0（ちょうど半分）。
        private float GetEdgeOffset()
        {
            return _radius * (2f * _coverRatio - 1f);
        }

        // 円のうち、塞ぐ側の向きとの内積が -edge 以上の部分（弓形）を、表裏両面の板として作る。
        private void BuildMesh()
        {
            MeshFilter filter = GetComponent<MeshFilter>();
            if (filter == null)
            {
                return;
            }

            if (_mesh == null)
            {
                _mesh = new Mesh { name = "TutorialObstacle (Generated)", hideFlags = HideFlags.DontSave };
            }
            else
            {
                _mesh.Clear();
            }

            Vector2 side = GetSideVector();
            Vector2 perpendicular = new Vector2(-side.y, side.x);
            float edge = GetEdgeOffset();
            float halfAngle = Mathf.Acos(Mathf.Clamp(-edge / _radius, -1f, 1f));
            int segments = Mathf.Max(8, _arcSegments);

            Vector3[] vertices = new Vector3[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(-halfAngle, halfAngle, (float)i / segments);
                Vector2 point = (side * Mathf.Cos(angle) + perpendicular * Mathf.Sin(angle)) * _radius;
                vertices[i] = new Vector3(point.x, point.y, 0f);
            }

            // 弓形は凸なので、端の点から扇形に分ける。表と裏の両方を作る（カリングの設定に関係なく両面から見える）。
            int triangleCount = segments - 1;
            int[] triangles = new int[triangleCount * 6];
            for (int i = 0; i < triangleCount; i++)
            {
                int index = i * 6;
                triangles[index] = 0;
                triangles[index + 1] = i + 1;
                triangles[index + 2] = i + 2;
                triangles[index + 3] = 0;
                triangles[index + 4] = i + 2;
                triangles[index + 5] = i + 1;
            }

            _mesh.vertices = vertices;
            _mesh.triangles = triangles;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            filter.sharedMesh = _mesh;
        }

        private void DestroyMesh()
        {
            if (_mesh == null)
            {
                return;
            }

            MeshFilter filter = GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh == _mesh)
            {
                filter.sharedMesh = null;
            }

            if (Application.isPlaying)
            {
                Destroy(_mesh);
            }
            else
            {
                DestroyImmediate(_mesh);
            }

            _mesh = null;
        }
    }
}
