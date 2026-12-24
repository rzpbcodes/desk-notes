// Shared by DeskNotes.exe and DeskNotes-Setup.exe: product constants, install locations, Win32 calls.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeskNotes
{
    static class Product
    {
        public const string Name = "DeskNotes";
        public const string Version = "1.2.0";
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskNotes";
        public const int WM_SHOWALL = 0x8000 + 1, WM_EXITAPP = 0x8000 + 2;

        // A test copy pointed at another data folder (DESKNOTES_DATA) runs as a separate instance.
        static string Suffix
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("DESKNOTES_DATA");
                return string.IsNullOrEmpty(d) ? "" : "." + d.ToLowerInvariant().GetHashCode().ToString("x8");
            }
        }
        public static string MutexName { get { return "DeskNotes.SingleInstance.v1" + Suffix; } }
        public static string WindowTitle { get { return "DeskNotes.Message.Window" + Suffix; } }

        public static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DeskNotes"); }
        }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "DeskNotes.exe"); } }
        public static string StartMenuLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DeskNotes.lnk"); }
        }
        public static string DesktopLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DeskNotes.lnk"); }
        }
        public static string DataDir
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("DESKNOTES_DATA");
                return string.IsNullOrEmpty(d)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskNotes")
                    : d;
            }
        }

        // ---------- Start with Windows ----------

        public static string StartupCommand()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k == null ? null : k.GetValue(Name) as string;
        }

        public static bool StartupEnabled() { return StartupCommand() != null; }

        public static void SetStartup(bool on, string exePath)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, "\"" + exePath + "\"");
                else k.DeleteValue(Name, false);
            }
        }

        // ---------- shortcuts ----------

        public static void CreateShortcut(string linkPath, string target)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            try
            {
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
                Type t = link.GetType();
                t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
                t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(target) });
                t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { target + ",0" });
                t.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "Sticky notes for your desktop" });
                t.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                Marshal.FinalReleaseComObject(link);
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }

        public static void DeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        // ---------- running copy ----------

        // Asks a running DeskNotes to save and exit, then waits until no other process runs the
        // installed .exe (so it can be replaced or deleted). Returns false if one is still running.
        public static bool CloseRunningApp()
        {
            IntPtr h = Native.FindWindow(null, WindowTitle);
            if (h != IntPtr.Zero) Native.PostMessage(h, WM_EXITAPP, IntPtr.Zero, IntPtr.Zero);
            var running = InstalledProcesses();
            foreach (var p in running)
            {
                try { p.WaitForExit(8000); } catch { }
            }
            return InstalledProcesses().Count == 0;
        }

        static List<Process> InstalledProcesses()
        {
            int self = Process.GetCurrentProcess().Id;
            var list = new List<Process>();
            foreach (var p in Process.GetProcessesByName("DeskNotes"))
            {
                try
                {
                    if (p.Id != self && !p.HasExited &&
                        string.Equals(p.MainModule.FileName, InstalledExe, StringComparison.OrdinalIgnoreCase))
                        list.Add(p);
                }
                catch { } // process exited meanwhile, or not ours to inspect
            }
            return list;
        }
    }

    static class Native
    {
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref POINT lParam);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int processId);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd); // 4 = GW_OWNER
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong32(IntPtr hWnd, int index, int value);

        // GWLP_HWNDPARENT on a top-level window sets its owner.
        public static void SetOwner(IntPtr hWnd, IntPtr owner)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, -8, owner);
            else SetWindowLong32(hWnd, -8, owner.ToInt32());
        }

        // The desktop window ("Progman"). Windows it owns stay visible when "show desktop" (Win+D) is used.
        // DESKNOTES_TEST_OWNER lets tests stand in another window, to check recovery when the owner goes away.
        public static IntPtr DesktopWindow()
        {
            string test = Environment.GetEnvironmentVariable("DESKNOTES_TEST_OWNER");
            long h;
            if (!string.IsNullOrEmpty(test) && long.TryParse(test, out h) && IsWindow(new IntPtr(h))) return new IntPtr(h);
            return FindWindow("Progman", null);
        }
    }

    // Draws the app icon, so the tray, the window and the .exe all share one design.
    static class IconArt
    {
        static Color Hex(string h) { return ColorTranslator.FromHtml("#" + h); }

        public static Bitmap Draw(int s)
        {
            var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float m = Math.Max(1f, s * 0.07f);
                var r = new RectangleF(m, m, s - 2 * m, s - 2 * m);
                float fold = r.Width * 0.30f;
                var body = new[] {
                    new PointF(r.Left, r.Top), new PointF(r.Right, r.Top),
                    new PointF(r.Right, r.Bottom - fold), new PointF(r.Right - fold, r.Bottom),
                    new PointF(r.Left, r.Bottom) };
                using (var b = new SolidBrush(Hex("FFD54A"))) g.FillPolygon(b, body);
                using (var b = new SolidBrush(Hex("F2B705"))) g.FillRectangle(b, r.Left, r.Top, r.Width, r.Height * 0.2f);
                using (var b = new SolidBrush(Hex("D99A00")))
                    g.FillPolygon(b, new[] {
                        new PointF(r.Right, r.Bottom - fold), new PointF(r.Right - fold, r.Bottom - fold),
                        new PointF(r.Right - fold, r.Bottom) });

                float pw = Math.Max(1f, s / 16f);
                using (var p = new Pen(Color.FromArgb(150, 90, 60, 0), pw))
                {
                    float x0 = r.Left + r.Width * 0.16f;
                    float[] ys = s < 24 ? new[] { 0.45f, 0.68f } : new[] { 0.40f, 0.57f, 0.74f };
                    for (int i = 0; i < ys.Length; i++)
                    {
                        float x1 = r.Right - r.Width * (i == ys.Length - 1 ? 0.45f : 0.16f);
                        float y = r.Top + r.Height * ys[i];
                        g.DrawLine(p, x0, y, x1, y);
                    }
                }
            }
            return bmp;
        }

        public static Icon Make(int size)
        {
            using (var b = Draw(size)) return Icon.FromHandle(b.GetHicon());
        }

        // Writes a multi-size .ico (PNG entries) for the build script to embed in the .exe.
        public static void WriteIco(string path)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
            var pngs = new List<byte[]>();
            foreach (int sz in sizes)
                using (var bmp = Draw(sz))
                using (var ms = new MemoryStream()) { bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }

            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte d = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    w.Write(d); w.Write(d); w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(pngs[i].Length); w.Write(offset);
                    offset += pngs[i].Length;
                }
                foreach (var png in pngs) w.Write(png);
            }
        }
    }
}
