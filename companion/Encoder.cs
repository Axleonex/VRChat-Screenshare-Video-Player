using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class Encoder : IDisposable
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(SafeFileHandle job, int kind, IntPtr settings, int bytes);
    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);

    readonly Process worker = new Process();
    readonly SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
    readonly Stopwatch clock = Stopwatch.StartNew();
    long lastProgress, exitSeenAt;
    volatile string error, codec;
    volatile bool outputDone;
    bool started, disposed;
    internal readonly string Session = Relay.NewId();
    internal string Codec => codec;
    internal string Failure
    {
        get
        {
            if (error != null) return error;
            if (worker.HasExited)
            {
                if (outputDone) return error ?? "capture";
                if (exitSeenAt == 0) exitSeenAt = clock.ElapsedMilliseconds;
                return clock.ElapsedMilliseconds - exitSeenAt > 300 ? (error ?? "capture") : null;
            }
            long delay = clock.ElapsedMilliseconds - Interlocked.Read(ref lastProgress);
            return delay > (codec == null ? 18000 : 6500) ? "timeout" : null;
        }
    }

    internal void Start(CaptureSource source, bool audio, bool software)
    {
        if (started || disposed || !source.IsCurrent()) throw new InvalidOperationException("Refresh the list and select the source again.");
#if CAPTURE_TEST
        const string binary = "CaptureTest.exe", channel = "test";
#else
        const string binary = "Capture.exe";
        string channel = Session;
#endif
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime", binary);
        if (!File.Exists(path)) throw new FileNotFoundException();
        string dir = Path.GetDirectoryName(path);
        foreach (string dll in new[] { "avcodec-63.dll", "avformat-63.dll", "avutil-61.dll", "swscale-10.dll", "swresample-7.dll" })
            if (!File.Exists(Path.Combine(dir, dll)))
                throw new InvalidOperationException("FFmpeg runtime DLLs are missing. Run Install-FFmpeg.cmd first.");
        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION on x64. Only LimitFlags is set.
        const int jobBytes = 144;
        IntPtr settings = Marshal.AllocHGlobal(jobBytes);
        try
        {
            Marshal.Copy(new byte[jobBytes], 0, settings, jobBytes);
            Marshal.WriteInt32(settings,16,0x2000); // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (IntPtr.Size != 8 || job.IsInvalid || !SetInformationJobObject(job,9,settings,jobBytes))
                throw new InvalidOperationException("Windows could not enable safe stop.");
        }
        finally { Marshal.FreeHGlobal(settings); }

        worker.StartInfo = new ProcessStartInfo(path) {
            WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        worker.OutputDataReceived += (sender, e) =>
        {
            if (e.Data == null) { outputDone = true; return; }
            string[] fields = e.Data.Split(' ');
            if (fields.Length == 2 && fields[0] == "error") error = fields[1];
            if (fields.Length == 3 && fields[0] == "live")
            {
                Interlocked.Exchange(ref lastProgress,clock.ElapsedMilliseconds);
                codec = fields[1];
            }
        };
        started = worker.Start();
        if (!started || !AssignProcessToJobObject(job,worker.Handle))
            throw new InvalidOperationException("Windows could not attach safe stop.");
        worker.BeginOutputReadLine();
        // No stream identifier, source title or destination on the command line.
        worker.StandardInput.WriteLine("{0} {1} {2} {3} {4}", unchecked((ulong)source.Handle.ToInt64()),
            source.ProcessId, audio ? 1 : 0, software ? 1 : 0, channel);
        worker.StandardInput.Close();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        job.Dispose();
        try
        {
            if (started && !worker.WaitForExit(350)) worker.Kill();
        }
        catch (InvalidOperationException) { } // worker already gone
        finally { worker.Dispose(); }
    }
}
