// 开发工具（2026-12-01）：检查 CH_Sprite 各动画剪辑的骨骼覆盖情况，
// 排查"看到老师后一只手消失"——重点看手臂骨骼是否每个动作都驱动、有无 0 缩放。
// 用法：Unity.exe -batchmode -quit -projectPath <p> -executeMethod AnimChannelProbe.Run -logFile <log>
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class AnimChannelProbe
{
    public static void Run()
    {
        const string path = "Assets/Art/IP/CH_Sprite.fbx";
        var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).OrderBy(c => c.name).ToArray();

        foreach (var c in clips)
        {
            var bindings = AnimationUtility.GetCurveBindings(c);
            var sb = new StringBuilder();
            int armCount = 0, scaleZero = 0;
            foreach (var b in bindings)
            {
                var curve = AnimationUtility.GetEditorCurve(c, b);
                float min = 0f, max = 0f;
                int keys = 0;
                if (curve != null && curve.keys.Length > 0)
                {
                    keys = curve.keys.Length;
                    min = curve.keys.Min(k => k.value);
                    max = curve.keys.Max(k => k.value);
                }
                bool isScale = b.propertyName.Contains("Scale");
                if (isScale && max < 0.01f) scaleZero++;

                if (b.path.Contains("Arm") || b.path.Contains("Hand") || b.path.Contains("Shoulder"))
                {
                    armCount++;
                    sb.AppendLine($"    {b.propertyName,-28} {b.path,-46} [{min:F3},{max:F3}] keys={keys}");
                }
            }
            Debug.Log($"[ClipProbe] {c.name} (len={c.length:F2}s loop={c.isLooping}) " +
                      $"绑定总数={bindings.Length} 手臂相关={armCount} 零缩放曲线={scaleZero}\n{sb}");
        }

        // 列出骨骼节点名（方便核对 Hand.L/Hand.R 命名与层级）
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var names = fbx.GetComponentsInChildren<Transform>(true)
            .Select(t => t.name).Where(n =>
                n.Contains("Arm") || n.Contains("Hand") || n.Contains("Shoulder"))
            .Distinct().OrderBy(n => n);
        Debug.Log("[ClipProbe] 手臂/手骨骼节点：" + string.Join(", ", names));

        EditorApplication.Exit(0);
    }
}
