# Screen Share for PC VRChat

Anyone can present when the screen is idle. One person shares at a time. Only the presenter needs ScreenShare.exe. Windows handles screen capture directly. OBS is optional and no YouTube account is required. Viewers and people playing ordinary YouTube videos need only VRChat.

**Share only public material.** This prototype sends the selected source and optional audio through TopazChat, a third-party relay. Both transport directions are unencrypted. People outside the room can watch with the link. The same channel name can be reused to publish. A random name reduces accidental collisions and does not restrict access. Never share passwords, private messages or other people's audio without permission.

## Share in six steps

1. Extract the entire Windows ZIP and run **Install-FFmpeg.cmd** once to download the required FFmpeg 9.x LGPL shared DLLs into `runtime/`. Then open **ScreenShare.exe** and leave the `runtime/` folder beside it. Join a PC VRChat world with the updated screen. This build targets x64 Windows 10/11 with Windows Graphics Capture, Direct3D 11 and .NET Framework 4.8.
2. Choose **Monitor** or **App window**, then pick the exact source from the list. Hide notifications and personal material first. Window capture limits the picture to the chosen window. Keep that window open and restored.
3. Choose whether to **Include system audio**. It starts off. Turning it on sends all playback on the default Windows output, including voices and alerts, even in window mode. No microphone input is requested. Keep it off when using VRChat voice or listening to the room screen to avoid feedback.
4. Confirm the screen is available and click **Start sharing**. The selected picture goes to the relay immediately. Once sending begins, the app copies a fresh link to the Windows clipboard. Use **Copy link** if you need it again. The link can remain in clipboard history after you stop.
5. In VRChat, press **Take presenter**, paste the link into the URL field and press **Share live**. The app reports local sending status. Watch the actual player to verify reception. [VRChat accepts new URLs through its in-world input](https://creators.vrchat.com/worlds/udon/external-urls/).
6. Click **Stop sharing**, or press **Ctrl + Shift + F10** if shown on the stop button. Then press **Stop screen** in VRChat for the next visitor. Stopping the room, losing presenter status or leaving VRChat alone does not stop your broadcast. Closing the standalone app ends its capture. Already delivered frames may remain buffered.

### Performance and recovery

The default target is 1280 × 720 at 30 fps with a 1.5 Mbps video target. On supported systems Direct3D performs scaling and conversion on the GPU. The app tries NVIDIA NVENC, AMD AMF or Intel hardware through Media Foundation according to the active adapter. If the encoder cannot open, the app tries 960 × 540 at 24 fps using OpenH264. Select **Force software encoding** before starting to bypass GPU encoding. Windows Graphics Capture and Direct3D are still required. Leave this choice off for most gaming PCs.

If the window closes or is minimized, the app stops. Use **Refresh list** and reselect the source after a title change, monitor change or display loss. If audio fails, verify the default Windows playback device and restart sharing. A new session requires a new paste. Some protected applications may show black video. The software does not bypass capture restrictions. To share an existing composed scene or choose individual audio sources, use the optional OBS controls below.

## Optional advanced OBS mode

Select **Advanced OBS** in the app for [OBS Studio](https://obsproject.com/) integration. This is a separate workflow. Its stream belongs to OBS, so closing the controls does not end it.

1. Join a world with the updated screen. Confirm the screen is free. Launch OBS Studio on Windows. In **Tools → WebSocket Server Settings**, enable the server on port **4455** with authentication. Use **Show Connect Info** to find its password. Keep the server restricted to your PC. No router forwarding is needed. Close settings and hide sensitive windows.
2. Open **ScreenShare.exe**, enter the OBS WebSocket password and choose **Connect**. This is a local OBS password. The app sends an authentication proof to 127.0.0.1 and does not save the password. Never enter a Google login or a stream key.
3. Choose **Set up relay**. Confirm creating or activating the dedicated **VRChat Screen Share** OBS profile. Reserve that name for this app. Setup selects Simple output, x264 video at 1500 kbps and audio at 128 kbps. Starting replaces this profile's stream destination and channel name. Keep that profile selected. If OBS asks to run a setup wizard, close it, check the active profile, then reconnect and retry.
4. Choose **Add display**, select the monitor, confirm, then **Use scene**. You can instead choose an existing OBS scene. New scenes persist in your OBS scene collection, which can be shared across profiles. If display detection fails, create an OBS scene with **Display Capture**, then restart the app to refresh its list. A failed setup may leave an incomplete scene in OBS.
5. Inspect the actual OBS program and audio mixer. Use a test slide first. Disable notifications, mute unused inputs and exclude VRChat audio to avoid feedback. Keep VRChat and OBS off the shared display where possible. Use Window Capture in a dedicated OBS scene for a single app.
6. In VRChat select **Take presenter**. In the app choose **Start OBS stream** and confirm. Broadcasting begins before the link is entered in VRChat. Wait for OBS to show a healthy output. Choose **Copy for VRChat**. A new channel is generated on every app start of a broadcast.
7. Paste into the in-world URL field and choose **Share live**. The app uses a manual paste because [VRChat accepts runtime URLs through a URL input](https://creators.vrchat.com/worlds/udon/external-urls/). No typing a key or signing into a streaming service is needed. A visitor can claim an idle screen while you're preparing, so check the presenter again.
8. **Stop OBS stream** in the app and verify output stopped in OBS. Press **Stop screen** in VRChat to release the player. Closing the app, leaving the world, losing presenter status or stopping the room screen alone leaves OBS running. If the connection fails, use OBS directly. Switch back to your usual OBS profile after stopping. Do not restart a previously shared channel from OBS. Use the app for a fresh link.

### Optional feedback

On the presenting PC, enable the VRChat log checkbox before choosing **Share live**. The app checks new entries in the latest PC VRChat output log for a matching numeric channel tag and displays local loading, playback, error, end or release events. It does not transmit logs, execute log instructions or allow anyone in VRChat to start capture. Tags can collide and log messages can be spoofed, delayed or absent. This is the last observed local event, never confirmation that another viewer can see the stream. Check the active broadcaster to verify whether it is still sending.

### Play YouTube and pass the screen

With the screen idle, choose **Take presenter**, paste a direct HTTPS YouTube watch or youtu.be URL, then choose **Play video**. Use **Share live** for a YouTube Live watch link. Links with timestamps, playlists, extra parameters or sign-in requirements can fail. Try the direct watch URL without extra parameters. The app and OBS can stay closed.

Recorded video playback uses the presenter's start time. Late joiners and reconnecting viewers seek toward room time if duration is known and the player supports seeking. This is best effort. Live playback never seeks. The presenter's recorded video ending releases the player. Use **Stop screen** to end early or release a failed or ended live stream. The instance master can take over during playback. A change of presenter stops the old selection. Any visitor can claim the idle screen. This is cooperative control, not access control against a modified client.

Volume, mute, hide and reconnect apply only to you. Hide also mutes audio and keeps the connection open. Wait at least five seconds before reconnecting. Other video players share VRChat's URL cooldown. If a stream fails, verify the presenter is still sending, pasted the latest link and the world has the updated prefab. Relay downtime, blocked RTMP/RTSP traffic, service limits or client restrictions can prevent playback. Do not change trust or firewall settings to bypass a failure.

## Install the world player once

Import **VRChatStreamer-YouTube.unitypackage** from this release into a VRChat Worlds SDK project. The historical asset name is retained for upgrades. Place **Assets/VRChatStreamer/YouTube/Generated/SharedYouTubeScreen.prefab** in the scene. Replace older scene copies or remove overrides that hide the new controls. Check for **Share live** and **Play video**. Keep the AVPro player, Udon component, screen, speaker and controls together. A separate YouTubeScreenTest scene is included. Use SDK Build & Test before uploading your world. The desktop app cannot install a prefab into someone else's world.

The world accepts only app-shaped TopazChat links and the supported YouTube URLs. Arbitrary RTMP inputs, localhost URLs and other hosts are rejected. Personal use of the experimental TopazChat video relay is subject to the [provider's conditions and bitrate limits](https://github.com/TopazChat/TopazChat#readme). Check with the provider for organizational or commercial use. The [VRChat video allowlist](https://creators.vrchat.com/worlds/udon/video-players/www-whitelist/) includes Topaz Chat and YouTube. This build targets Windows PC. Quest compatibility is unverified.

## Acceptance checks

A short, silent test pattern reached a PC VRChat client through TopazChat. Two local VRChat clients also passed presenter handoff with a YouTube clip. These checks used one computer and an instrumented SDK test scene.

Before using this in a shared world, test on separate PCs with a late joiner. Use a harmless moving slide and keep system audio off unless every sound is safe to broadcast. Have a visitor select the source in the app and paste a fresh link in the room. Verify picture, sound and delay on the other PC. Check independent local controls, presenter departure, master takeover, a fresh link on restart, stopping the broadcast separately from the room, and a normal YouTube video including a late join.

[OBS remote control](https://obsproject.com/kb/remote-control-guide) · [Display Capture](https://obsproject.com/kb/display-capture-sources) · [VRChat video players](https://creators.vrchat.com/worlds/udon/video-players/) · [Udon logs](https://creators.vrchat.com/worlds/udon/debugging-udon-projects/)
