using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Standalone : Form
{
    static readonly Color Background = Color.FromArgb(17, 29, 39);
    static readonly Color PanelColor = Color.FromArgb(36, 55, 70);
    static readonly Color DisabledColor = Color.FromArgb(28, 43, 55);
    static readonly Color Accent = Color.FromArgb(115, 235, 203);
    static readonly Color Subtle = Color.FromArgb(188, 209, 223);
    static readonly Color Coral = Color.FromArgb(255, 152, 139);
    readonly ComboBox sources = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
        IntegralHeight = false, DropDownHeight = 255, DropDownWidth = 536 };
    readonly CheckBox audio, feedback, software;
    readonly Button displays, windows, refresh, share, copy, advanced;
    readonly Label heading, status, hint;
    readonly Timer timer = new Timer { Interval = 250 };
    readonly TextBox url = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None,
        BackColor = PanelColor, ForeColor = Color.White };
    bool showWindows, live, hotkey;
    const int StopKey = 1832;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312 && m.WParam.ToInt32() == StopKey && session != null)
            End("Sharing stopped. Select Stop screen in VRChat to release the player.");
        base.WndProc(ref m);
    }
    Encoder session;
    Room room;
    int polls;

    internal Standalone()
    {
        Text = "Screen Share for VRChat";
        Font = new Font("Segoe UI",10);
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = Background;
        ForeColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(604,616);

        Caption("SCREEN SHARE    /    VRCHAT", 30, 23, 300, 24, 9, Accent, true);
        advanced = ButtonAt("Advanced OBS", 425, 19, 149, 33, OpenAdvanced);
        heading = Caption("What would you like to share?", 28, 61, 550, 48, 21, Color.White, true);
        displays = ButtonAt("Monitor",30,122,155,39,()=>Choose(false));
        windows = ButtonAt("App window",191,122,155,39,()=>Choose(true));
        refresh = ButtonAt("Refresh list",449,122,125,39,Reload);
        Place(sources,30,175,544,32);
        audio = Option("Include system audio", 215, 235);
        Caption("All playback, including voices. No microphone input.",30,245,540,26,10,Subtle);
        software = Option("Force software encoding (540p)", 272, 530);

        Caption("TopazChat is public and unencrypted. Share only public content.",30,316,548,27,10,Coral);
        share = ButtonAt("Start sharing",30,350,544,53,Toggle);
        share.Font = new Font("Segoe UI",13,FontStyle.Bold);
        status = Caption("",30,412,544,43,10,Subtle);
        Caption("ROOM LINK",30,462,490,22,9,Accent,true);
        var urlFrame = new Panel { BackColor = PanelColor, BorderStyle = BorderStyle.FixedSingle };
        url.SetBounds(10, 8, 371, 22);
        urlFrame.Controls.Add(url);
        Place(urlFrame,30,488,391,37);
        copy = ButtonAt("Copy link",432,488,142,37,CopyLink);
        feedback = Option("Show local playback status from VRChat logs", 536, 530);
        hint = Caption("In VRChat, take presenter, paste the link and select Share live.",30,572,550,37,10,Subtle);
        sources.SelectedIndexChanged += delegate { UpdateActions(); };
        feedback.CheckedChanged += delegate { ResetFeedback(); };
        timer.Tick += delegate { Poll(); };
        FormClosing += delegate { End("Stopped."); };
        FormClosed += delegate { timer.Dispose(); };
        Choose(false);
    }

    void Place(Control c, int x, int y, int w, int h)
    {
        c.SetBounds(x,y,w,h);
        Controls.Add(c);
    }

    Label Caption(string text, int x, int y, int w, int h, float size, Color color, bool bold=false)
    {
        var c = new Label { Text=text, UseMnemonic=false, ForeColor=color, AutoEllipsis=true,
            Font=new Font("Segoe UI",size,bold ? FontStyle.Bold : FontStyle.Regular) };
        Place(c,x,y,w,h);
        return c;
    }

    Button ButtonAt(string text,int x,int y,int w,int h,Action action)
    {
        var b = new Button { Text=text, FlatStyle=FlatStyle.Flat, BackColor=PanelColor,
            ForeColor=Color.White, Cursor=Cursors.Hand };
        b.FlatAppearance.BorderSize=0;
        b.Paint += (s, e) =>
        {
            if (b.Enabled) return;
            using (var fill = new SolidBrush(b.BackColor)) e.Graphics.FillRectangle(fill, b.ClientRectangle);
            TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Subtle,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        b.Click += delegate { action(); };
        Place(b,x,y,w,h);
        return b;
    }

    CheckBox Option(string text,int y,int w)
    {
        var c = new CheckBox { Text=text, Cursor=Cursors.Hand };
        Place(c,30,y,w,28);
        return c;
    }

    void Choose(bool window)
    {
        showWindows=window;
        displays.BackColor = window ? PanelColor : Accent;
        displays.ForeColor = window ? Color.White : Background;
        windows.BackColor = window ? Accent : PanelColor;
        windows.ForeColor = window ? Background : Color.White;
        Reload();
    }

    void Reload()
    {
        sources.Items.Clear();
        var list = CaptureSource.Get(showWindows);
        sources.Items.Add(showWindows ? "Choose a visible application window…" : "Choose a monitor…");
        sources.Items.AddRange(list.ToArray());
        sources.SelectedIndex = 0;
        status.Text = list.Count == 0 ? "No source found. Restore a window and refresh the list." :
            "A fresh link will be copied when sharing starts.";
        UpdateActions();
    }

    void UpdateActions()
    {
        bool idle = session == null;
        displays.Enabled = windows.Enabled = sources.Enabled = refresh.Enabled =
            advanced.Enabled = software.Enabled = audio.Enabled = idle;
        share.Enabled = !idle || sources.SelectedItem is CaptureSource;
        share.Text = idle ? "Start sharing" : hotkey ? "Stop sharing    ·    Ctrl + Shift + F10" : "Stop sharing";
        share.BackColor = !idle ? Coral : share.Enabled ? Accent : DisabledColor;
        share.ForeColor = !idle || share.Enabled ? Background : Subtle;
        copy.Enabled = live;
        copy.BackColor = live ? Accent : DisabledColor;
        copy.ForeColor = live ? Background : Subtle;
    }

    void OpenAdvanced()
    {
        if (session != null) return;
        using (var form = new ScreenShare()) form.ShowDialog(this);
        Reload();
    }

    void Toggle()
    {
        if (session != null) { End("Sharing stopped. Select Stop screen in VRChat to release the player."); return; }
        if (!(sources.SelectedItem is CaptureSource source)) return;
        try
        {
            session = new Encoder();
            session.Start(source,audio.Checked,software.Checked);
            hotkey = RegisterHotKey(Handle,StopKey,0x4006,(uint)Keys.F10);
            heading.Text = "Starting your share…";
            status.Text = "Connecting to TopazChat…   You can stop at any time.";
            UpdateActions();
            timer.Start();
        }
        catch (InvalidOperationException ex) { End(ex.Message); }
        catch (Exception) { End("Could not launch capture. Extract the entire ZIP and try again."); }
    }

    static string Explain(string code)
    {
        switch (code)
        {
            case "closed": return "Sharing stopped. The selected window closed or was minimized.";
            case "audio": return "Check your default sound output or turn off system audio and retry.";
            case "gpu": case "encode": return "Encoding failed. Try software encoding or close other recording tools.";
            case "timeout": case "connect": case "network": case "slow":
                return "Sharing stopped. Check your connection and TopazChat availability.";
            case "noframe": return "No frame received. Restore the selected window and try again.";
            case "unsupported": return "Windows Graphics Capture is unavailable on this PC.";
            default: return "Capture stopped. Check the source and extracted runtime folder.";
        }
    }

    void Poll()
    {
        if (session == null) return;
        string error = session.Failure;
        if (error != null) { End(Explain(error)); return; }
        if (!live && session.Codec != null)
        {
            live = true;
            Text = "Sharing now  /  Screen Share for VRChat";
            heading.Text = showWindows ? "Sharing an app window" : "Sharing a monitor";
            url.Text = Relay.Playback + session.Session;
            string mode = session.Codec == "libopenh264" ? "540p  /  24 fps  /  CPU" :
                "720p  /  30 fps  /  " + (session.Codec == "h264_nvenc" ? "NVENC" : session.Codec == "h264_amf" ? "AMD" : "Media Foundation");
            status.Text = "Sending   •   " + mode + (audio.Checked ? "   •   System audio on" : "   •   Silent");
            UpdateActions();
            ResetFeedback();
            CopyLink();
        }
        if (room != null && ++polls % 6 == 0)
        {
            room.Poll();
            if (!room.Message.StartsWith("Waiting",StringComparison.Ordinal)) hint.Text=room.Message;
        }
    }

    void CopyLink()
    {
        if (!live) return;
        try
        {
            Clipboard.SetText(url.Text);
            hint.Text = "Copied. In VRChat, take presenter, paste the link and select Share live.";
        }
        catch (ExternalException) { hint.Text = "Clipboard busy. Use Copy link or select and copy the link manually."; }
    }

    void ResetFeedback()
    {
        room = live && feedback.Checked ? new Room(Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), @"..\LocalLow\VRChat\VRChat"), session.Session) : null;
        hint.Text = "In VRChat, take presenter, paste the link and select Share live.";
    }

    void End(string reason)
    {
        timer.Stop();
        if (hotkey) { UnregisterHotKey(Handle,StopKey); hotkey = false; }
        session?.Dispose();
        session=null;
        live=false;
        url.Clear();
        Text = "Screen Share for VRChat";
        heading.Text = "What would you like to share?";
        ResetFeedback();
        status.Text=reason;
        UpdateActions();
    }
}
