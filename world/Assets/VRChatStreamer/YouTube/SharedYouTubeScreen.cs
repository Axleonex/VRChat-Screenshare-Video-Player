using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDK3.Components.Video;
using VRC.SDK3.Video.Components.AVPro;
using VRC.SDKBase;
using VRC.Udon.Common;

[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SharedYouTubeScreen : UdonSharpBehaviour
{
    public VRCAVProVideoPlayer videoPlayer;
    public VRCUrlInputField urlInput;
    public Text statusText;
    public Text presenterText;
    public Text localStatusText;
    public AudioSource speaker;
    public Renderer screenRenderer;
    public Slider volumeSlider;
    public Button startButton;
    public Button videoButton;
    public Button stopButton;

    [UdonSynced] private VRCUrl sharedUrl = VRCUrl.Empty;
    [UdonSynced] private bool sharedPlaying;
    [UdonSynced] private int sharedRevision;
    [UdonSynced] private int sharedPresenterId = -1;
    [UdonSynced] private bool sharedLive;
    [UdonSynced] private bool clockStarted;
    [UdonSynced] private double videoEpoch;
    private bool playbackStarted;
    private int localTag = -1;

    private bool localMuted;
    private bool localHidden;
    private bool loadPending;
    private bool loadScheduled;
    private float nextLoadAt;
    private float nextPublishAt;
    private int loadedRevision = -1;
    private int lastObservedRevision = -1;
    private int lastObservedPresenter = -1;
    private bool lastObservedPlaying;
    private string lastObservedUrl = "";
    private int serializationRetries;

    private void Start()
    {
        ApplyLocalSettings();
        RefreshPresenter();
        ObserveState();
    }

    public void _TakePresenter()
    {
        VRCPlayerApi local = Networking.LocalPlayer;
        if (!Utilities.IsValid(local)) return;
        if (Networking.IsOwner(gameObject)) { Say("Paste the app link for Share live or a YouTube link for Play video."); return; }
        if (!MayTakePresenter(local.isMaster, sharedPlaying))
        { Say("A presenter is active. Ask them to Stop screen first. The instance master can take over."); return; }
        Networking.SetOwner(local, gameObject);
        RefreshPresenter();
    }

    public override bool OnOwnershipRequest(VRCPlayerApi requestingPlayer, VRCPlayerApi requestedOwner)
    {
        return Utilities.IsValid(requestingPlayer) && Utilities.IsValid(requestedOwner) &&
            requestingPlayer.playerId == requestedOwner.playerId &&
            MayTakePresenter(requestingPlayer.isMaster, sharedPlaying);
    }

    public override void OnOwnershipTransferred(VRCPlayerApi player)
    {
        EndFeedback();
        CancelPlayback();
        // A successor must deliberately select/Start; never inherit an abandoned broadcast.
        if (Utilities.IsValid(player) && player.isLocal)
        {
            sharedPlaying = false;
            sharedUrl = VRCUrl.Empty;
            sharedPresenterId = player.playerId;
            sharedRevision++;
            PublishState();
            ObserveState();
        }
        else if (CurrentStateIsPlayable()) { QueueLoad(); }
        RefreshPresenter();
        if (!loadPending) Say("Presenter changed. Paste a new screen share or YouTube link.");
    }

    public void _StartForRoom() { StartMedia(true); }
    public void _PlayVideo() { StartMedia(false); }

    private void StartMedia(bool live)
    {
        if (!RequirePresenter() || urlInput == null) return;
        VRCUrl candidate = urlInput.GetUrl();
        if (candidate == null || !ValidMedia(live, candidate.Get()))
        { Say(live ? "Paste the link from Screen Share or a YouTube Live watch link." : "Paste a direct YouTube watch or youtu.be link. For the app, choose Share live."); return; }
        if (Time.realtimeSinceStartup < nextPublishAt)
        { Say("Wait a few seconds before starting another room stream."); return; }
        nextPublishAt = Time.realtimeSinceStartup + 5.1f;
        EndFeedback();
        sharedLive = live;
        clockStarted = false;
        videoEpoch = 0;
        if (live) localTag = FeedbackTag(candidate.Get());
        Feedback("loading");
        sharedUrl = candidate;
        sharedPresenterId = Networking.LocalPlayer.playerId;
        sharedRevision++;
        sharedPlaying = true;
        PublishState();
        ObserveState();
    }

    public void _StopForRoom()
    {
        if (!RequirePresenter()) return;
        EndFeedback();
        sharedPlaying = false;
        sharedUrl = VRCUrl.Empty;
        sharedPresenterId = Networking.LocalPlayer.playerId;
        sharedRevision++;
        PublishState();
        ObserveState();
    }

    private bool RequirePresenter()
    {
        if (Utilities.IsValid(Networking.LocalPlayer) && Networking.IsOwner(gameObject)) return true;
        Say("Only the presenter controls the room screen. Use Take presenter while stopped.");
        return false;
    }

    private void PublishState()
    {
        serializationRetries = 0;
        RequestSerialization();
    }

    public override void OnPostSerialization(SerializationResult result)
    {
        if (result.success) { serializationRetries = 0; return; }
        if (!Networking.IsOwner(gameObject)) return;
        if (serializationRetries >= 3)
        { Say("Room command could not be shared. Check connection, then repeat Start or Stop."); return; }
        serializationRetries++;
        SendCustomEventDelayedSeconds(nameof(_RetrySerialization), 2f);
    }

    public void _RetrySerialization()
    {
        if (Networking.IsOwner(gameObject) && serializationRetries > 0) RequestSerialization();
    }

    public override void OnDeserialization() { ObserveState(); }

    private void ObserveState()
    {
        RefreshPresenter();
        string url = sharedUrl == null ? "" : sharedUrl.Get();
        if (!HasStateChanged(sharedRevision, sharedPresenterId, sharedPlaying, url))
        {
            AlignVideo();
            return;
        }
        lastObservedRevision = sharedRevision;
        lastObservedPresenter = sharedPresenterId;
        lastObservedPlaying = sharedPlaying;
        lastObservedUrl = url;
        CancelPlayback();
        if (!sharedPlaying) { Say("Anyone can take a turn. Take presenter, then Share live for a monitor or Play video for YouTube."); return; }
        if (!CurrentStateIsPlayable())
        { Say("Invalid link or stale presenter. Ask the presenter to share again."); return; }
        QueueLoad();
    }

    private bool CurrentStateIsPlayable()
    {
        VRCPlayerApi owner = Networking.GetOwner(gameObject);
        return CanLoadState(sharedPlaying, sharedPresenterId,
            Utilities.IsValid(owner) ? owner.playerId : -1, sharedUrl == null ? "" : sharedUrl.Get());
    }

    private void CancelPlayback()
    {
        playbackStarted = false;
        loadPending = false;
        loadedRevision = -1;
        if (videoPlayer != null) videoPlayer.Stop();
    }

    private void QueueLoad()
    {
        loadPending = true;
        if (loadScheduled) return;
        loadScheduled = true;
        float delay = LoadDelay(Time.realtimeSinceStartup, nextLoadAt);
        Say(delay > 0f ? "Waiting for video URL cooldown. Your latest request will load." : "Loading on this PC...");
        SendCustomEventDelayedSeconds(nameof(_LoadLatest), delay > 0f ? delay : 0.1f);
    }

    public void _LoadLatest()
    {
        loadScheduled = false;
        if (!loadPending || !CurrentStateIsPlayable()) { loadPending = false; return; }
        if (Time.realtimeSinceStartup < nextLoadAt) { QueueLoad(); return; }
        loadPending = false;
        loadedRevision = sharedRevision;
        nextLoadAt = Time.realtimeSinceStartup + 5.1f;
        if (videoPlayer != null) videoPlayer.LoadURL(sharedUrl);
        Say("Loading on this PC. Delays can differ between viewers.");
    }

    public void _ReconnectLocal()
    {
        if (!CurrentStateIsPlayable()) { Say("No active video. Take presenter to share."); return; }
        CancelPlayback();
        QueueLoad();
    }

    public override void OnVideoReady()
    {
        if (!MayPlayReady(sharedPlaying, loadPending, loadedRevision, sharedRevision) || !CurrentStateIsPlayable())
        { if (videoPlayer != null) videoPlayer.Stop(); return; }
        if (videoPlayer != null) videoPlayer.Play();
        ApplyLocalSettings();
        Say("Stream ready on this PC. Use local mute/hide or Reconnect if playback stalls.");
    }

    public override void OnVideoStart()
    {
        if (!MayPlayReady(sharedPlaying, loadPending, loadedRevision, sharedRevision) || !CurrentStateIsPlayable())
        { if (videoPlayer != null) videoPlayer.Stop(); return; }
        playbackStarted = true;
        Feedback("playing");
        if (!sharedLive && !clockStarted && Networking.IsOwner(gameObject))
        {
            videoEpoch = Networking.GetServerTimeInSeconds();
            clockStarted = true;
            PublishState();
        }
        AlignVideo();
        Say(sharedLive ? "Live on this PC. Delay varies by viewer." : "Playing YouTube video. Reconnect to catch up.");
    }

    private void AlignVideo()
    {
        if (!playbackStarted || sharedLive || !clockStarted || !CurrentStateIsPlayable()) return;
        float seek = SeekTarget(sharedLive, videoPlayer.GetDuration(), videoPlayer.GetTime(),
            (float)(Networking.GetServerTimeInSeconds() - videoEpoch));
        if (seek >= 0f) videoPlayer.SetTime(seek);
    }

    public float SeekTarget(bool live, float duration, float position, float elapsed)
    {
        if (live || !(duration > 0f && duration < 86400f) || !(elapsed > 0f && elapsed < duration)) return -1f;
        return Mathf.Abs(position - elapsed) > 1.5f ? elapsed : -1f;
    }

    public override void OnVideoError(VideoError error)
    {
        if (loadPending || loadedRevision != sharedRevision || !sharedPlaying) return;
        Feedback("error");
        CancelPlayback();
        Say("Playback failed (" + error.ToString() + "). Check the source and Reconnect. Presenter can Stop to release.");
    }

    public override void OnVideoEnd()
    {
        if (!playbackStarted || loadedRevision != sharedRevision || !CurrentStateIsPlayable()) return;
        playbackStarted = false;
        Feedback("ended");
        if (!sharedLive && Networking.IsOwner(gameObject)) _StopForRoom();
        else Say("Playback ended. Reconnect or ask the presenter to Stop.");
    }

    // Correlate local status without logging a watch URL. This tag grants no control.
    public int FeedbackTag(string url)
    {
        int tag = 0;
        int start = url.LastIndexOf('/') + 1;
        int length = IsScreenLink(url) ? 35 : 11;
        if (url.Contains("watch?v=")) start = url.IndexOf("watch?v=") + 8;
        for (int i = start; i < start + length; i++) tag = (tag * 31 + (int)url[i]) % 1000000;
        return tag;
    }

    private void Feedback(string state)
    {
        if (localTag >= 0) Debug.Log("[ScreenShare:" + localTag.ToString() + ":" + state + "]");
    }

    private void EndFeedback()
    {
        Feedback("released");
        localTag = -1;
    }

    public void _ToggleMuteLocal() { localMuted = !localMuted; ApplyLocalSettings(); }
    public void _ToggleHideLocal() { localHidden = !localHidden; ApplyLocalSettings(); }
    public void _SetVolumeLocal() { ApplyLocalSettings(); }

    private void ApplyLocalSettings()
    {
        if (screenRenderer != null) screenRenderer.enabled = !localHidden;
        if (speaker != null)
        {
            speaker.mute = localMuted || localHidden;
            speaker.volume = volumeSlider == null ? 0.2f : Mathf.Clamp01(volumeSlider.value);
        }
        if (localStatusText != null)
            localStatusText.text = "Your view: " + (localHidden ? "hidden + muted" : (localMuted ? "muted" : "audio on")) +
                " | volume " + Mathf.RoundToInt((volumeSlider == null ? 0.2f : volumeSlider.value) * 100f).ToString() + "%";
    }

    private void RefreshPresenter()
    {
        VRCPlayerApi owner = Networking.GetOwner(gameObject);
        bool mine = Utilities.IsValid(Networking.LocalPlayer) && Networking.IsOwner(gameObject);
        if (presenterText != null)
        {
            // Player display names are untrusted rich-text input.
            presenterText.supportRichText = false;
            presenterText.text = !sharedPlaying ? (mine ? "Ready for your link" : "Open to everyone  /  Take presenter to begin") :
                (Utilities.IsValid(owner) ? (sharedLive ? "Live with " : "Video from ") + owner.displayName : "Waiting for presenter");
        }
        if (startButton != null) startButton.interactable = mine;
        if (videoButton != null) videoButton.interactable = mine;
        if (stopButton != null) stopButton.interactable = mine && sharedPlaying;
    }

    private void Say(string message) { if (statusText != null) statusText.text = message; }

    // Small deterministic policy methods are exercised directly by the editor verifier.
    public bool MayTakePresenter(bool requesterIsMaster, bool roomPlaying) { return requesterIsMaster || !roomPlaying; }
    public bool MayPlayReady(bool playing, bool pending, int loaded, int current)
    { return playing && !pending && loaded >= 0 && loaded == current; }
    public float LoadDelay(float now, float allowedAt) { return Mathf.Max(0f, allowedAt - now); }
    public bool HasStateChanged(int revision, int presenter, bool playing, string url)
    { return revision != lastObservedRevision || presenter != lastObservedPresenter || playing != lastObservedPlaying || url != lastObservedUrl; }
    public bool CanLoadState(bool playing, int presenter, int owner, string url)
    { return playing && presenter >= 0 && presenter == owner && ValidMedia(sharedLive, url); }

    public bool ValidMedia(bool live, string url)
    { return (live && IsScreenLink(url)) || IsYouTubeWatchUrl(url); }

    public bool IsScreenLink(string value)
    {
        string prefix = "rtspt://topaz.chat/live/vrc";
        if (value == null || value.Length != prefix.Length + 32 || value.Substring(0, prefix.Length) != prefix) return false;
        for (int i = prefix.Length; i < value.Length; i++)
        {
            char c = value[i];
            if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
        }
        return true;
    }

    public bool IsYouTubeWatchUrl(string value)
    {
        if (value == null || value.Length > 200) return false;
        string prefix = "";
        if (value.StartsWith("https://www.youtube.com/watch?v=")) prefix = "https://www.youtube.com/watch?v=";
        else if (value.StartsWith("https://youtube.com/watch?v=")) prefix = "https://youtube.com/watch?v=";
        else if (value.StartsWith("https://youtu.be/")) prefix = "https://youtu.be/";
        else if (value.StartsWith("https://www.youtube.com/live/")) prefix = "https://www.youtube.com/live/";
        else if (value.StartsWith("https://youtube.com/live/")) prefix = "https://youtube.com/live/";
        else return false;
        int end = prefix.Length + 11;
        if (value.Length < end) return false;
        for (int i = prefix.Length; i < end; i++) if (!IsIdCharacter(value[i])) return false;
        if (value.Length == end) return true;
        // Allow the two normal share decorations, not credentials, arbitrary queries or fragments.
        string tail = value.Substring(end);
        string marker = prefix.EndsWith("v=") ? "&" : "?";
        if (tail == marker + "feature=share") return true;
        if (!tail.StartsWith(marker + "si=")) return false;
        string shareId = tail.Substring(4);
        if (shareId.Length < 1 || shareId.Length > 64) return false;
        for (int i = 0; i < shareId.Length; i++) if (!IsIdCharacter(shareId[i])) return false;
        return true;
    }

    private bool IsIdCharacter(char c)
    { return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-'; }
}
