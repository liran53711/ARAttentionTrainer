// Assets/Scripts/Core/FirstSearchLogic.cs
// 首寻漫游 · 纯逻辑（2026-12-01 v3：视位相对 + 回中重开 + 事件节奏）：
//   用户定调：
//   ① 精灵在**当前视野中心**出现，然后左右前后飞（停停飞飞）；
//   ② 视野移开（精灵偏出视野中心超过阈值）→ 先飞回当前视野中心，到达后**重新开始漫游**；
//   ③ 每飞扑一次触发一次语音；飞回视野中心到达时触发一次表情；
//   ④ 其余时间：语音每 10s 兜底一句、表情每 15s 轮换一次。
//   与上一版的根本区别：路径点不再锚定"开始那一刻"的世界坐标，而是**每帧相对当前眼位**
//   （eyePos + eyeRot × 局部偏移），所以孩子转头时精灵仍在视野中央附近；只有转头太快/
//   精灵偏出中心时才进入"回中"阶段，飞回来再重新漫游。
//   局部路径：x = 左右 ±0.25~0.45m，z = 前后 1.0±0.15m，y = 眼平 ±4cm；房间边界仍会夹紧。
using UnityEngine;

public struct SearchTickResult
{
    public bool active;
    public Vector3 target;          // 世界坐标（相对当前眼位）
    public bool flying;             // 飞扑段（驱动层提高跟随限速）
    public bool recentering;        // 正在飞回视野中心
    public bool recenterFinished;   // 本帧刚到达视野中心（重新开始漫游）
    public bool voiceDue;           // 该播一句语音（飞扑开始 / 10s 兜底）
    public int voiceSerial;         // 语音序号（驱动层用它轮换台词）
    public bool expressionDue;      // 该换一次表情（回中到达 / 15s 兜底）
    public int expressionSerial;    // 表情序号（驱动层用它轮换表情）
}

public class FirstSearchLogic
{
    public bool Active { get; private set; }
    public bool IsFlying { get; private set; }
    public bool IsRecentering { get; private set; }
    public Vector3 CurrentTarget { get; private set; }
    public int VoiceCount { get; private set; }
    public int ExpressionCount { get; private set; }
    public float Elapsed { get; private set; }

    // moveSpeed = 飞扑段巡航速度（米/秒）；holdSeconds = 每个路径点停顿基准时长；
    // voiceInterval / expressionInterval = 兜底节奏；recenter* = 回中触发/到达角度。
    readonly float _flySpeed, _baseRadius, _holdSeconds;
    readonly float _voiceInterval, _expressionInterval;
    readonly float _recenterEnterDeg, _recenterExitDeg;

    // 开始时的眼位/朝向：只用于 PreviewWaypoints（真机 Tick 用实时眼位）。
    Vector3 _eye0, _fwd0, _right0;
    float _floorY;
    Bounds _room;

    float _roamT;              // 漫游时钟：回中期间暂停，到达后归零重新开始
    bool _lastWasFlying;
    float _voiceT, _exprT;
    bool _firstVoicePending;
    float _firstVoiceT;
    float _offCenterT;         // 连续偏离视野中心时长（回中判定去抖）

    public FirstSearchLogic(float moveSpeed = 1.5f, float radius = 1.0f,
                            float holdSeconds = 1.0f, float voiceInterval = 10f,
                            float expressionInterval = 15f,
                            float recenterEnterDegrees = 30f, float recenterExitDegrees = 10f)
    {
        _flySpeed = Mathf.Clamp(moveSpeed, 0.3f, 4f);
        _baseRadius = Mathf.Clamp(radius, 0.45f, 1.6f);
        _holdSeconds = Mathf.Clamp(holdSeconds, 0.2f, 3f);
        _voiceInterval = Mathf.Max(1f, voiceInterval);
        _expressionInterval = Mathf.Max(1f, expressionInterval);
        _recenterEnterDeg = Mathf.Clamp(recenterEnterDegrees, 12f, 80f);
        _recenterExitDeg = Mathf.Clamp(recenterExitDegrees, 2f, _recenterEnterDeg - 2f);
    }

    /// <summary>开始搜索。eyePos/eyeForward 是开始瞬间的眼位/朝向；floorY=地板高度；room=房间边界。</summary>
    public void Begin(Vector3 eyePos, Vector3 eyeForward, float floorY, Bounds room)
    {
        Vector3 fwd = new Vector3(eyeForward.x, 0f, eyeForward.z);
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        fwd.Normalize();
        _fwd0 = fwd;
        _right0 = Vector3.Cross(Vector3.up, fwd).normalized;
        _eye0 = eyePos;
        _floorY = floorY;
        _room = room;

        Active = true;
        Elapsed = 0f;
        VoiceCount = 0;
        ExpressionCount = 0;
        _roamT = 0f;
        _lastWasFlying = false;
        _voiceT = 0f;
        _exprT = 0f;
        _firstVoicePending = true;
        _firstVoiceT = 0f;
        IsRecentering = false;
        IsFlying = false;
        CurrentTarget = ClampToRoom(eyePos + fwd * _baseRadius, _room, _floorY);
    }

    /// <summary>每帧推进。eyePos/eyeRot=当前头显眼位；spriteWorldPos=精灵当前渲染位置（回中判定用）。</summary>
    public SearchTickResult Tick(float dt, Vector3 eyePos, Quaternion eyeRot,
                                 Vector3 spriteWorldPos = default, bool spriteValid = false)
    {
        var res = new SearchTickResult();
        if (!Active) return res;
        if (dt < 0f) dt = 0f;
        Elapsed += dt;

        Vector3 fwd = eyeRot * Vector3.forward;
        Vector3 center = ClampToRoom(eyePos + fwd * _baseRadius, _room, _floorY);

        // ── 视野移开判定：精灵相对当前视线偏出太多且持续 0.25s → 进入回中 ──
        //   去抖原因：飞扑/轻微摇头时渲染位置本来就有一点点滞后，瞬时偏角不能当"视野移开"。
        bool hasSprite = spriteValid && (spriteWorldPos - eyePos).sqrMagnitude > 0.09f;
        float offDeg = hasSprite ? Vector3.Angle(fwd, spriteWorldPos - eyePos) : 0f;
        if (!IsRecentering)
        {
            if (hasSprite && offDeg > _recenterEnterDeg) _offCenterT += dt;
            else _offCenterT = 0f;
            if (_offCenterT >= 0.25f)
            {
                IsRecentering = true;
                _offCenterT = 0f;
            }
        }
        else _offCenterT = 0f;

        if (IsRecentering)
        {
            CurrentTarget = center;
            IsFlying = true;
            if (hasSprite && offDeg < _recenterExitDeg)
            {
                IsRecentering = false;
                _roamT = 0f;              // 到达视野中心 → 重新开始漫游
                _lastWasFlying = false;
                res.recenterFinished = true;
                TriggerExpression(ref res); // ② 飞回视野中心到达 → 一次表情
            }
        }
        else
        {
            _roamT += dt;
            Vector3 local = LocalAt(_roamT, out bool flying);
            CurrentTarget = ClampToRoom(eyePos + eyeRot * local, _room, _floorY);
            IsFlying = flying;
            if (flying && !_lastWasFlying) TriggerVoice(ref res); // ① 每飞扑一次 → 一次语音
            _lastWasFlying = flying;
        }

        // ── 开场问候 + 兜底节奏 ──
        _firstVoiceT += dt;
        if (_firstVoicePending && _firstVoiceT >= 0.2f)
        {
            _firstVoicePending = false;
            TriggerVoice(ref res);        // 开场那句（驱动层选 SearchStart）
        }
        _voiceT += dt;
        if (!res.voiceDue && _voiceT >= _voiceInterval)
            TriggerVoice(ref res);        // ③ 其余时间：每 10s 补一句
        if (!IsRecentering)
        {
            _exprT += dt;
            if (!res.expressionDue && _exprT >= _expressionInterval)
                TriggerExpression(ref res); // ③ 其余时间：每 15s 换一次表情
        }

        res.active = true;
        res.target = CurrentTarget;
        res.flying = IsFlying;
        res.recentering = IsRecentering;
        return res;
    }

    void TriggerVoice(ref SearchTickResult res)
    {
        res.voiceDue = true;
        res.voiceSerial = VoiceCount++;
        _voiceT = 0f;
    }

    void TriggerExpression(ref SearchTickResult res)
    {
        res.expressionDue = true;
        res.expressionSerial = ExpressionCount++;
        _exprT = 0f;
    }

    /// <summary>停顿+飞扑路径（局部系，t 为飞船时钟的秒数）：
    ///   0 ~ 开场停顿停在正中；之后 [短促飞行 0.3~0.85s] + [停顿 0.9~1.8×hold] 交替，
    ///   飞行用 smoothstep 缓入缓出（起步/到点都柔和，中段快）。</summary>
    Vector3 LocalAt(float t, out bool flying)
    {
        flying = false;
        Vector3 prev = LocalWaypoint(0);
        if (t <= 0f) return prev;

        float remain = t - Mathf.Max(0.6f, _holdSeconds * 1.2f);
        if (remain <= 0f) return prev;

        for (int k = 1; k < 100000; k++)
        {
            Vector3 cur = LocalWaypoint(k);
            float fly = FlyDuration(prev, cur);
            if (remain < fly)
            {
                flying = true;
                float u = Mathf.Clamp01(remain / fly);
                u = u * u * (3f - 2f * u); // smoothstep：停-飞-停的柔和起落
                return Vector3.Lerp(prev, cur, u);
            }
            remain -= fly;
            float hold = HoldDuration(k);
            if (remain < hold) return cur;
            remain -= hold;
            prev = cur;
        }
        return prev;
    }

    /// <summary>第 idx 个局部路径点（idx=0 = 视野正中）。左右交替 + 前后/高度小幅随机，
    /// 全部夹紧在房间内；高度贴着眼平（±4cm），保证漫游带始终在视野中心。</summary>
    Vector3 LocalWaypoint(int idx)
    {
        if (idx <= 0) return new Vector3(0f, 0f, _baseRadius); // 起点：视野正中

        float side = (idx & 1) == 1 ? 1f : -1f;                    // 右、左、右、左……
        float x = side * Mathf.Lerp(0.25f, 0.45f, Rand01(idx, 1)); // 左右
        if (Rand01(idx, 4) < 0.3f) x *= 0.55f;                     // 偶尔穿插小幅
        float z = _baseRadius + Mathf.Lerp(-0.15f, 0.15f, Rand01(idx, 2)); // 前后
        float y = Mathf.Lerp(-0.04f, 0.04f, Rand01(idx, 3));       // 眼平上下
        return new Vector3(x, y, z);
    }

    float FlyDuration(Vector3 from, Vector3 to)
        => Mathf.Clamp(Vector3.Distance(from, to) / Mathf.Max(0.4f, _flySpeed), 0.30f, 0.85f);

    float HoldDuration(int idx)
        => _holdSeconds * Mathf.Lerp(0.9f, 1.8f, Rand01(idx, 5));

    /// <summary>确定性伪随机（同一 idx 恒返回同一值）：路径可复现、可单测。</summary>
    static float Rand01(int idx, int salt)
    {
        unchecked
        {
            uint x = (uint)idx * 747796405u + (uint)salt * 2891336453u;
            x ^= x >> 16; x *= 0x7feb352du;
            x ^= x >> 15; x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0xFFFFFFu) / 16777215f;
        }
    }

    public void Stop() => Active = false;

    /// <summary>测试/诊断：按开始时的眼位采样世界路径点（不含回中；只读）。</summary>
    public Vector3[] PreviewWaypoints(float duration = 24f, int samples = 16)
    {
        int n = Mathf.Max(2, samples);
        var arr = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 local = LocalAt(duration * i / (n - 1f), out _);
            Vector3 p = _eye0 + _fwd0 * local.z + _right0 * local.x + Vector3.up * local.y;
            arr[i] = ClampToRoom(p, _room, _floorY);
        }
        return arr;
    }

    static Vector3 ClampToRoom(Vector3 p, Bounds room, float floorY)
    {
        const float margin = 0.35f;
        if (room.size.x > 2f * margin + 0.2f)
            p.x = Mathf.Clamp(p.x, room.min.x + margin, room.max.x - margin);
        if (room.size.z > 2f * margin + 0.2f)
            p.z = Mathf.Clamp(p.z, room.min.z + margin, room.max.z - margin);
        float yMin = floorY + 0.75f;
        float yMax = room.max.y - 0.25f;
        if (yMax > yMin) p.y = Mathf.Clamp(p.y, yMin, yMax);
        return p;
    }
}
