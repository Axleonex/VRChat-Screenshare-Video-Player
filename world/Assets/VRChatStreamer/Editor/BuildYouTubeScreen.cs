using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDK3.Video.Components.AVPro;
using VRC.Udon;
#if UDON
using System.Threading.Tasks;
using VRC.Editor;
using VRC.SDK3.Editor;
using VRC.SDKBase.Editor;
#endif

namespace VRChatStreamer.Editor
{
    public static class BuildYouTubeScreen
    {
        public const string Folder = "Assets/VRChatStreamer/YouTube";
        public const string ScenePath = Folder + "/Generated/YouTubeScreenTest.unity";
        public const string PrefabPath = Folder + "/Generated/SharedYouTubeScreen.prefab";
        private static readonly Color Ground = Html("17252D");
        private static readonly Color Surface = Html("243B47");
        private static readonly Color Ink = Html("F3F7FA");
        private static readonly Color MutedInk = Html("BBD0DC");
        private static readonly Color Accent = Html("28677F");

        [MenuItem("VRChat Streamer/Build shared YouTube screen")]
        public static void Build()
        {
            if (!File.Exists(Folder + "/SharedYouTubeScreen.cs")) throw new InvalidOperationException("Open the owned VRChatStreamer project.");
            Directory.CreateDirectory(Folder + "/Generated");
            AssetDatabase.Refresh();
            MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(Folder + "/SharedYouTubeScreen.cs");
            if (script == null || script.GetClass() != typeof(SharedYouTubeScreen)) throw new InvalidOperationException("Shared screen script not imported.");
            string programPath = Folder + "/Generated/SharedYouTubeScreenProgram.asset";
            UdonSharpProgramAsset program = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(programPath);
            if (program == null)
            {
                program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = script;
                // Newly generated current-format source needs no legacy script migration.
                program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(program, programPath);
            }
            else if (program.sourceCsScript != script) throw new InvalidOperationException("Existing program has a different owner.");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            UdonSharpProgramAsset.UdonSharpCheckAbsent();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync(new UdonSharp.Compiler.UdonSharpCompileOptions { IsEditorBuild = false });
            Debug.Log("VRChatStreamer YouTube compile diagnostics: lookup=" + (UdonSharpEditorUtility.GetUdonSharpProgramAsset(typeof(SharedYouTubeScreen)) == program) +
                "; compiled=" + program.CompiledVersion + "; script=" + program.ScriptVersion + "; anyErrors=" + UdonSharpProgramAsset.AnyUdonSharpScriptHasError());
            if (UdonSharpProgramAsset.AnyUdonSharpScriptHasError() || program.CompiledVersion != program.ScriptVersion)
                throw new InvalidOperationException("Official Udon compilation failed.");

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new GameObject("SharedYouTubeScreen");
            SharedYouTubeScreen controller = root.AddUdonSharpComponent<SharedYouTubeScreen>();
            VRCAVProVideoPlayer player = root.AddComponent<VRCAVProVideoPlayer>();
            Set(player, "autoPlay", false);
            Set(player, "loop", false);
            Set(player, "EnableAutomaticResync", false);
            Set(player, "maximumResolution", 1080);
            Set(player, "useLowLatency", true);
            controller.videoPlayer = player;

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "OriginalVideoScreen";
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = new Vector3(0, 2.65f, 0);
            quad.transform.localScale = new Vector3(3.2f, 1.8f, 1);
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            Material sdkMaterial = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.vrchat.worlds/Samples/UdonExampleScene/Materials/AVProVideoScreen.mat");
            if (sdkMaterial == null) throw new InvalidOperationException("Official AVPro material unavailable.");
            string materialPath = Folder + "/Generated/SharedScreen.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            { material = new Material(sdkMaterial) { name = "OriginalSharedYouTubeScreen" }; AssetDatabase.CreateAsset(material, materialPath); }
            controller.screenRenderer = quad.GetComponent<Renderer>();
            controller.screenRenderer.sharedMaterial = material;
            Component videoScreen = quad.AddComponent(SdkType("VRCAVProVideoScreen"));
            Set(videoScreen, "videoPlayer", player);
            Set(videoScreen, "materialIndex", 0);
            Set(videoScreen, "textureProperty", "_MainTex");
            Set(videoScreen, "useSharedMaterial", false);
            AudioSource audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0;
            audio.volume = 0.2f;
            controller.speaker = audio;
            Component videoSpeaker = root.AddComponent(SdkType("VRCAVProVideoSpeaker"));
            Set(videoSpeaker, "videoPlayer", player);

            GameObject panel = Element("Controls", root.transform, Vector2.zero, new Vector2(1500, 740));
            panel.transform.localPosition = new Vector3(0, 0.92f, -0.01f);
            panel.transform.localScale = Vector3.one * 0.002f;
            panel.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            panel.AddComponent<GraphicRaycaster>();
            panel.AddComponent(SdkType("VRCUiShape", "VRC_UiShape"));
            panel.AddComponent<Image>().color = Ground;
            Label("Title", panel.transform, "Screen share  /  YouTube", -675, 320, 1350, 52, 30, Ink).fontStyle = FontStyle.Bold;
            controller.presenterText = Label("Presenter", panel.transform, "Presenter will appear after joining VRChat.", -675, 266, 1350, 42, 24, MutedInk);
            Label("LinkLabel", panel.transform, "Paste your Screen Share link or a YouTube watch link", -675, 216, 1350, 38, 24, Ink);
            GameObject field = Element("WatchLinkInput", panel.transform, new Vector2(0, 156), new Vector2(1350, 64));
            field.AddComponent<Image>().color = Surface;
            VRCUrlInputField input = field.AddComponent<VRCUrlInputField>();
            input.textComponent = Label("Text", field.transform, "", -650, 0, 1300, 60, 24, Ink);
            input.placeholder = Label("Placeholder", field.transform, "Screen Share app   /   YouTube", -650, 0, 1300, 60, 24, MutedInk);
            input.targetGraphic = field.GetComponent<Image>();
            controller.urlInput = input;
            UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(controller);
            Bind(Button("_TakePresenter", panel.transform, "Take presenter", -510, 62, 315, false), udon, "_TakePresenter");
            controller.startButton = Button("_StartForRoom", panel.transform, "Share live", -170, 62, 315, true);
            Bind(controller.startButton, udon, "_StartForRoom");
            controller.videoButton = Button("_PlayVideo", panel.transform, "Play video", 170, 62, 315, true);
            Bind(controller.videoButton, udon, "_PlayVideo");
            controller.stopButton = Button("_StopForRoom", panel.transform, "Stop screen", 510, 62, 315, false);
            Bind(controller.stopButton, udon, "_StopForRoom");
            Bind(Button("MuteLocal", panel.transform, "Mute / unmute me", -455, -25, 410, false), udon, "_ToggleMuteLocal");
            Bind(Button("HideLocal", panel.transform, "Hide / show for me", 0, -25, 410, false), udon, "_ToggleHideLocal");
            Bind(Button("_ReconnectLocal", panel.transform, "Reconnect", 455, -25, 410, false), udon, "_ReconnectLocal");
            Label("VolumeLabel", panel.transform, "My volume", -675, -104, 250, 44, 24, Ink);
            GameObject volume = Element("LocalVolume", panel.transform, new Vector2(120, -104), new Vector2(1100, 50));
            volume.AddComponent<Image>().color = Surface;
            Slider slider = volume.AddComponent<Slider>();
            GameObject handle = Element("Handle", volume.transform, Vector2.zero, new Vector2(36, 0));
            handle.AddComponent<Image>().color = Ink;
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.minValue = 0; slider.maxValue = 1; slider.value = 0.2f;
            UnityEventTools.AddStringPersistentListener(slider.onValueChanged, udon.SendCustomEvent, "_SetVolumeLocal");
            controller.volumeSlider = slider;
            controller.localStatusText = Label("LocalStatus", panel.transform, "Your view: audio on | volume 20%", -675, -164, 1350, 40, 22, MutedInk);
            controller.statusText = Label("Status", panel.transform, "Anyone can take a turn. Take presenter, then Share live for a monitor or Play video for YouTube.", -675, -235, 1350, 100, 24, Ink);
            Label("StopWarning", panel.transform, "Stop screen affects this room only. Stop the broadcast in Screen Share or OBS.", -675, -318, 1350, 54, 22, MutedInk);
            UdonSharpEditorUtility.CopyProxyToUdon(controller);
            udon.SyncMethod = VRC.SDKBase.Networking.SyncType.Manual;
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);

            GameObject descriptor = new GameObject("WorldDescriptor");
            VRCSceneDescriptor sceneDescriptor = descriptor.AddComponent<VRCSceneDescriptor>();
            descriptor.AddComponent<VRC.Core.PipelineManager>();
            Transform spawn = new GameObject("Spawn").transform;
            spawn.position = new Vector3(0, 0.15f, -4);
            sceneDescriptor.spawns = new[] { spawn };
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "OriginalFloor";
            floor.transform.position = new Vector3(0, -0.02f, 0);
            floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = Surface };
            string floorPath = Folder + "/Generated/Floor.mat";
            Material floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(floorPath);
            if (floorMaterial == null) { floorMaterial = floor.GetComponent<Renderer>().sharedMaterial; AssetDatabase.CreateAsset(floorMaterial, floorPath); }
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;
            Light light = new GameObject("OriginalLight").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50, -30, 0);
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
#if UDON
            UpdateLayers.SetupEditorLayers();
            UpdateLayers.SetupCollisionLayerMatrix();
#endif
            if (!EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath)) throw new InvalidOperationException("Scene save failed.");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            VerifyYouTubeScreen.Run();
            string output = Output();
            List<string> exported = new List<string> { Folder };
            foreach (string dependency in AssetDatabase.GetDependencies(PrefabPath, true))
                if (dependency.StartsWith("Assets/SerializedUdonPrograms/", StringComparison.Ordinal)) exported.Add(dependency);
            AssetDatabase.ExportPackage(exported.ToArray(), Path.Combine(output, "VRChatStreamer-YouTube.unitypackage"), ExportPackageOptions.Recurse);
            File.WriteAllText(Path.Combine(output, "package.json"), "{\"artifact\":\"VRChatStreamer-YouTube.unitypackage\",\"sha256\":\"" + Hash(Path.Combine(output, "VRChatStreamer-YouTube.unitypackage")) + "\",\"nativePlayback\":false}");
            Debug.Log("VRChatStreamer YouTube generation and package PASS; native playback remains UNVERIFIED.");
        }

        internal static string Output()
        {
            string output = Environment.GetEnvironmentVariable("VRCHATSTREAMER_YOUTUBE_OUTPUT");
            if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) || !Directory.Exists(output))
                throw new InvalidOperationException("Set VRCHATSTREAMER_YOUTUBE_OUTPUT to an existing absolute artifact directory.");
            return output;
        }

        // Static layout proof only. AVPro live media is intentionally not simulated here.
        public static void RenderPreviewBatch()
        {
            EditorSceneManager.OpenScene(ScenePath);
            GameObject cameraObject = new GameObject("LayoutReviewCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.position = new Vector3(0, 1.8f, -3.5f);
            camera.transform.rotation = Quaternion.identity;
            camera.fieldOfView = 60;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Ground;
            RenderTexture target = new RenderTexture(1920, 1080, 24);
            Texture2D pixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                target.Create();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(Output(), "screen-layout-preview.png"), pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = null;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

#if UDON
        public static async void BuildBundleBatch()
        {
            int exit = 1;
            try
            {
                EditorSceneManager.OpenScene(ScenePath);
                EditorWindow.GetWindow<VRCSdkControlPanel>();
                IVRCSdkWorldBuilderApi builder;
                if (!VRCSdkControlPanel.TryGetBuilder(out builder)) throw new InvalidOperationException("Official world builder unavailable.");
                string validationMessage;
                if (!((IVRCSdkControlPanelBuilder)builder).IsValidBuilder(out validationMessage))
                    throw new InvalidOperationException("World validation: " + validationMessage);
                Task<string> build = builder.Build();
                if (await Task.WhenAny(build, Task.Delay(120000)) != build) throw new TimeoutException("Bundle timeout.");
                string path = await build;
                if (string.IsNullOrEmpty(path) || !File.Exists(path) || new FileInfo(path).Length == 0) throw new InvalidOperationException("Empty bundle.");
                string target = Path.Combine(Output(), "SharedYouTubeScreen.vrcw");
                File.Copy(path, target, true);
                File.WriteAllText(Path.Combine(Output(), "bundle.json"), "{\"status\":\"passed-local-bundle-only\",\"sha256\":\"" + Hash(target) + "\",\"nativePlayback\":false,\"upload\":false}");
                exit = 0;
            }
            catch (Exception error) { Debug.LogException(error); }
            EditorApplication.Exit(exit);
        }
#endif
        internal static string Hash(string path)
        { using (SHA256 sha = SHA256.Create()) using (FileStream file = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
        private static Color Html(string hex) { Color color; ColorUtility.TryParseHtmlString("#" + hex, out color); return color; }
        private static GameObject Element(string name, Transform parent, Vector2 position, Vector2 size)
        {
            GameObject result = new GameObject(name, typeof(RectTransform));
            result.transform.SetParent(parent, false);
            RectTransform rect = result.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            return result;
        }
        private static Text Label(string name, Transform parent, string value, float left, float y, float width, float height, int fontSize, Color color)
        {
            GameObject result = Element(name, parent, new Vector2(left + width / 2f, y), new Vector2(width, height));
            Text text = result.AddComponent<Text>();
            text.text = value; text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = fontSize; text.color = color; text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false; text.raycastTarget = false;
            return text;
        }
        private static Button Button(string name, Transform parent, string label, float x, float y, float width, bool primary)
        {
            GameObject result = Element(name, parent, new Vector2(x, y), new Vector2(width, 64));
            result.AddComponent<Image>().color = primary ? Accent : Surface;
            Button button = result.AddComponent<Button>(); button.targetGraphic = result.GetComponent<Image>();
            Text text = Label("Label", result.transform, label, -width / 2, 0, width, 60, 24, Ink);
            text.alignment = TextAnchor.MiddleCenter;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.8f, 0.95f, 1f);
            colors.selectedColor = new Color(0.75f, 0.9f, 1f);
            button.colors = colors;
            return button;
        }
        private static void Bind(Button button, UdonBehaviour udon, string method)
        { UnityEventTools.AddStringPersistentListener(button.onClick, udon.SendCustomEvent, method); }
        private static Type SdkType(params string[] names)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!assembly.GetName().Name.StartsWith("VRC", StringComparison.Ordinal)) continue;
                Type[] types;
                try { types = assembly.GetTypes(); } catch (ReflectionTypeLoadException error) { types = error.Types; }
                foreach (Type type in types)
                    if (type != null && typeof(Component).IsAssignableFrom(type)) foreach (string name in names) if (type.Name == name) return type;
            }
            throw new InvalidOperationException("SDK component missing: " + names[0]);
        }
        private static void Set(Component component, string name, object value)
        {
            SerializedObject data = new SerializedObject(component);
            SerializedProperty property = data.FindProperty(name);
            if (property == null) throw new InvalidOperationException("SDK property missing: " + name);
            if (value is UnityEngine.Object reference) property.objectReferenceValue = reference;
            else if (value is bool boolean) property.boolValue = boolean;
            else if (value is int integer) property.intValue = integer;
            else if (value is string text) property.stringValue = text;
            else throw new InvalidOperationException("Unsupported SDK field type.");
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
