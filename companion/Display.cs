using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Device
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string device, int index, ref Device display, int flags);

    public string Label { get; }
    public string Id { get; }

    public Display(string label, string id) { Label = label; Id = id; }

    public static IEnumerable<Display> Available()
    {
        // Match the active interface name used by OBS monitor_capture on Windows.
        const int interfaceName = 1, attached = 1;
        foreach (Screen screen in Screen.AllScreens)
        {
            var device = new Device { Size = Marshal.SizeOf(typeof(Device)) };
            for (int i = 0; EnumDisplayDevices(screen.DeviceName, i, ref device, interfaceName); i++)
            {
                if ((device.Flags & attached) == 0 || string.IsNullOrEmpty(device.Id)) continue;
                string label = screen.DeviceName.Replace(@"\\.\DISPLAY", "Display ") + "  /  " +
                    screen.Bounds.Width + " × " + screen.Bounds.Height + (screen.Primary ? "  /  Primary" : "");
                yield return new Display(label, device.Id);
                break;
            }
        }
    }
}
