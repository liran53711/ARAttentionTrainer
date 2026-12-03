// 开发工具（2026-12-01）：逐帧渲染动作序列，排查"一只手不见了"。
// 对 IdleFly / CompanionIdle / Wave 各采样若干时刻渲染 PNG（Builds/ip_seq/<clip>_<t>.png）。
// 用法：Unity.exe -batchmode -quit -projectPath <p> -executeMethod IpAnimSequenceProbe.Run -logFile <log>
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class IpAnimSequenceProbe
{
    const string FbxPath = "Assets/Art/IP/CH_Sprite.fbx";
    const string MatPath = "Assets/Art/IP/Sprite_URP.mat";
    const int Size = 560;

    public static void Run()
    {
        try { RunInner(); }
        catch (Exception e) { Debug.LogError("[IPSeq] 异常：" + e); EditorApplication.Exit(2); }
    }

    static void RunInner()
    {
        string outDir = Path.GetFullPath(Path.Combine("Builds", "ip_seq"));
        Directory.CreateDirectory(outDir);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        var clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__")).ToArray();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
        var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat != null) foreach (var s in smrs) s.sharedMaterial = mat;
        foreach (var s in smrs) s.forceMatrixRecalculationPerRender = true;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.42f, 0.43f, 0.50f);
        AddLight(new Vector3(40f, -35f, 0f), 1.35f, "Key");
        AddLight(new Vector3(15f, 130f, 0f), 0.5f, "Fill");

        var camGO = new GameObject("Cam");
        var cam = camGO.AddComponent<Camera>();
        cam.fieldOfView = 30f; cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.085f, 0.09f, 0.125f);
        cam.nearClipPlane = 0.03f; cam.farClipPlane = 10f;
        camGO.AddComponent<UniversalAdditionalCameraData>();
        cam.transform.position = new Vector3(0.58f, 0.30f, 0.62f);
        cam.transform.LookAt(go.transform.position + new Vector3(0f, 0.02f, 0f));

        var handL = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hand.L");
        var handR = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Hand.R");

        (string clip, float t)[] shots =
        {
            ("IdleFly", 0.0f), ("IdleFly", 0.6f), ("IdleFly", 1.2f), ("IdleFly", 1.8f),
            ("CompanionIdle", 1.0f), ("CompanionIdle", 3.0f), ("CompanionIdle", 5.0f),
            ("Wave", 0.15f), ("Wave", 0.5f), ("Wave", 0.85f),
            ("Point", 0.5f), ("GuideFly", 0.5f),
        };

        foreach (var (name, t) in shots)
        {
            var clip = clips.FirstOrDefault(c => c.name == name);
            if (clip == null) { Debug.LogWarning($"[IPSeq] 缺 {name}"); continue; }
            clip.SampleAnimation(go, t);
            var l = handL != null ? handL.position : Vector3.zero;
            var r = handR != null ? handR.position : Vector3.zero;
            Render(cam, Path.Combine(outDir, $"{name}_t{t:F2}.png"));
            Debug.Log($"[IPSeq] {name}@{t:F2} Hand.L={l.ToString("F3")} Hand.R={r.ToString("F3")}");
        }

        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Debug.Log($"[IPSeq] ✅ 完成，{Directory.GetFiles(outDir, "*.png").Length} 张 → {outDir}");
        EditorApplication.Exit(0);
    }

    static void AddLight(Vector3 euler, float intensity, string name)
    {
        var go = new GameObject(name);
        var li = go.AddComponent<Light>();
        li.type = LightType.Directional; li.intensity = intensity;
        li.color = new Color(1f, 0.98f, 0.94f);
        go.transform.rotation = Quaternion.Euler(euler.x, euler.y, euler.z);
    }

    static void Render(Camera cam, string path)
    {
        var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
        RenderPipeline.SubmitRenderRequest(cam, req);
        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        rt.Release();
        Debug.Log("[IPSeq] 渲染 " + Path.GetFileName(path));
    }
}
