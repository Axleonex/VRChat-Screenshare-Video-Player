using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class CaptureSource
{
    internal readonly IntPtr Handle;
    internal readonly uint ProcessId;
    readonly string title;
    public override string ToString() => title;

    internal CaptureSource(IntPtr handle, uint process, string text)
    {
        Handle = handle;
        ProcessId = process;
        title = text;
    }

    delegate bool WindowVisitor(IntPtr hwnd, IntPtr data);
    delegate bool MonitorVisitor(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Monitor
    {
        public int size;
        public Rect bounds, work;
        public uint flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string device;
    }

    [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorVisitor callback, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr handle, ref Monitor info);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder title, int capacity);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out uint value, int size);

    internal static List<CaptureSource> Get(bool windows)
    {
        var items = new List<CaptureSource>();
        if (!windows)
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, dc, rect, data) =>
            {
                var info = new Monitor {size = Marshal.SizeOf(typeof(Monitor))};
                if (GetMonitorInfo(monitor, ref info))
                {
                    Rect r = info.bounds;
                    items.Add(new CaptureSource(monitor,0,info.device.Replace(@"\\.\DISPLAY","Display ") +
                        "    •    " + (r.right-r.left) + " × " + (r.bottom-r.top) + ((info.flags&1)!=0 ? "    •    Primary" : "")));
                }
                return true;
            }, IntPtr.Zero);
        }
        else
        {
            int own = Process.GetCurrentProcess().Id;
            var name = new StringBuilder(512);
            EnumWindows((hwnd, unused) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                GetWindowThreadProcessId(hwnd, out uint process);
                if (process == 0 || process == own) return true;
                if (DwmGetWindowAttribute(hwnd, 14, out uint cloaked, 4) == 0 && cloaked != 0) return true;
                if (GetWindowText(hwnd, name, name.Capacity) > 0 && name.ToString() != "Program Manager")
                    items.Add(new CaptureSource(hwnd, process, name.ToString().Replace('\n',' ').Replace('\r',' ')));
                return true;
            },IntPtr.Zero);
        }
        return items;
    }

    internal bool IsCurrent()
    {
        return Get(ProcessId != 0).Exists(s => s.Handle == Handle && s.ProcessId == ProcessId && s.title == title);
    }
}
