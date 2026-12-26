using System;
using System.IO;
using System.Reflection;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VRC.Udon;

namespace VRChatStreamer.Editor
{
    public static class VerifyYouTubeScreen
    {
        private static int assertions;
        private static void Check(bool condition, string message)
        { assertions++; if (!condition) throw new InvalidOperationException("YouTube verification failed: " + message); }

        [MenuItem("VRChat Streamer/Verify shared YouTube screen")]
        public static void Run()
        {
            assertions = 0;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BuildYouTubeScreen.PrefabPath);
            Check(prefab != null, "saved prefab exists");
            SharedYouTubeScreen screen = prefab.GetComponent<SharedYouTubeScreen>();
            Check(screen != null, "saved original controller exists");
            Check(screen.videoPlayer != null && screen.urlInput != null && screen.statusText != null && screen.presenterText != null &&
                screen.localStatusText != null && screen.screenRenderer != null && screen.speaker != null && screen.volumeSlider != null &&
                screen.startButton != null && screen.videoButton != null && screen.stopButton != null, "all saved player/UI references");
            UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(screen);
            Check(backing != null && backing.programSource != null, "compiled backing program saved");
            Check(backing.SyncMethod == VRC.SDKBase.Networking.SyncType.Manual, "saved backing uses manual synchronization");
            UdonSharpProgramAsset program = backing.programSource as UdonSharpProgramAsset;
            Check(program != null && program.CompiledVersion == program.ScriptVersion && !UdonSharpProgramAsset.AnyUdonSharpScriptHasError(), "actual Udon compiled version");
            string id = "AbCde_12-xy";
            string[] good = {
                "https://www.youtube.com/watch?v=" + id,
                "https://youtube.com/watch?v=" + id,
                "https://youtu.be/" + id,
                "https://www.youtube.com/live/" + id,
                "https://youtube.com/live/" + id,
                "https://youtu.be/" + id + "?si=Share_ID-123",
                "https://www.youtube.com/watch?v=" + id + "&si=Share_ID-123",
                "https://www.youtube.com/live/" + id + "?feature=share",
                "https://www.youtube.com/watch?v=" + id + "&feature=share"
            };
            foreach (string value in good) Check(screen.IsYouTubeWatchUrl(value), "accepted standard watch/share form");
            foreach (string value in good) Check(screen.FeedbackTag(value) == 847761, "same feedback tag as desktop");
            string share = "rtspt://topaz.chat/live/vrc0123456789abcdef0123456789abcdef";
            Check(screen.ValidMedia(true, share) && !screen.ValidMedia(false, share), "relay is live only");
            Check(screen.FeedbackTag(share) == 754295, "same relay tag as desktop");
            foreach (string value in new[] {share + "?x", share + "#x", share.Substring(1), share.Replace("topaz.chat", "evilx.chat"),
                share.Replace("rtspt", "https"), share.Replace("vrc", "abc"), share.Replace("f", "F"),
                share.Replace("0", "/"), share.Replace("0", "G"), share.Replace("0", "%"), share.Replace("0", " ")})
                Check(!screen.ValidMedia(true, value), "reject other relay inputs");
            SetPrivate(screen, "sharedLive", true);
            Check(screen.CanLoadState(true, 7, 7, share) && !screen.CanLoadState(true, 7, 8, share), "relay owner check");
            SetPrivate(screen, "sharedLive", false);
            Check(screen.SeekTarget(true, 120, 0, 60) < 0, "never seek live");
            Check(screen.SeekTarget(false, float.PositiveInfinity, 0, 60) < 0, "unknown length");
            Check(screen.SeekTarget(false, 120, 0, 60) == 60, "late join");
            Check(screen.SeekTarget(false, 120, 59, 60) < 0, "small drift");
            Check(screen.SeekTarget(false, 120, 0, 125) < 0, "past end");
            string canonical = good[0];
            string[] bad = {
                null, "", "https://www.youtube.com/watch?v=short", canonical + "x", canonical + "#x",
                canonical + "&key=SECRET", canonical + "&si=", canonical + "&si=abc&key=SECRET",
                canonical + "&si=" + new string('a', 65), canonical + "&t=10", canonical + "&list=abc",
                canonical.Replace("https:", "http:"), "https://www.youtube.com.evil.example/watch?v=" + id,
                "https://www.youtube.com@evil.example/watch?v=" + id,
                "https://user:password@www.youtube.com/watch?v=" + id,
                "https://www.youtube.com:443/watch?v=" + id,
                "http://127.0.0.1:12000/v/" + new string('a', 64) + "/index.m3u8",
                "rtmp://a.rtmp.youtube.com/live2/secret", "file:///C:/secret.mp4",
                "https://www.youtube.com/redirect?q=evil", "https://youtube.com/@channel/live",
                " " + canonical, canonical + "\n", canonical.Replace(id, "AbCde%12-xy"),
                canonical.Replace(id, "AbCde/12-xy"), "https://youtu.be/" + id + "/extra",
                "https://youtu.be/" + id + "?si=abc#fragment", "https://youtu.be/" + id + "?feature=share&key=SECRET"
            };
            foreach (string value in bad) Check(!screen.IsYouTubeWatchUrl(value), "reject hostile/credential/ambiguous URL form");
            for (int master = 0; master < 2; master++) for (int playing = 0; playing < 2; playing++)
                Check(screen.MayTakePresenter(master == 1, playing == 1) == (master == 1 || playing == 0), "presenter policy truth table");
            Check(screen.CanLoadState(true, 7, 7, canonical), "current presenter accepted");
            Check(!screen.CanLoadState(false, 7, 7, canonical), "persistent stop denies queued load");
            Check(!screen.CanLoadState(true, 7, 8, canonical), "old presenter payload denied");
            Check(!screen.CanLoadState(true, -1, -1, canonical), "missing presenter denied");
            Check(!screen.CanLoadState(true, 7, 7, bad[11]), "received URL validated too");
            Check(screen.MayPlayReady(true, false, 3, 3), "current ready accepted");
            Check(!screen.MayPlayReady(false, false, 3, 3), "ready after Stop denied");
            Check(!screen.MayPlayReady(true, true, 3, 3), "ready while newer load pending denied");
            Check(!screen.MayPlayReady(true, false, 2, 3), "stale ready generation denied");
            Check(!screen.MayPlayReady(true, false, -1, -1), "unloaded ready denied");
            Check(Mathf.Abs(screen.LoadDelay(10f, 15.1f) - 5.1f) < 0.0001f, "full rate delay");
            Check(screen.LoadDelay(15.1f, 15.1f) == 0, "boundary rate delay");
            Check(screen.LoadDelay(20f, 15.1f) == 0, "elapsed rate delay never negative");
            SetPrivate(screen, "lastObservedRevision", 4);
            SetPrivate(screen, "lastObservedPresenter", 7);
            SetPrivate(screen, "lastObservedPlaying", true);
            SetPrivate(screen, "lastObservedUrl", canonical);
            Check(!screen.HasStateChanged(4, 7, true, canonical), "duplicate snapshot ignored");
            Check(screen.HasStateChanged(4, 8, true, canonical), "presenter transfer with revision collision observed");
            Check(screen.HasStateChanged(4, 7, false, canonical), "stop with revision collision observed");
            Check(screen.HasStateChanged(4, 7, true, good[2]), "new URL with revision collision observed");
            Check(screen.HasStateChanged(5, 7, true, canonical), "reconnect generation observed");
            foreach (MethodInfo method in typeof(SharedYouTubeScreen).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (method.ReturnType == typeof(void) && method.GetParameters().Length == 0 && method.GetBaseDefinition() == method)
                    Check(method.Name.StartsWith("_", StringComparison.Ordinal), "local event cannot be called over legacy network: " + method.Name);
            foreach (string field in new[] { "localMuted", "localHidden", "nextLoadAt", "loadedRevision" })
            {
                FieldInfo member = typeof(SharedYouTubeScreen).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
                Check(member != null && !Attribute.IsDefined(member, typeof(UdonSyncedAttribute)), "local state never synchronized: " + field);
            }
            foreach (string field in new[] { "sharedUrl", "sharedPlaying", "sharedRevision", "sharedPresenterId", "sharedLive", "clockStarted", "videoEpoch" })
                Check(Attribute.IsDefined(typeof(SharedYouTubeScreen).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance), typeof(UdonSyncedAttribute)), "late-join state persisted: " + field);
            string[] controls = { "_TakePresenter", "_StartForRoom", "_PlayVideo", "_StopForRoom", "MuteLocal", "HideLocal", "_ReconnectLocal" };
            string[] methods = { "_TakePresenter", "_StartForRoom", "_PlayVideo", "_StopForRoom", "_ToggleMuteLocal", "_ToggleHideLocal", "_ReconnectLocal" };
            for (int i = 0; i < controls.Length; i++)
            {
                Button button = prefab.transform.Find("Controls/" + controls[i]).GetComponent<Button>();
                Check(button.onClick.GetPersistentEventCount() == 1 && button.onClick.GetPersistentTarget(0) == backing &&
                    button.onClick.GetPersistentMethodName(0) == "SendCustomEvent", "button runtime Udon event target");
                SerializedProperty argument = new SerializedObject(button).FindProperty("m_OnClick.m_PersistentCalls.m_Calls.Array.data[0].m_Arguments.m_StringArgument");
                Check(argument != null && argument.stringValue == methods[i] && typeof(SharedYouTubeScreen).GetMethod(methods[i]) != null, "button event method exists");
            }
            Check(screen.volumeSlider.onValueChanged.GetPersistentEventCount() == 1 &&
                screen.volumeSlider.onValueChanged.GetPersistentTarget(0) == backing, "local volume event saved");
            Check(screen.volumeSlider.handleRect != null && screen.volumeSlider.handleRect.sizeDelta.y <= 0.1f, "volume slider handle fits track height");
            Check(!screen.presenterText.supportRichText && !screen.statusText.supportRichText, "untrusted names/URLs not interpreted as rich text");
            Check(screen.speaker.volume == 0.2f && !screen.speaker.playOnAwake && screen.volumeSlider.value == 0.2f, "quiet local defaults");
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                SharedYouTubeScreen local = instance.GetComponent<SharedYouTubeScreen>();
                SetPrivate(local, "sharedPlaying", true);
                SetPrivate(local, "sharedRevision", 8);
                local._ToggleMuteLocal();
                Check(local.speaker.mute, "local mute actually changes audio");
                local._ToggleHideLocal();
                Check(!local.screenRenderer.enabled && local.speaker.mute, "hide actually hides renderer and mutes audio");
                local._ToggleHideLocal();
                Check(local.screenRenderer.enabled && local.speaker.mute, "show preserves prior mute choice");
                local._ToggleMuteLocal();
                Check(!local.speaker.mute, "unmute actually restores audio");
                local.volumeSlider.SetValueWithoutNotify(0.73f);
                local._SetVolumeLocal();
                Check(Mathf.Abs(local.speaker.volume - 0.73f) < 0.0001f, "slider actually changes local audio volume");
                Check((bool)GetPrivate(local, "sharedPlaying") && (int)GetPrivate(local, "sharedRevision") == 8, "personal controls do not alter shared desired state");
                local.videoPlayer = null;
                SetPrivate(local, "loadPending", true);
                SetPrivate(local, "loadedRevision", 8);
                SetPrivate(local, "nextLoadAt", 123f);
                typeof(SharedYouTubeScreen).GetMethod("CancelPlayback", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(local, null);
                Check(!(bool)GetPrivate(local, "loadPending") && (int)GetPrivate(local, "loadedRevision") == -1, "actual cancellation invalidates pending/current playback");
                Check((float)GetPrivate(local, "nextLoadAt") == 123f, "stop/reconnect cannot reset URL cooldown");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
            foreach (string background in new[] { "17252D", "243B47", "28677F" })
                Check(Contrast("F3F7FA", background) >= 4.5f, "text contrast " + background);
            Check(Contrast("BBD0DC", "17252D") >= 4.5f, "secondary contrast");
            string output = BuildYouTubeScreen.Output();
            File.WriteAllText(Path.Combine(output, "editor-verification.json"),
                "{\"status\":\"passed-editor-policy-and-asset-checks\",\"assertions\":" + assertions +
                ",\"unity\":\"" + Application.unityVersion + "\",\"nativePlayback\":false,\"multiplayer\":false,\"scope\":\"Actual production policy methods, Udon compile, saved assets and bindings only\"}");
            Debug.Log("VRChatStreamer YouTube editor checks PASS: " + assertions);
        }

        private static float Linear(float c) { return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f); }
        private static void SetPrivate(object target, string name, object value)
        { typeof(SharedYouTubeScreen).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value); }
        private static object GetPrivate(object target, string name)
        { return typeof(SharedYouTubeScreen).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static float Luminance(string hex)
        { Color c; ColorUtility.TryParseHtmlString("#" + hex, out c); return 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b); }
        private static float Contrast(string a, string b)
        { float x = Luminance(a), y = Luminance(b); return (Mathf.Max(x, y) + 0.05f) / (Mathf.Min(x, y) + 0.05f); }
    }
}
