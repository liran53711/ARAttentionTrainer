// Assets/Scripts/UI/IpPointAim.cs
// 精灵"手指老师"（2026-11-24）：
//   进入指路状态时，精灵**身体/脸保持面向孩子**，只把右臂（UpperArm.R → Hand.R）
//   旋转到老师锚点方向，让手指指向老师。
//
// 为什么需要它：CH_Sprite.fbx 自带的 Point 动画只沿模型 +Z（正前方）指；
// 以前是让整个模型转向星路/老师，所以手指看起来对；现在模型面向孩子，
// Point 动画就会指向孩子。这里在 Animator 之后覆盖右臂的世界朝向。
//
// 运行顺序：LateUpdate + DefaultExecutionOrder(1001)，保证在 Animator 和
// SpriteExpressionController（1000）之后写骨骼。
using UnityEngine;

[DefaultExecutionOrder(1001)]
public sealed class IpPointAim : MonoBehaviour
{
    [Tooltip("是否启用指向（驱动层在 GuidingBack 且已锁定老师时打开）")]
    public bool active;

    [Tooltip("指向的世界坐标（老师锚点）")]
    public Vector3 targetWorld;

    [Tooltip("单次最大旋转角（度）——防止老师位于身后时整条手臂穿过躯干，手\"消失\"")]
    public float maxDeltaDegrees = 100f;

    [Tooltip("目标在模型身后时，把指向抬向前上方的最小前向/高度分量（模型局部系）")]
    public float minForward = 0.15f;
    public float minUp = 0.35f;

    Transform _upperArm;
    Transform _forearm;
    Transform _hand;
    bool _searched;

    void EnsureBones()
    {
        if (_searched) return;
        _searched = true;

        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "UpperArm.R": _upperArm = t; break;
                case "Forearm.R": _forearm = t; break;
                case "Hand.R": _hand = t; break;
            }
        }

        if (_upperArm == null || (_hand == null && _forearm == null))
        {
            Debug.LogWarning("[PointAim] 找不到右臂骨骼（UpperArm.R / Hand.R），程序化指向关闭", this);
            enabled = false;
        }
    }

    void LateUpdate()
    {
        if (!active) return;
        EnsureBones();
        if (!enabled) return;

        Transform tip = _hand != null ? _hand : _forearm;
        Vector3 shoulder = _upperArm.position;
        Vector3 current = tip.position - shoulder;
        Vector3 desired = targetWorld - shoulder;
        if (current.sqrMagnitude < 1e-6f || desired.sqrMagnitude < 1e-6f) return;

        // ★2026-12-01 用户实测"看到老师后一只手不见了"：
        //   老师常在模型身后，整条右臂被硬转到身后时会穿进躯干/披风，手就看不见了。
        //   ① 目标在身后 → 把指向抬到前上方（宁可指得略偏，也保证手臂在身体外侧可见）；
        //   ② 单次旋转幅度限幅，避免极端姿态把蒙皮翻到体内。
        Vector3 desiredLocal = transform.InverseTransformDirection(desired);
        if (desiredLocal.z < minForward)
        {
            desiredLocal = new Vector3(
                desiredLocal.x,
                Mathf.Max(desiredLocal.y, minUp),
                Mathf.Max(desiredLocal.z, minForward));
            desiredLocal.Normalize();
            desired = transform.TransformDirection(desiredLocal);
        }

        // 世界空间最短弧：整条手臂（前臂/手跟随）转到老师方向。
        // 只改右臂，头部/躯干仍由 IPWorldView 控制为面向孩子。
        Quaternion delta = Quaternion.FromToRotation(current.normalized, desired.normalized);
        delta = Quaternion.RotateTowards(Quaternion.identity, delta, maxDeltaDegrees);
        _upperArm.rotation = delta * _upperArm.rotation;
    }
}
