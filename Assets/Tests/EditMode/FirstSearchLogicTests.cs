// Assets/Tests/EditMode/FirstSearchLogicTests.cs
// 首寻漫游纯逻辑单测（2026-12-01 v3：视位相对 + 回中重开 + 事件节奏）：
//   起点在当前视野中心 / 转头后路径跟着当前视线 / 视野移开→回中→重开漫游 /
//   停停飞飞 / 每飞扑一次语音 / 回中到达一次表情 / 语音 10s、表情 15s 兜底 / 房间夹紧。
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class FirstSearchLogicTests
{
    static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f);

    static Bounds BigRoom() => new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(10f, 3f, 10f));

    static FirstSearchLogic Started(Vector3 forward = default, Bounds? room = null)
    {
        var l = new FirstSearchLogic(moveSpeed: 1.5f, radius: 1.0f, holdSeconds: 1.0f,
                                     voiceInterval: 10f, expressionInterval: 15f,
                                     recenterEnterDegrees: 30f, recenterExitDegrees: 10f);
        Vector3 f = forward.sqrMagnitude < 1e-4f ? Vector3.forward : forward.normalized;
        l.Begin(Eye, f, 0f, room ?? BigRoom());
        return l;
    }

    /// <summary>精灵"完美跟手"推进一帧：把上一帧目标当作当前渲染位置（沿路径，不会误触发回中）。</summary>
    static SearchTickResult Step(FirstSearchLogic l, float dt, Vector3 eyePos, Quaternion eyeRot, ref Vector3 sprite)
    {
        var r = l.Tick(dt, eyePos, eyeRot, sprite, true);
        sprite = r.target;
        return r;
    }

    [Test]
    public void Begin_StartsInViewCenter_AndGreetsWithinQuarterSecond()
    {
        var l = Started();
        Assert.IsTrue(l.Active);
        // t=0：眼位正前方约 1m、眼平高度 → 视野正中央
        var p = l.CurrentTarget;
        Assert.AreEqual(0f, p.x, 0.02f);
        Assert.AreEqual(1.0f, p.z, 0.08f);
        Assert.AreEqual(1.6f, p.y, 0.02f);

        var r = l.Tick(0.2f, Eye, Quaternion.identity, p, true);
        Assert.IsTrue(r.active);
        Assert.IsTrue(r.voiceDue, "开场 0.2s 内应有问候语音");
        Assert.AreEqual(0, r.voiceSerial);
        Assert.IsFalse(r.expressionDue);
        Assert.IsFalse(r.recentering);
    }

    [Test]
    public void Roam_IsRelativeToCurrentView_AndTurnsWithTheHead()
    {
        var l = Started();
        Vector3 sprite = l.CurrentTarget;
        for (int i = 0; i < 30 * 4; i++) Step(l, 1f / 30f, Eye, Quaternion.identity, ref sprite);

        // 突然右转 90°：精灵世界位置还没跟上 → 持续偏出视野中心 0.25s 后判定"视野移开"
        Quaternion yawRight = Quaternion.Euler(0f, 90f, 0f);
        Vector3 stale = sprite;
        SearchTickResult r = default;
        for (int i = 0; i < 12; i++) // 0.4s，覆盖 0.25s 去抖
            r = l.Tick(1f / 30f, Eye, yawRight, stale, true);
        Assert.IsTrue(r.recentering, "偏出视野中心超过 30° 且持续 0.25s 应进入回中");
        Vector3 fwdNew = yawRight * Vector3.forward;
        Assert.Less(Vector3.Angle(fwdNew, r.target - Eye), 2f, "回中目标=当前视野正中");
    }

    [Test]
    public void Recenter_FinishesAtCenter_TriggersExpression_ThenRestartsRoam()
    {
        var l = Started();
        Vector3 sprite = l.CurrentTarget;
        for (int i = 0; i < 30 * 4; i++) Step(l, 1f / 30f, Eye, Quaternion.identity, ref sprite);

        Quaternion yawRight = Quaternion.Euler(0f, 90f, 0f);
        Vector3 pos = sprite;
        SearchTickResult r = default;
        for (int i = 0; i < 12; i++)
            r = l.Tick(1f / 30f, Eye, yawRight, pos, true);
        Assert.IsTrue(r.recentering);

        bool finished = false, gotExpression = false;
        for (int i = 0; i < 300 && !finished; i++)
        {
            pos = Vector3.MoveTowards(pos, r.target, 0.08f); // ~2.4 m/s 飞向中心
            r = l.Tick(1f / 30f, Eye, yawRight, pos, true);
            finished |= r.recenterFinished;
            gotExpression |= r.expressionDue;
        }
        Assert.IsTrue(finished, "精灵到视野中心后应结束回中");
        Assert.IsTrue(gotExpression, "回中到达应触发一次表情");

        // 到达后重新开始漫游：先停在正中心
        Vector3 fwdNew = yawRight * Vector3.forward;
        Assert.Less(Vector3.Angle(fwdNew, r.target - Eye), 5f, "重新漫游从视野中心开始");
    }

    [Test]
    public void Wander_StaysInFrontNearEyeLevel()
    {
        var l = Started();
        var wps = l.PreviewWaypoints(24f, 48);
        Assert.GreaterOrEqual(wps.Length, 8);

        for (int i = 0; i < wps.Length; i++)
        {
            var wp = wps[i];
            float dist = new Vector2(wp.x, wp.z).magnitude;
            Assert.GreaterOrEqual(dist, 0.75f, "不能贴脸");
            Assert.LessOrEqual(dist, 1.3f, "不能走远（否则画面里太小）");
            float az = Mathf.Atan2(wp.x, wp.z) * Mathf.Rad2Deg;
            Assert.LessOrEqual(Mathf.Abs(az), 32f, "留在正前方视野中心附近");
            Assert.LessOrEqual(Mathf.Abs(wp.y - 1.6f), 0.06f, "高度应贴着视野中心（眼平 ±4cm）");
        }
        float maxDev = 0f;
        var center = new Vector3(0f, 1.6f, 1.0f);
        foreach (var wp in wps) maxDev = Mathf.Max(maxDev, Vector3.Distance(wp, center));
        Assert.Greater(maxDev, 0.25f, "路径应真的左右前后游走，而不是停在原地");
    }

    [Test]
    public void Tick_StopAndFly_HasStationaryHoldsAndFastBursts()
    {
        var l = Started();
        Vector3 sprite = l.CurrentTarget;
        int holdFrames = 0, moveFrames = 0, flyingFrames = 0;
        float maxStep = 0f;
        Vector3 prev = l.CurrentTarget;
        for (int i = 0; i < 30 * 15; i++)
        {
            var r = Step(l, 1f / 30f, Eye, Quaternion.identity, ref sprite);
            float step = Vector3.Distance(prev, r.target);
            if (step < 1e-5f) holdFrames++;
            else { moveFrames++; maxStep = Mathf.Max(maxStep, step); }
            if (r.flying) flyingFrames++;
            prev = r.target;
        }
        Assert.Greater(holdFrames, 30 * 15 / 3, "至少 1/3 时间停在路径点上（停停飞飞）");
        Assert.Greater(moveFrames, 30 * 2, "应有明显的飞扑段");
        Assert.Greater(flyingFrames, 30 * 2, "flying 标志应覆盖飞扑段");
        Assert.Greater(maxStep, 0.025f, "飞扑段单帧位移应明显大于匀速慢飘（>0.75 m/s）");
    }

    [Test]
    public void Voice_PlaysOnEveryFlyDart_WithRotatingSerial()
    {
        var l = Started();
        Vector3 sprite = l.CurrentTarget;
        var serials = new List<int>();
        float lastVoiceAt = -1f;
        for (int i = 0; i < 30 * 12; i++)
        {
            float t = (i + 1) / 30f;
            var r = Step(l, 1f / 30f, Eye, Quaternion.identity, ref sprite);
            if (!r.voiceDue) continue;
            serials.Add(r.voiceSerial);
            lastVoiceAt = t;
        }
        Assert.GreaterOrEqual(serials.Count, 4, "12 秒内应有开场句 + 多次飞扑语音");
        Assert.AreEqual(0, serials[0], "开场问候是第 0 句");
        for (int i = 1; i < serials.Count; i++)
            Assert.AreEqual(serials[i - 1] + 1, serials[i], "语音序号必须递增轮换，不能重复同一句");
        Assert.Less(lastVoiceAt, 12f);
    }

    [Test]
    public void Expression_FallbackEvery15Seconds_WhenNoRecenter()
    {
        var l = Started();
        Vector3 sprite = l.CurrentTarget;
        int expressions = 0;
        float at = -1f;
        for (int i = 0; i < 30 * 16; i++)
        {
            var r = Step(l, 1f / 30f, Eye, Quaternion.identity, ref sprite);
            if (r.expressionDue) { expressions++; at = (i + 1) / 30f; }
        }
        Assert.AreEqual(1, expressions, "16 秒内应只有 15s 兜底那一次表情");
        Assert.Greater(at, 14.5f);
        Assert.Less(at, 15.8f);
    }

    [Test]
    public void Target_StaysInsideRoomBounds()
    {
        var room = new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(6f, 3f, 6f));
        var l = Started(room: room);
        foreach (var wp in l.PreviewWaypoints(24f, 24))
        {
            Assert.GreaterOrEqual(wp.x, room.min.x + 0.3f);
            Assert.LessOrEqual(wp.x, room.max.x - 0.3f);
            Assert.GreaterOrEqual(wp.z, room.min.z + 0.3f);
            Assert.LessOrEqual(wp.z, room.max.z - 0.3f);
            Assert.GreaterOrEqual(wp.y, 0.75f);
            Assert.LessOrEqual(wp.y, room.max.y - 0.25f);
        }
    }

    [Test]
    public void SmallRoom_ClampsTargetsInside()
    {
        var room = new Bounds(new Vector3(0f, 1.5f, 0f), new Vector3(1.4f, 2.6f, 1.4f));
        var l = Started(room: room);
        Vector3 sprite = l.CurrentTarget;
        for (int i = 0; i < 30 * 10; i++)
        {
            var r = l.Tick(1f / 30f, Eye, Quaternion.identity, sprite, true);
            sprite = r.target;
            Assert.GreaterOrEqual(r.target.x, room.min.x + 0.3f - 1e-3f);
            Assert.LessOrEqual(r.target.x, room.max.x - 0.3f + 1e-3f);
            Assert.GreaterOrEqual(r.target.z, room.min.z + 0.3f - 1e-3f);
            Assert.LessOrEqual(r.target.z, room.max.z - 0.3f + 1e-3f);
        }
    }

    [Test]
    public void Stop_EndsMovementAndEvents()
    {
        var l = Started();
        Assert.IsTrue(l.Active);
        Assert.IsTrue(l.Tick(0.2f, Eye, Quaternion.identity).active);
        l.Stop();
        Assert.IsFalse(l.Active);
        var r = l.Tick(5f, Eye, Quaternion.identity);
        Assert.IsFalse(r.active);
        Assert.IsFalse(r.voiceDue);
        Assert.IsFalse(r.expressionDue);
    }

    [Test]
    public void Forward_OrientationRotatesPattern()
    {
        var l = Started(new Vector3(1f, 0f, 0f));
        float maxX = float.MinValue;
        foreach (var wp in l.PreviewWaypoints(24f, 24)) maxX = Mathf.Max(maxX, wp.x);
        Assert.Greater(maxX, 0.8f, "路径应随孩子初始朝向旋转（前方 +X 有路径点）");
    }
}
