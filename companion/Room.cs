using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;

internal static class Relay
{
    public const string Server = "rtmp://topaz.chat/live";
    public const string Playback = "rtspt://topaz.chat/live/";

    public static string NewId()
    {
        byte[] data = new byte[16];
        using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(data);
        return "vrc" + BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();
    }

    public static int Tag(string id)
    {
        int tag = 0;
        foreach (char c in id) tag = (tag * 31 + c) % 1000000;
        return tag;
    }
}

// Optional, local, display-only feedback. Never interpret a log line as a command.
internal sealed class Room
{
    readonly string folder;
    readonly string marker;
    string file;
    long position;
    string partial = "";
    public string Message { get; private set; }

    public Room(string directory, string id)
    {
        folder = directory;
        marker = "[ScreenShare:" + Relay.Tag(id) + ":";
        Poll();
    }

    public void Poll()
    {
        try
        {
            var latest = new DirectoryInfo(folder).GetFiles("output_log_*.txt")
                .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (latest == null) { Message = "Waiting for VRChat."; return; }
            using (var stream = latest.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = stream.Length;
                if (file != latest.FullName || position > length)
                {
                    file = latest.FullName;
                    position = length;
                    partial = "";
                    Message = "Waiting for Share live on this PC.";
                    return;
                }
                if (position == length) return;
                stream.Position = Math.Max(position, length - 65536);
                if (position != stream.Position) partial = "";
                byte[] data = new byte[length - stream.Position];
                int read = stream.Read(data, 0, data.Length);
                position = stream.Position;
                string[] lines = (partial + Encoding.ASCII.GetString(data, 0, read)).Split('\n');
                partial = lines.Last().Length < 4096 ? lines.Last() : "";
                for (int i = 0; i < lines.Length - 1; i++)
                {
                    string line = lines[i].TrimEnd();
                    if (line.EndsWith(marker + "loading]", StringComparison.Ordinal)) Message = "Loading the link in VRChat.";
                    if (line.EndsWith(marker + "playing]", StringComparison.Ordinal)) Message = "Playing in VRChat on this PC.";
                    if (line.EndsWith(marker + "error]", StringComparison.Ordinal)) Message = "Playback error. Try Reconnect in VRChat.";
                    if (line.EndsWith(marker + "ended]", StringComparison.Ordinal)) Message = "Playback ended. Check whether you are still sharing.";
                    if (line.EndsWith(marker + "released]", StringComparison.Ordinal)) Message = "Screen released. Stop sharing separately to end the broadcast.";
                }
            }
        }
        catch (IOException) { Message = "Waiting for a readable VRChat log."; }
        catch (UnauthorizedAccessException) { Message = "VRChat status unavailable."; }
    }
}
