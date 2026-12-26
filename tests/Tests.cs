using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

static class Tests
{
    static int count;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        count++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        if (args[0] == "--controller" || args[0] == "--crash" || args[0] == "--controller-close")
        {
            var item = CaptureSource.Get(true).Find(s => s.Handle.ToInt64() == long.Parse(args[1])
                && s.ProcessId == uint.Parse(args[2]) && s.ToString() == "Screen Share synthetic test");
            Check(item != null && item.IsCurrent(), "selected synthetic window");
            using (var encoder = new Encoder())
            {
                encoder.Start(item, false, false);
                var time = System.Diagnostics.Stopwatch.StartNew();
                if (args[0] == "--controller-close")
                {
                    while (time.ElapsedMilliseconds < 6000 && encoder.Failure == null)
                        System.Threading.Thread.Sleep(25);
                    Check(encoder.Codec != null && encoder.Failure == "closed", "expected closed failure, got: " + (encoder.Failure ?? "null"));
                    Console.WriteLine("live " + encoder.Codec);
                    Console.WriteLine("error " + encoder.Failure);
                    return;
                }
                while (time.ElapsedMilliseconds < 2000 && encoder.Failure == null)
                    System.Threading.Thread.Sleep(50);
                Check(encoder.Failure == null && encoder.Codec != null, "native publisher reached receiver");
                Console.WriteLine("live " + encoder.Codec);
                if (args[0] == "--crash") Environment.Exit(0);
            }
            return;
        }
        Check(CaptureSource.Get(false).TrueForAll(s => s.IsCurrent() && s.ProcessId == 0), "monitor selectors");
        using (var window = new Standalone())
        using (var preview = new Bitmap(window.Width, window.Height))
        {
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(-20000, -20000);
            window.ShowInTaskbar = false;
            window.Show();
            window.DrawToBitmap(preview, new Rectangle(Point.Empty, window.Size));
            preview.Save("build/standalone/app.png");
        }

        string id = "vrc0123456789abcdef0123456789abcdef";
        Check(Relay.Tag(id) == 754295, "shared tag");
        Check(Relay.NewId() != Relay.NewId(), "fresh links");
        Check(Relay.Playback == "rtspt://topaz.chat/live/", "player address");
        int displays = 0;
        foreach (Display d in Display.Available())
        {
            Check(d.Id.Length > 0 && d.Label.Length > 0, "local display metadata");
            displays++;
        }
        Console.WriteLine("Detected " + displays + " local displays. No capture.");

        string folder = Directory.CreateDirectory("build/standalone/synthetic-logs").FullName;
        string log = Path.Combine(folder, "output_log_test.txt");
        File.WriteAllText(log, "[ScreenShare:754295:playing]\n");
        var room = new Room(folder, id);
        File.AppendAllText(log, "[ScreenShare:123:playing]\n[ScreenShare:754295:pla");
        room.Poll();
        Check(room.Message.StartsWith("Waiting"), "ignore history, unrelated link and partial lines");
        File.AppendAllText(log, "ying]\r\n");
        room.Poll();
        Check(room.Message.StartsWith("Playing"), "matched feedback");
        File.AppendAllText(log, "[ScreenShare:754295:ended]\n");
        room.Poll();
        Check(room.Message.Contains("still sharing") && !room.Message.Contains("OBS"), "end warns about ongoing capture");
        File.AppendAllText(log, "[ScreenShare:754295:released]\n");
        room.Poll();
        Check(room.Message.StartsWith("Screen released") && room.Message.Contains("Stop sharing") && !room.Message.Contains("OBS"), "release warns about ongoing capture");
        Task.Run(() => Synchronize(int.Parse(args[0]))).GetAwaiter().GetResult();
        Console.WriteLine("PASS  " + count + " companion checks");
    }

    static async Task Synchronize(int port)
    {
        using (var obs = new Obs())
        {
            await obs.Connect("test-only", port);
            Check(!obs.Live && obs.Program == "Away" && obs.Scenes.Length == 2, "connected");
            try { await obs.Start("Away"); throw new Exception("unprepared profile accepted"); }
            catch (InvalidOperationException) { count++; }
            await obs.Prepare();
            Check(obs.Prepared, "dedicated profile");
            try { await obs.AddDisplay(new Display("Missing", "missing")); throw new Exception("unknown display accepted"); }
            catch (InvalidOperationException) { count++; }
            string scene = await obs.AddDisplay(new Display("Test", "device1"));
            Check(scene.StartsWith("Share Test") && obs.Scenes.Length == 3, "new display scene");
            await obs.Select("Monitor");
            Check(obs.Program == "Monitor", "selection");
            try { await obs.Start("Away"); throw new Exception("wrong scene accepted"); }
            catch (InvalidOperationException) { count++; }
            await obs.Start("Monitor");
            Check(obs.Live, "stream started");
            Check(System.Text.RegularExpressions.Regex.IsMatch(obs.Session, "^vrc[a-f0-9]{32}$"), "exact relay input");
            try { await obs.Select("Away"); throw new Exception("live switch accepted"); }
            catch (InvalidOperationException) { count++; }
            await obs.Stop();
            Check(!obs.Live && obs.Session == null, "stopped");
            try { await obs.Start("Monitor"); throw new Exception("foreign profile accepted"); }
            catch (InvalidOperationException) { count++; }
        }
    }
}
