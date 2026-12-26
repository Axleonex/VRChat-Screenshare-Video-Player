using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class ScreenShare : Form
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new Standalone());
    }

    readonly TextBox password = new TextBox { UseSystemPasswordChar = true, MaxLength = 256 };
    readonly TextBox link = new TextBox { ReadOnly = true };
    readonly ComboBox scenes = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    readonly CheckBox feedback = new CheckBox { Text = "Read new local VRChat log entries for playback status", AutoSize = true };
    readonly Timer timer = new Timer { Interval = 2000 };
    readonly Button connect, prepare, add, select, start, stop, copy;
    readonly Label status, message, roomStatus;
    readonly Color mint = Color.FromArgb(127, 230, 207);
    readonly Color muted = Color.FromArgb(189, 210, 224);
    Obs obs;
    Room room;
    bool busy, mayBeLive;
    Task polling = Task.CompletedTask;
    DateTime startingUntil;

    internal ScreenShare()
    {
        Text = "Screen Share  /  Advanced OBS controls";
        Font = new Font("Segoe UI", 10);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Color.FromArgb(19, 34, 44);
        ForeColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(600, 640);
        Caption("Screen Share", 20, 22, Color.White, 46);
        ActionButton("Setup guide", 410, 24, 162, false, null).Click += delegate
        {
            MessageBox.Show(this, "1. In OBS Studio, enable password-protected WebSocket under Tools on port 4455. Enter only that password here. No YouTube account is needed.\n\n" +
                "2. Connect and choose Set up relay. This uses a dedicated OBS profile. Add a display or pick an existing scene and click Use scene. Verify the preview and mute unwanted audio in OBS.\n\n" +
                "3. Start the stream and copy the playback link. Use Take presenter and Share live in VRChat. TopazChat is public and unencrypted. Never show private material.\n\n" +
                "For regular videos, skip OBS and paste the YouTube link directly in VRChat.",
                "Share a monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        Caption("01    CONNECT TO OBS    /    NO STREAMING ACCOUNT", 83, 10, mint);
        Caption("OBS WebSocket password   /   localhost on port 4455", 111, 10, muted);
        Place(password, 28, 141, 265, 32);
        connect = ActionButton("Connect", 305, 137, 114, true, Connect);
        prepare = ActionButton("Set up relay", 430, 137, 142, false, Prepare);
        Caption("02    CHOOSE YOUR DISPLAY OR OBS SCENE", 193, 10, mint);
        Place(scenes, 28, 228, 265, 32);
        add = ActionButton("Add display", 305, 224, 114, false, null);
        add.Click += delegate { ChooseDisplay(); };
        select = ActionButton("Use scene", 430, 224, 142, false,
            () => obs.Select((string)scenes.SelectedItem));
        status = Caption("Offline   /   Open OBS Studio to begin.", 266, 10, muted);
        start = ActionButton("Start OBS stream", 28, 303, 264, true, StartStream);
        stop = ActionButton("Stop OBS stream", 308, 303, 264, false, StopStream);
        message = Caption("TopazChat is an unencrypted public relay. Share only public content.", 348, 10, muted, 45);
        Caption("03    CONNECT THE ROOM", 402, 10, mint);
        Caption("A fresh playback link appears when OBS starts streaming.", 431, 10, muted);
        Place(link, 28, 462, 368, 32);
        copy = ActionButton("Copy for VRChat", 410, 458, 162, true, null);
        copy.Click += delegate { CopyLink(); };
        Place(feedback, 28, 507, 544, 28);
        roomStatus = Caption("In VRChat, take presenter and paste the link. Choose Share live for your monitor or Play video for a recording.", 540, 10, muted, 54);
        Caption("Stopping the room screen leaves OBS broadcasting.", 599, 10, mint);
        link.TextChanged += delegate { ResetFeedback(); };
        feedback.CheckedChanged += delegate { ResetFeedback(); };
        scenes.SelectedIndexChanged += delegate { UpdateButtons(); };
        timer.Tick += delegate
        {
            if (room != null) { room.Poll(); roomStatus.Text = room.Message; }
            if (obs != null && !busy && !scenes.DroppedDown) polling = Run(obs.Refresh, true);
        };
        FormClosing += (sender, e) =>
        {
            if (busy || mayBeLive)
                e.Cancel = MessageBox.Show(this, "OBS may still be streaming. Closing this window will not stop it. Close anyway?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
        };
        FormClosed += delegate { timer.Dispose(); obs?.Dispose(); };
        UpdateButtons();
        timer.Start();
    }

    void Place(Control item, int x, int y, int width, int height)
    {
        item.SetBounds(x, y, width, height);
        Controls.Add(item);
    }

    Label Caption(string text, int y, float size, Color color, int height = 26)
    {
        var label = new Label { Text = text, UseMnemonic = false, AutoEllipsis = true, ForeColor = color,
            Font = new Font("Segoe UI", size, color == muted ? FontStyle.Regular : FontStyle.Bold) };
        Place(label, 25, y, 550, height);
        return label;
    }

    Button ActionButton(string text, int x, int y, int width, bool primary, Func<Task> action)
    {
        var button = new Button { Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = primary ? mint : Color.FromArgb(52, 77, 92), ForeColor = primary ? BackColor : Color.White };
        button.FlatAppearance.BorderSize = 0;
        button.EnabledChanged += delegate
        {
            button.BackColor = !button.Enabled ? Color.FromArgb(164, 182, 191) :
                primary ? mint : Color.FromArgb(52, 77, 92);
        };
        if (action != null) button.Click += async delegate
        {
            await polling;
            if (!IsDisposed && button.Enabled) await Run(action);
        };
        Place(button, x, y, width, 36);
        return button;
    }

    void UpdateButtons()
    {
        bool ready = !busy && obs != null;
        password.Enabled = connect.Enabled = !busy && obs == null;
        prepare.Enabled = ready && !mayBeLive && !obs.Live && !obs.Prepared;
        scenes.Enabled = ready && obs.Prepared && !mayBeLive && !obs.Live;
        add.Enabled = scenes.Enabled;
        copy.Enabled = link.Text.Length > 0 && obs != null && obs.Live;
        select.Enabled = scenes.Enabled && scenes.SelectedItem != null;
        start.Enabled = select.Enabled && (string)scenes.SelectedItem == obs.Program;
        stop.Enabled = ready && (obs.Live || mayBeLive);
    }

    async Task Run(Func<Task> action, bool poll = false)
    {
        if (busy) return;
        busy = true;
        if (!poll) UpdateButtons();
        try
        {
            await action();
            if (IsDisposed) return;
            if (obs.Live) startingUntil = DateTime.MinValue;
            mayBeLive = obs.Live || DateTime.UtcNow < startingUntil;
            if (!mayBeLive) link.Clear();
            else if (obs.Live && obs.Session != null && link.Text.Length == 0) link.Text = Relay.Playback + obs.Session;
            status.Text = (obs.Live ? "OBS output active" : mayBeLive ? "Starting OBS output" : "OBS output inactive") + "   /   " + obs.Program;
        }
        catch (Exception ex)
        {
            obs?.Dispose();
            obs = null;
            if (IsDisposed) return;
            scenes.Items.Clear();
            link.Clear();
            status.Text = "Disconnected   /   Check OBS directly. Output may still be active.";
            message.Text = ex is InvalidOperationException ? ex.Message :
                "Check OBS WebSocket settings, port and password. Reconnect to try again.";
        }
        finally { busy = false; if (!IsDisposed) UpdateButtons(); }
    }

    async Task Connect()
    {
        obs = new Obs();
        string secret = password.Text;
        password.Clear();
        await obs.Connect(secret, 4455);
        scenes.Items.AddRange(obs.Scenes);
        scenes.SelectedItem = obs.Program;
        mayBeLive = obs.Live;
        message.Text = obs.Live ? "OBS is already streaming. Check OBS before stopping." : "Select Set up relay to prepare your dedicated OBS profile.";
    }

    async Task Prepare()
    {
        if (!Confirm("Create or switch to the OBS profile “VRChat Screen Share”? Its output will use Simple mode, x264 video at 1500 kbps and audio at 128 kbps. Starting a stream replaces this profile’s destination with TopazChat.\n\nLeave OBS on that profile. Switch back to your usual profile in OBS after stopping.")) return;
        await obs.Prepare();
        message.Text = "Add a display or choose an existing scene. Click Use scene and check the OBS preview and audio.";
    }

    void ChooseDisplay()
    {
        var menu = new ContextMenuStrip();
        foreach (Display display in Display.Available())
        {
            menu.Items.Add(display.Label, null, async delegate
            {
                await polling;
                if (!IsDisposed && add.Enabled) await Run(async () =>
                {
                    if (!Confirm("Add " + display.Label + " as a new Display Capture scene in OBS? The scene stays in OBS after you stop. This does not start streaming.")) return;
                    string name = await obs.AddDisplay(display);
                    scenes.Items.Add(name);
                    scenes.SelectedItem = name;
                    message.Text = "Click Use scene, then verify the monitor and microphone in OBS before starting.";
                });
            });
        }
        if (menu.Items.Count == 0) menu.Items.Add("Add Display Capture in OBS instead").Enabled = false;
        menu.Closed += delegate { BeginInvoke(new Action(menu.Dispose)); };
        menu.Show(add, 0, add.Height);
    }

    bool Confirm(string prompt)
    {
        return MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    async Task StartStream()
    {
        string scene = obs.Program;
        if (!Confirm("Broadcast “" + scene + "” and all active OBS audio to TopazChat?\n\nThis public relay is unencrypted. Anyone with the link can watch or reuse it. Verify the display, notifications and microphone. Use only for personal, public-safe sharing.")) return;
        mayBeLive = true;
        startingUntil = DateTime.UtcNow.AddSeconds(12);
        message.Text = "Check OBS for connection errors. Stop the OBS stream when you finish sharing.";
        await obs.Start(scene);
    }

    async Task StopStream()
    {
        if (!Confirm("Stop the current OBS stream on this computer? This also affects anyone watching outside VRChat.")) return;
        await obs.Stop();
        startingUntil = DateTime.MinValue;
        mayBeLive = obs.Live;
        message.Text = "Verify OBS has stopped. Stop the room screen so another visitor can share.";
    }

    void ResetFeedback()
    {
        string id = link.Text.StartsWith(Relay.Playback, StringComparison.Ordinal) ? link.Text.Substring(Relay.Playback.Length) : "";
        room = feedback.Checked && id != "" ? new Room(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), @"..\LocalLow\VRChat\VRChat"), id) : null;
        roomStatus.Text = room?.Message ?? "Paste the playback link into the in-world player and choose Share live.";
    }

    void CopyLink()
    {
        if (link.Text.Length == 0) return;
        try
        {
            Clipboard.SetText(link.Text);
            roomStatus.Text = "Copied. Take presenter, paste in VRChat, then choose Share live.";
        }
        catch (ExternalException) { roomStatus.Text = "Clipboard busy. Copy again."; }
    }
}
