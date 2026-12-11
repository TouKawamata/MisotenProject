using UnityEngine;

namespace AT_Murayama.SpeedRingPostProcess
{
    /// <summary>
    /// 加速リング・減速リング通過時の全画面ポストプロセス演出コントローラー。
    ///
    /// 【配置場所】Player プレハブにのみアタッチ（CPURacer には置かない）。
    /// 【呼び出し口】SpeedRingPresentation から以下のどちらのスタイルでも呼び出せる：
    ///   1. Owner指定 Play / Stop 方式（SpeedLineEffect / RadialBlurEffect と統一）
    ///      - PlaySpeedUp(this, strengthRate) / StopSpeedUp(this)
    ///      - PlaySlowDown(this, strengthRate) / StopSlowDown(this)
    ///   2. 1行呼び出し自動タイマー方式（SpeedRing.Duration をそのまま渡すだけ）
    ///      - PlaySpeedUp(ring.Duration, strengthRate)
    ///      - PlaySlowDown(ring.Duration, strengthRate)
    ///
    /// 【パフォーマンス】
    /// - 0 GC Alloc（Update / Play / Stop すべてヒープ確保なし）。
    /// - 非再生中は Update が 1 行目で早期リターンし、ConditionalFullScreenFeature もパスをスキップするため負荷 0。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpeedRingPostProcessEffect : MonoBehaviour
    {
        public enum ActiveMode
        {
            None = 0,
            Accel = 1,
            Decel = 2
        }

        private struct OwnerEntry
        {
            public object Owner;
            public float Strength;
            public bool HasColors;
            public SpeedRingColorSet Colors;
        }

        private const int MaxOwnerEntries = 8;

        [Header("共通設定")]
        [Tooltip("任意：Profileアセットを割り当てると、インスペクター直書きの代わりにアセット値を使用します")]
        [SerializeField] private SpeedRingPostProcessProfile _profile;

        [Tooltip("加速・減速リングを連続通過したときの優先ルール")]
        [SerializeField] private SpeedRingConflictPolicy _conflictPolicy = SpeedRingConflictPolicy.LatestWins;

        [Tooltip("全体の強さスケール（0〜1）")]
        [Range(0f, 1f)]
        [SerializeField] private float _masterStrength = 1f;

        [Header("時間・フェード設定")]
        [Tooltip("リング通過時に最大強度へ立ち上がる秒数（短くすると通過手応えが鋭くなる）")]
        [Min(0.01f)]
        [SerializeField] private float _attackDuration = 0.08f;

        [Tooltip("効果終了後に 0 へ戻るフェードアウト秒数")]
        [Min(0.01f)]
        [SerializeField] private float _releaseDuration = 0.28f;

        [Tooltip("通過直後のエッジフラッシュ持続秒数")]
        [Min(0.01f)]
        [SerializeField] private float _impactDuration = 0.18f;

        [Tooltip("OFF: Time.deltaTime（ポーズ・ヒットストップに追従・推奨） / ON: unscaledDeltaTime")]
        [SerializeField] private bool _useUnscaledTime = false;

        [Header("加速リングの見た目設定（案A）")]
        [SerializeField] private SpeedRingVisualConfig _accelConfig =
            SpeedRingVisualConfig.CreateDefaultAccel(SpeedRingColorPreset.RingSynced_GreenRed);

        [Header("減速リングの見た目設定（案A）")]
        [SerializeField] private SpeedRingVisualConfig _decelConfig =
            SpeedRingVisualConfig.CreateDefaultDecel(SpeedRingColorPreset.RingSynced_GreenRed);

        // 0 GC Alloc の固定長オーナー管理テーブル
        private readonly OwnerEntry[] _accelOwners = new OwnerEntry[MaxOwnerEntries];
        private int _accelOwnerCount;
        private readonly OwnerEntry[] _decelOwners = new OwnerEntry[MaxOwnerEntries];
        private int _decelOwnerCount;

        // 自動タイマー管理（Duration 指定呼び出し用）
        private float _accelTimer;
        private float _accelTimerStrength;
        private float _decelTimer;
        private float _decelTimerStrength;

        // ランタイム状態
        private ActiveMode _visualMode = ActiveMode.None;
        private ActiveMode _lastTriggeredMode = ActiveMode.None;
        private float _currentStrength;
        private float _impactRemaining;
        private float _animTime;
        private bool _ownsGlobals;

        // 減速の色の差し替え（色を指定した要求を表示しているときだけ true。フェードアウト中も保つ）
        private bool _usesDecelColors;
        private SpeedRingColorSet _decelColors;
        private bool _lastDecelHasColors;

        // --- 読み取り専用ステータス（Editor モニター・単体テスト用） ---
        public ActiveMode CurrentVisualMode => _visualMode;
        public float CurrentStrength => _currentStrength;
        public float CurrentImpact => GetNormalizedImpact();
        public float AccelRemainingTime => _accelTimer;
        public float DecelRemainingTime => _decelTimer;
        public bool IsPlaying => _ownsGlobals || _currentStrength > 0.0001f || _accelTimer > 0f || _decelTimer > 0f || _accelOwnerCount > 0 || _decelOwnerCount > 0;
        public SpeedRingConflictPolicy ConflictPolicy
        {
            get => _conflictPolicy;
            set => _conflictPolicy = value;
        }

        public SpeedRingVisualConfig EffectiveAccelConfig => _profile != null ? _profile.accelConfig : _accelConfig;
        public SpeedRingVisualConfig EffectiveDecelConfig => _profile != null ? _profile.decelConfig : _decelConfig;
        public SpeedRingPostProcessProfile Profile
        {
            get => _profile;
            set => _profile = value;
        }

        private float EffectiveAttackDuration => Mathf.Max(0.01f, _profile != null ? _profile.attackDuration : _attackDuration);
        private float EffectiveReleaseDuration => Mathf.Max(0.01f, _profile != null ? _profile.releaseDuration : _releaseDuration);
        private float EffectiveImpactDuration => Mathf.Max(0.01f, _profile != null ? _profile.impactDuration : _impactDuration);

        private void Awake()
        {
            // 起動時に前のシーン残留値などが残らないよう安全に初期化
            ResetInternalState(clearGlobals: true);
        }

        private void OnDisable()
        {
            if (_ownsGlobals)
            {
                ResetInternalState(clearGlobals: true);
            }
            else
            {
                ResetInternalState(clearGlobals: false);
            }
        }

        private void OnDestroy()
        {
            if (_ownsGlobals)
            {
                SpeedRingPostProcessGlobals.Reset();
                _ownsGlobals = false;
            }
        }

        private void Update()
        {
            if (!IsPlaying)
            {
                return;
            }

            float dt = _useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            Tick(dt);
        }

        // ====================================================================
        // 外部公開API（SpeedRingPresentation からの呼び出し口）
        // ====================================================================

        /// <summary>
        /// 【方式1: Owner指定】加速リング演出を開始。終了時は同じ owner で StopSpeedUp を呼ぶ。
        /// </summary>
        public void PlaySpeedUp(object owner, float strengthRate = 1f)
        {
            if (!isActiveAndEnabled || owner == null)
            {
                return;
            }

            SetOwner(_accelOwners, ref _accelOwnerCount, owner, Mathf.Clamp01(strengthRate));
            OnModeTriggered(ActiveMode.Accel);
        }

        /// <summary>
        /// 【方式1: Owner指定】加速リング演出を終了。
        /// </summary>
        public void StopSpeedUp(object owner)
        {
            if (owner == null)
            {
                return;
            }

            RemoveOwner(_accelOwners, ref _accelOwnerCount, owner);
        }

        /// <summary>
        /// 【方式1: Owner指定】減速リング演出を開始。終了時は同じ owner で StopSlowDown を呼ぶ。
        /// </summary>
        public void PlaySlowDown(object owner, float strengthRate = 1f)
        {
            if (!isActiveAndEnabled || owner == null)
            {
                return;
            }

            SetOwner(_decelOwners, ref _decelOwnerCount, owner, Mathf.Clamp01(strengthRate));
            _lastDecelHasColors = false;
            OnModeTriggered(ActiveMode.Decel);
        }

        /// <summary>
        /// 【方式1: Owner指定・色違い】減速リングの見た目のまま、色だけを差し替えて開始。終了時は同じ owner で StopSlowDown を呼ぶ。
        /// 減速リングと重なったときは、後から始まったほうの色を出し、それが終わると残ったほうの色に戻る。
        /// </summary>
        public void PlaySlowDown(object owner, float strengthRate, in SpeedRingColorSet colors)
        {
            if (!isActiveAndEnabled || owner == null)
            {
                return;
            }

            SetOwner(_decelOwners, ref _decelOwnerCount, owner, Mathf.Clamp01(strengthRate), true, colors);
            _lastDecelHasColors = true;
            OnModeTriggered(ActiveMode.Decel);
        }

        /// <summary>
        /// 【方式1: Owner指定】減速リング演出を終了。
        /// </summary>
        public void StopSlowDown(object owner)
        {
            if (owner == null)
            {
                return;
            }

            RemoveOwner(_decelOwners, ref _decelOwnerCount, owner);
        }

        /// <summary>
        /// 【方式2: 自動タイマー】加速リング演出を duration 秒間再生。
        /// 連続通過時は長い方の残り時間で延長し、通過インパクトフラッシュを再発火する。
        /// </summary>
        public void PlaySpeedUp(float duration, float strengthRate = 1f)
        {
            if (!isActiveAndEnabled || duration <= 0f)
            {
                return;
            }

            _accelTimer = Mathf.Max(_accelTimer, duration);
            _accelTimerStrength = Mathf.Max(_accelTimerStrength, Mathf.Clamp01(strengthRate));
            OnModeTriggered(ActiveMode.Accel);
        }

        /// <summary>
        /// 【方式2: 自動タイマー】減速リング演出を duration 秒間再生。
        /// 連続通過時は長い方の残り時間で延長し、通過インパクトフラッシュを再発火する。
        /// </summary>
        public void PlaySlowDown(float duration, float strengthRate = 1f)
        {
            if (!isActiveAndEnabled || duration <= 0f)
            {
                return;
            }

            _decelTimer = Mathf.Max(_decelTimer, duration);
            _decelTimerStrength = Mathf.Max(_decelTimerStrength, Mathf.Clamp01(strengthRate));
            _lastDecelHasColors = false;
            OnModeTriggered(ActiveMode.Decel);
        }

        /// <summary>
        /// デバッグ・単体再生用（デフォルト1.0秒）。
        /// </summary>
        public void PlaySpeedUp()
        {
            PlaySpeedUp(1.0f, 1.0f);
        }

        /// <summary>
        /// デバッグ・単体再生用（デフォルト1.0秒）。
        /// </summary>
        public void PlaySlowDown()
        {
            PlaySlowDown(1.0f, 1.0f);
        }

        /// <summary>
        /// すべての再生要求を停止する。immediate=true ならフェードせず即座に 0 へ戻す。
        /// </summary>
        public void StopAll(bool immediate = false)
        {
            _accelOwnerCount = 0;
            _decelOwnerCount = 0;
            _accelTimer = 0f;
            _accelTimerStrength = 0f;
            _decelTimer = 0f;
            _decelTimerStrength = 0f;

            if (immediate)
            {
                ResetInternalState(clearGlobals: true);
            }
        }

        /// <summary>
        /// 案Aの推奨初期値と指定カラーパレットへ一括リセットする。
        /// </summary>
        public void ResetToDefault(SpeedRingColorPreset colorPreset = SpeedRingColorPreset.RingSynced_GreenRed)
        {
            _accelConfig = SpeedRingVisualConfig.CreateDefaultAccel(colorPreset);
            _decelConfig = SpeedRingVisualConfig.CreateDefaultDecel(colorPreset);
        }

        /// <summary>
        /// 現在の強度・速度等の調整値を維持したままカラーパレットだけを差し替える。
        /// </summary>
        public void ApplyColorPresetOnly(SpeedRingColorPreset colorPreset)
        {
            SpeedRingVisualConfig.GetPalette(colorPreset, false, out Color av, out Color ap, out Color aa);
            _accelConfig.vignetteColor = av;
            _accelConfig.patternColor = ap;
            _accelConfig.accentColor = aa;

            SpeedRingVisualConfig.GetPalette(colorPreset, true, out Color dv, out Color dp, out Color da);
            _decelConfig.vignetteColor = dv;
            _decelConfig.patternColor = dp;
            _decelConfig.accentColor = da;
        }

        /// <summary>
        /// 決定論的シミュレーション＆自動単体テスト用に1フレーム進めるメソッド。
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime < 0f)
            {
                deltaTime = 0f;
            }

            // 1. 自動タイマー減算
            if (_accelTimer > 0f)
            {
                _accelTimer -= deltaTime;
                if (_accelTimer <= 0f)
                {
                    _accelTimer = 0f;
                    _accelTimerStrength = 0f;
                }
            }

            if (_decelTimer > 0f)
            {
                _decelTimer -= deltaTime;
                if (_decelTimer <= 0f)
                {
                    _decelTimer = 0f;
                    _decelTimerStrength = 0f;
                }
            }

            // 2. 現在有効な要求の強さと優先モードを解決
            float accelReq = GetMaxRequestedStrength(_accelOwners, _accelOwnerCount, _accelTimer > 0f ? _accelTimerStrength : 0f);
            float decelReq = GetMaxRequestedStrength(_decelOwners, _decelOwnerCount, _decelTimer > 0f ? _decelTimerStrength : 0f);

            ActiveMode desiredMode = ResolveDesiredMode(accelReq, decelReq);
            float targetStrength = 0f;
            if (desiredMode == ActiveMode.Accel)
            {
                targetStrength = accelReq * _masterStrength;
                _visualMode = ActiveMode.Accel;
            }
            else if (desiredMode == ActiveMode.Decel)
            {
                targetStrength = decelReq * _masterStrength;
                _visualMode = ActiveMode.Decel;
            }
            else
            {
                targetStrength = 0f;
                // フェードアウト中は直前の _visualMode を保ったまま強度 0 へ落とす
            }

            // 3. 強度エンベロープ補間（立ち上がりは鋭く、引き際は滑らか）
            if (targetStrength > _currentStrength)
            {
                float step = deltaTime / EffectiveAttackDuration;
                _currentStrength = Mathf.MoveTowards(_currentStrength, targetStrength, step);
            }
            else if (targetStrength < _currentStrength)
            {
                float step = deltaTime / EffectiveReleaseDuration;
                _currentStrength = Mathf.MoveTowards(_currentStrength, targetStrength, step);
            }

            // 4. インパクトフラッシュ減衰＆アニメーション時間更新
            if (_impactRemaining > 0f)
            {
                _impactRemaining = Mathf.Max(0f, _impactRemaining - deltaTime);
            }

            _animTime += deltaTime;

            // 5. 完全終了判定＆グローバル変数出力
            if (_currentStrength <= 0.0005f && desiredMode == ActiveMode.None)
            {
                _currentStrength = 0f;
                _impactRemaining = 0f;
                _visualMode = ActiveMode.None;
                if (_ownsGlobals)
                {
                    SpeedRingPostProcessGlobals.Reset();
                    _ownsGlobals = false;
                }
                return;
            }

            PushCurrentVisualToGlobals();
        }

        // ====================================================================
        // 内部ロジック
        // ====================================================================

        private void OnModeTriggered(ActiveMode triggeredMode)
        {
            // 後勝ちルールで逆方向リングを通過した場合は旧タイマーを解除して濁り・戻りを防ぐ
            if (_conflictPolicy == SpeedRingConflictPolicy.LatestWins && _lastTriggeredMode != triggeredMode)
            {
                if (triggeredMode == ActiveMode.Decel)
                {
                    _accelTimer = 0f;
                    _accelTimerStrength = 0f;
                }
                else if (triggeredMode == ActiveMode.Accel)
                {
                    _decelTimer = 0f;
                    _decelTimerStrength = 0f;
                }
            }

            _lastTriggeredMode = triggeredMode;
            _impactRemaining = EffectiveImpactDuration;

            // 最初のフレームから即座にインパクトとモードを反映させる
            ActiveMode resolved = ResolveDesiredMode(
                GetMaxRequestedStrength(_accelOwners, _accelOwnerCount, _accelTimer > 0f ? _accelTimerStrength : 0f),
                GetMaxRequestedStrength(_decelOwners, _decelOwnerCount, _decelTimer > 0f ? _decelTimerStrength : 0f));
            if (resolved != ActiveMode.None)
            {
                _visualMode = resolved;
                // 0→立ち上がり初動をわずかに持ち上げて通過直後の1フレーム目から手応えを出す
                _currentStrength = Mathf.Max(_currentStrength, 0.25f * _masterStrength);
                PushCurrentVisualToGlobals();
            }
        }

        private ActiveMode ResolveDesiredMode(float accelReq, float decelReq)
        {
            bool hasAccel = accelReq > 0.0001f;
            bool hasDecel = decelReq > 0.0001f;

            if (hasAccel && hasDecel)
            {
                switch (_conflictPolicy)
                {
                    case SpeedRingConflictPolicy.SlowDownPriority:
                        return ActiveMode.Decel;
                    case SpeedRingConflictPolicy.SpeedUpPriority:
                        return ActiveMode.Accel;
                    case SpeedRingConflictPolicy.LatestWins:
                    default:
                        return _lastTriggeredMode == ActiveMode.Decel ? ActiveMode.Decel : ActiveMode.Accel;
                }
            }

            if (hasDecel) return ActiveMode.Decel;
            if (hasAccel) return ActiveMode.Accel;
            return ActiveMode.None;
        }

        private void PushCurrentVisualToGlobals()
        {
            if (_visualMode == ActiveMode.None)
            {
                return;
            }

            bool isDecel = _visualMode == ActiveMode.Decel;
            SpeedRingVisualConfig cfg = isDecel ? EffectiveDecelConfig : EffectiveAccelConfig;
            if (isDecel)
            {
                UpdateDecelColors();
                if (_usesDecelColors)
                {
                    cfg.vignetteColor = _decelColors.vignetteColor;
                    cfg.patternColor = _decelColors.patternColor;
                    cfg.accentColor = _decelColors.accentColor;
                }
            }

            // Smoothstep風の心地よいカーブをかけて視覚的な立ち上がり・フェードアウトを上質にする
            float curvedStrength = _currentStrength * _currentStrength * (3f - 2f * _currentStrength);
            float impact = GetNormalizedImpact();

            SpeedRingPostProcessGlobals.Push(in cfg, isDecel, curvedStrength, _animTime, impact);
            _ownsGlobals = true;
        }

        // いま有効な減速の要求から、色を差し替えるかを決める。要求がなくなった後（フェードアウト中）は直前の色のままにする。
        private void UpdateDecelColors()
        {
            bool hasDefault = _decelTimer > 0f;
            int colored = -1;
            for (int i = 0; i < _decelOwnerCount; i++)
            {
                if (_decelOwners[i].HasColors)
                {
                    colored = i;
                }
                else
                {
                    hasDefault = true;
                }
            }

            if (colored < 0 && !hasDefault)
            {
                return;
            }

            _usesDecelColors = colored >= 0 && (_lastDecelHasColors || !hasDefault);
            if (_usesDecelColors)
            {
                _decelColors = _decelOwners[colored].Colors;
            }
        }

        private float GetNormalizedImpact()
        {
            if (_impactRemaining <= 0f)
            {
                return 0f;
            }

            float t = Mathf.Clamp01(_impactRemaining / EffectiveImpactDuration);
            // 急峻に光って素早く引く二次減衰
            return t * t;
        }

        private void ResetInternalState(bool clearGlobals)
        {
            _accelOwnerCount = 0;
            _decelOwnerCount = 0;
            _accelTimer = 0f;
            _accelTimerStrength = 0f;
            _decelTimer = 0f;
            _decelTimerStrength = 0f;
            _visualMode = ActiveMode.None;
            _lastTriggeredMode = ActiveMode.None;
            _currentStrength = 0f;
            _impactRemaining = 0f;
            _usesDecelColors = false;
            _lastDecelHasColors = false;

            if (clearGlobals)
            {
                SpeedRingPostProcessGlobals.Reset();
                _ownsGlobals = false;
            }
        }

        private static void SetOwner(OwnerEntry[] table, ref int count, object owner, float strength, bool hasColors = false, SpeedRingColorSet colors = default)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(table[i].Owner, owner))
                {
                    table[i].Strength = strength;
                    table[i].HasColors = hasColors;
                    table[i].Colors = colors;
                    return;
                }
            }

            if (count < table.Length)
            {
                table[count].Owner = owner;
                table[count].Strength = strength;
                table[count].HasColors = hasColors;
                table[count].Colors = colors;
                count++;
            }
        }

        private static void RemoveOwner(OwnerEntry[] table, ref int count, object owner)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(table[i].Owner, owner))
                {
                    int last = count - 1;
                    table[i] = table[last];
                    table[last].Owner = null;
                    table[last].Strength = 0f;
                    count--;
                    return;
                }
            }
        }

        private static float GetMaxRequestedStrength(OwnerEntry[] table, int count, float timerStrength)
        {
            float max = timerStrength;
            for (int i = 0; i < count; i++)
            {
                if (table[i].Strength > max)
                {
                    max = table[i].Strength;
                }
            }
            return max;
        }
    }
}
