using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>One-click project setup (URP asset, material templates, scene) and build. Runs in batch mode too.</summary>
public static class GutroomSetup
{
    const string Root = "Assets/Gutroom";
    const string ScenePath = Root + "/Gutroom.unity";

    [MenuItem("Gutroom/Setup Project")]
    public static void Setup()
    {
        Directory.CreateDirectory(Root + "/Settings");
        Directory.CreateDirectory(Root + "/Resources/GutroomMats");
        AssetDatabase.Refresh();

        var urp = CreateUrp();
        GraphicsSettings.defaultRenderPipeline = urp;
        int cur = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = urp;
        }
        QualitySettings.SetQualityLevel(cur, false);

        Template("Lit", "Universal Render Pipeline/Lit");
        Template("Normal", "Universal Render Pipeline/Lit");
        Template("Emissive", "Universal Render Pipeline/Lit");
        Template("Transparent", "Universal Render Pipeline/Lit");
        Template("Particle", "Universal Render Pipeline/Particles/Unlit");
        Template("Cutout", "Universal Render Pipeline/Lit");
        Template("Wound", "Gutroom/Wound");
        Template("WoundNormal", "Gutroom/Wound");

        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.productName = "GUTROOM";
        PlayerSettings.companyName = "Gutroom";
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        if (ps.Length > 0)
        {
            var so = new SerializedObject(ps[0]);
            var aih = so.FindProperty("activeInputHandler");
            if (aih != null) { aih.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Gutroom").AddComponent<Gutroom.GameBootstrap>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[Gutroom] setup complete");
    }

    static void Set(SerializedObject so, string name, object v)
    {
        var p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("[Gutroom] URP field not found: " + name); return; }
        switch (v)
        {
            case bool b: p.boolValue = b; break;
            case int i: p.intValue = i; break;
            case float f: p.floatValue = f; break;
        }
    }

    static UniversalRenderPipelineAsset CreateUrp()
    {
        string rdPath = Root + "/Settings/GutroomRenderer.asset", aPath = Root + "/Settings/GutroomURP.asset";
        var rd = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rdPath);
        if (!rd)
        {
            rd = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rd, rdPath);
        }
        var rso = new SerializedObject(rd);
        foreach (var n in new[] { "postProcessData", "m_PostProcessData" })
        {
            var p = rso.FindProperty(n);
            if (p != null && p.objectReferenceValue == null)
            {
                var g = AssetDatabase.FindAssets("t:PostProcessData");
                if (g.Length > 0) p.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(g[0]));
            }
        }
        rso.ApplyModifiedPropertiesWithoutUndo();

        // SSAO renderer feature (class is internal in some URP versions, so go through reflection)
        var ssaoType = typeof(UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
        if (ssaoType != null && !rd.rendererFeatures.Exists(f => f && f.GetType() == ssaoType))
        {
            try
            {
                var f = (ScriptableRendererFeature)ScriptableObject.CreateInstance(ssaoType);
                f.name = "SSAO";
                AssetDatabase.AddObjectToAsset(f, rd);
                rd.rendererFeatures.Add(f);
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out string _, out long lid))
                {
                    var so2 = new SerializedObject(rd);
                    var map = so2.FindProperty("m_RendererFeatureMap");
                    if (map != null)
                    {
                        map.arraySize++;
                        map.GetArrayElementAtIndex(map.arraySize - 1).longValue = lid;
                        so2.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
                EditorUtility.SetDirty(rd);
            }
            catch (System.Exception e) { Debug.LogWarning("[Gutroom] SSAO not added: " + e.Message); }
        }

        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(aPath);
        if (!asset)
        {
            asset = UniversalRenderPipelineAsset.Create(rd);
            AssetDatabase.CreateAsset(asset, aPath);
        }
        var so = new SerializedObject(asset);
        Set(so, "m_SupportsHDR", true);
        Set(so, "m_MSAA", 1);
        Set(so, "m_RenderScale", 1f);
        Set(so, "m_RequireDepthTexture", true);
        Set(so, "m_MainLightShadowsSupported", true);
        Set(so, "m_MainLightShadowmapResolution", 2048);
        Set(so, "m_AdditionalLightsRenderingMode", 1);
        Set(so, "m_AdditionalLightsPerObjectLimit", 8);
        Set(so, "m_AdditionalLightShadowsSupported", true);
        Set(so, "m_AdditionalLightsShadowmapResolution", 4096);
        Set(so, "m_ShadowDistance", 30f);
        Set(so, "m_ShadowCascadeCount", 2);
        Set(so, "m_SoftShadowsSupported", true);
        Set(so, "m_ReflectionProbeBlending", true);
        Set(so, "m_ReflectionProbeBoxProjection", true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        return asset;
    }

    static void Template(string name, string shader)
    {
        string path = Root + "/Resources/GutroomMats/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path)) return;
        var m = new Material(Shader.Find(shader));
        Gutroom.Mats.ConfigureTemplate(m, name);
        AssetDatabase.CreateAsset(m, path);
    }

    /// <summary>Assets the headset mode loads at runtime (a shader nothing else references would be stripped).</summary>
    static void EnsureVRAssets()
    {
        Template("Blit", "Universal Render Pipeline/Unlit");
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Gutroom/Build Windows")]
    public static void BuildWindows()
    {
        EnsureVRAssets();
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = (System.Environment.GetEnvironmentVariable("GUTROOM_OUT") ?? "Builds") + "/Gutroom.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        });
        Debug.Log("[Gutroom] build result: " + r.summary.result + " errors=" + r.summary.totalErrors);
        if (Application.isBatchMode && r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    [MenuItem("Gutroom/Build WebGL")]
    public static void BuildWebGL()
    {
        EnsureVRAssets();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;      // GitHub Pages does not send Content-Encoding for .gz
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
        PlayerSettings.WebGL.nameFilesAsHashes = false;
        PlayerSettings.WebGL.template = "PROJECT:Gutroom";
        PlayerSettings.SetManagedStrippingLevel(UnityEditor.Build.NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/web",
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        });
        Debug.Log("[Gutroom] webgl build result: " + r.summary.result + " errors=" + r.summary.totalErrors + " size=" + r.summary.totalSize);
        if (Application.isBatchMode && r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    [MenuItem("Gutroom/Build Android (phone VR)")]
    public static void BuildAndroid()
    {
        EnsureVRAssets();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        var nt = UnityEditor.Build.NamedBuildTarget.Android;
        PlayerSettings.SetApplicationIdentifier(nt, "com.gutroom.vr");
        PlayerSettings.bundleVersion = "0.1";
        PlayerSettings.Android.bundleVersionCode = 1;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;          // VibrationEffect, Vulkan
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.SetScriptingBackend(nt, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetManagedStrippingLevel(nt, ManagedStrippingLevel.Low);
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.Vulkan, UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = false;
        PlayerSettings.Android.forceInternetPermission = true;                                   // talk to Ollama on the PC
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;                    // Ollama is plain http on the LAN
        PlayerSettings.Android.renderOutsideSafeArea = true;
        PlayerSettings.Android.startInFullscreen = true;
        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
        EditorUserBuildSettings.buildAppBundle = false;
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Builds/android/Gutroom.apk",
            target = BuildTarget.Android,
            options = BuildOptions.None,
        });
        Debug.Log("[Gutroom] android build result: " + r.summary.result + " errors=" + r.summary.totalErrors + " size=" + r.summary.totalSize);
        if (Application.isBatchMode && r.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    [MenuItem("Gutroom/Bake Anatomy")]
    public static void BakeAnatomy()
    {
        foreach (var g in new[] { "male", "female" })
        {
            var rig = Gutroom.Rig.Load(g, true);
            var path = Root + "/Resources/GutroomMH/" + g + "_pieces.bytes";
            System.IO.File.WriteAllBytes(path, rig.WritePieces());
            AssetDatabase.ImportAsset(path);
            Debug.Log("[Gutroom] baked " + rig.Pieces.Count + " organs/bones -> " + path);
        }
    }

    public static void SetupAndBuild()
    {
        Setup();
        BakeAnatomy();
        BuildWindows();
    }
}
