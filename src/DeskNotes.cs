// DeskNotes - simple sticky notes for the Windows desktop.
// Built with the C# compiler that ships with Windows (.NET Framework 4.x), so C# 5 syntax only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("DeskNotes")]
[assembly: System.Reflection.AssemblyProduct("DeskNotes")]
[assembly: System.Reflection.AssemblyVersion(DeskNotes.Product.Version)]
[assembly: System.Reflection.AssemblyFileVersion(DeskNotes.Product.Version)]

namespace DeskNotes
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--write-icon")
            {
                IconArt.WriteIco(args[1]);
                return 0;
            }

            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 1 && args[0] == "--uninstall")
            {
                Uninstall(args.Contains("--quiet"));
                return 0;
            }

            bool created;
            using (var mutex = new Mutex(true, Product.MutexName, out created))
            {
                if (!created)
                {
                    // Already running: ask the running copy to bring its notes forward.
                    IntPtr h = Native.FindWindow(null, Product.WindowTitle);
                    if (h != IntPtr.Zero)
                    {
                        Native.AllowSetForegroundWindow(-1);
                        Native.PostMessage(h, Product.WM_SHOWALL, IntPtr.Zero, IntPtr.Zero);
                    }
                    return 0;
                }

                using (var g = Graphics.FromHwnd(IntPtr.Zero)) UI.Scale = g.DpiX / 96f;
                Application.Run(new App());
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        // Run from Windows Settings > Apps. Notes in %APPDATA%\DeskNotes are kept.
        static void Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show(
                    "Remove DeskNotes from this computer?\n\nYour notes stay in " + Product.DataDir + ".",
                    "Uninstall DeskNotes", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            Product.CloseRunningApp();
            try { Product.SetStartup(false, null); } catch { }
            Product.DeleteFile(Product.StartMenuLink);
            Product.DeleteFile(Product.DesktopLink);
            try { Registry.CurrentUser.DeleteSubKeyTree(Product.UninstallKey, false); } catch { }

            string dir = Product.InstallDir;
            if (Directory.Exists(dir))
            {
                // This .exe may be the one in the folder, so delete the folder just after we exit.
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + dir + "\"")
                    { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
            }
            if (!quiet) MessageBox.Show("DeskNotes has been removed.", "Uninstall DeskNotes");
        }
    }

    public class NoteData
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public string Color { get; set; }
        public bool OnTop { get; set; }
        public bool Folded { get; set; }  // rolled up to the top bar; H keeps the unfolded height
        public bool Hidden { get; set; }  // minimized to the tray
        public List<ReminderData> Reminders { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
    }

    static class UI
    {
        public static float Scale = 1f;
        public static readonly Color Ink = Color.FromArgb(38, 38, 38);
        public static readonly Color DoneInk = Color.FromArgb(150, 150, 150);

        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static Color Hex(string h) { return ColorTranslator.FromHtml("#" + h); }

        public static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    static class Palette
    {
        public static readonly string[] Names = { "Yellow", "Green", "Pink", "Blue", "Purple", "Gray" };
        static readonly string[] Body = { "FFF7C7", "E4F5D6", "FFE3EE", "DDEEFF", "ECE4FF", "F3F3F3" };
        static readonly string[] Head = { "FFEC94", "CDEBB5", "FFCADD", "C2DEFC", "DACDFF", "E2E2E2" };

        static int Index(string n) { int i = Array.IndexOf(Names, n); return i < 0 ? 0 : i; }
        public static bool IsKnown(string n) { return Array.IndexOf(Names, n) >= 0; }
        public static Color BodyOf(string n) { return UI.Hex(Body[Index(n)]); }
        public static Color HeaderOf(string n) { return UI.Hex(Head[Index(n)]); }
    }

    public class ReminderData
    {
        const string Format = "yyyy-MM-ddTHH:mm";
        public string At { get; set; }    // local time
        public string Text { get; set; }

        public DateTime When()
        {
            DateTime d;
            return DateTime.TryParseExact(At, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MaxValue;
        }

        public static string Stamp(DateTime t) { return t.ToString(Format, CultureInfo.InvariantCulture); }

        // "Today 5:00 PM", "Tomorrow 9:00 AM", "Friday 6:30 PM", "3 Jan 9:00 AM"
        public static string Friendly(DateTime t)
        {
            string time = t.ToString("t");
            DateTime today = DateTime.Today;
            if (t.Date == today) return "Today " + time;
            if (t.Date == today.AddDays(1)) return "Tomorrow " + time;
            if (t.Date == today.AddDays(-1)) return "Yesterday " + time;
            if (t.Date > today && t.Date < today.AddDays(7)) return t.ToString("dddd") + " " + time;
            return t.ToString(t.Year == today.Year ? "d MMM" : "d MMM yyyy") + " " + time;
        }
    }

    public class TrashItem
    {
        public string DeletedAt { get; set; }
        public NoteData Note { get; set; }
    }

    public class Settings
    {
        public bool? KeepOnDesktop { get; set; } // null means the default: on
    }

    // Hidden window: receives the global hotkeys, "show yourself" from a second launch,
    // "save and exit" from the installer or uninstaller, and Explorer restarts.
    class MsgWindow : NativeWindow, IDisposable
    {
        const int WM_HOTKEY = 0x0312;
        static readonly int WM_TASKBARCREATED = Native.RegisterWindowMessage("TaskbarCreated");

        public event EventHandler ShowAllRequested;
        public event Action<int> HotKeyPressed;
        public event EventHandler ExitRequested;
        public event EventHandler ShellRestarted;

        public MsgWindow()
        {
            var cp = new CreateParams();
            cp.Caption = Product.WindowTitle;
            CreateHandle(cp);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Product.WM_SHOWALL) { if (ShowAllRequested != null) ShowAllRequested(this, EventArgs.Empty); return; }
            if (m.Msg == WM_HOTKEY) { if (HotKeyPressed != null) HotKeyPressed(m.WParam.ToInt32()); return; }
            if (m.Msg == Product.WM_EXITAPP) { if (ExitRequested != null) ExitRequested(this, EventArgs.Empty); return; }
            if (m.Msg == WM_TASKBARCREATED && ShellRestarted != null) ShellRestarted(this, EventArgs.Empty);
            base.WndProc(ref m);
        }

        public void Dispose() { DestroyHandle(); }
    }

    class App : ApplicationContext
    {
        public static Icon AppIcon;
        const int HotKeyNew = 1, HotKeyHide = 2;
        const int TrashLimit = 30, TrashDays = 30;

        readonly string dataDir, dataFile, trashFile, settingsFile;
        readonly List<NoteForm> notes = new List<NoteForm>();
        readonly List<ReminderPopup> popups = new List<ReminderPopup>();
        readonly List<TrashItem> trash;
        readonly Settings settings;
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer saveTimer, tickTimer;
        readonly MsgWindow msg;
        ToolStripMenuItem startupItem, notesItem, deletedItem, desktopItem, hideItem;
        bool saveErrorShown, exited, allHidden, minimizeHintShown, deleteHintShown;

        public App()
        {
            dataDir = Product.DataDir;
            Directory.CreateDirectory(dataDir);
            dataFile = Path.Combine(dataDir, "notes.json");
            trashFile = Path.Combine(dataDir, "deleted.json");
            settingsFile = Path.Combine(dataDir, "settings.json");

            settings = ReadJson<Settings>(settingsFile) ?? new Settings();
            trash = ReadJson<List<TrashItem>>(trashFile) ?? new List<TrashItem>();
            trash.RemoveAll(t => t == null || t.Note == null || DeletedAt(t) < DateTime.Now.AddDays(-TrashDays));

            AppIcon = IconArt.Make(SystemInformation.SmallIconSize.Width);

            saveTimer = new System.Windows.Forms.Timer { Interval = 700 };
            saveTimer.Tick += delegate { Save(); };
            tickTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            tickTimer.Tick += delegate { Tick(); };

            tray = new NotifyIcon { Icon = AppIcon, Text = "DeskNotes", ContextMenuStrip = BuildTrayMenu(), Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowAll(); };

            msg = new MsgWindow();
            msg.ShowAllRequested += delegate { ShowAll(); };
            msg.HotKeyPressed += id => { if (id == HotKeyHide) ToggleHideAll(); else NewNote(null); };
            msg.ExitRequested += delegate { ExitApp(); };
            msg.ShellRestarted += delegate { Tick(); };
            const uint mods = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
            Native.RegisterHotKey(msg.Handle, HotKeyNew, mods, (uint)Keys.N);
            Native.RegisterHotKey(msg.Handle, HotKeyHide, mods, (uint)Keys.H);

            SystemEvents.SessionEnding += delegate { Save(); };
            Application.ApplicationExit += delegate { Save(); };

            // If startup points at a copy that no longer exists (moved or deleted), point it at this one.
            string cmd = Product.StartupCommand();
            if (cmd != null && !File.Exists(cmd.Trim('"'))) SetStartup(true);
            LoadNotes();

            tickTimer.Start();
            Tick(); // reminders that came due while DeskNotes was closed
        }

        public bool KeepOnDesktop { get { return settings.KeepOnDesktop != false; } }

        ContextMenuStrip BuildTrayMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add(new ToolStripMenuItem("New note", null, delegate { NewNote(null); }) { ShortcutKeyDisplayString = "Ctrl+Alt+N" });
            m.Items.Add("Show all notes", null, delegate { ShowAll(); });
            hideItem = new ToolStripMenuItem("Hide all notes", null, delegate { ToggleHideAll(); }) { ShortcutKeyDisplayString = "Ctrl+Alt+H" };
            m.Items.Add(hideItem);
            notesItem = new ToolStripMenuItem("Notes");
            m.Items.Add(notesItem);
            deletedItem = new ToolStripMenuItem("Recently deleted");
            m.Items.Add(deletedItem);
            m.Items.Add(new ToolStripSeparator());
            desktopItem = new ToolStripMenuItem("Keep notes on the desktop", null, delegate { ToggleKeepOnDesktop(); })
            {
                ToolTipText = "Notes stay visible when you show the desktop (Win+D)"
            };
            m.Items.Add(desktopItem);
            startupItem = new ToolStripMenuItem("Start with Windows", null, delegate { ToggleStartup(); });
            m.Items.Add(startupItem);
            m.Items.Add("Open notes folder", null, delegate { Process.Start("explorer.exe", "\"" + dataDir + "\""); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Exit", null, delegate { ExitApp(); });
            m.Opening += delegate
            {
                hideItem.Text = allHidden ? "Show hidden notes" : "Hide all notes";
                desktopItem.Checked = KeepOnDesktop;
                startupItem.Checked = Product.StartupEnabled();

                // One entry per note, so a single minimized or folded note can be brought back.
                notesItem.DropDownItems.Clear();
                foreach (var n in notes)
                {
                    var note = n;
                    string title = Shorten(note.Title(), 40);
                    if (note.Data.Hidden) title += "   (minimized)";
                    notesItem.DropDownItems.Add(new ToolStripMenuItem(title, null, delegate { Reveal(note); }));
                }
                notesItem.Enabled = notes.Count > 0;

                deletedItem.DropDownItems.Clear();
                foreach (var t in trash)
                {
                    var item = t;
                    string title = Shorten(NoteForm.TitleOf(item.Note.Text), 36) + "   (" + Ago(DeletedAt(item)) + ")";
                    deletedItem.DropDownItems.Add(new ToolStripMenuItem(title, null, delegate { Restore(item); }) { ToolTipText = "Restore this note" });
                }
                if (trash.Count > 0)
                {
                    deletedItem.DropDownItems.Add(new ToolStripSeparator());
                    deletedItem.DropDownItems.Add("Empty this list", null, delegate { trash.Clear(); SaveTrash(); });
                }
                deletedItem.Enabled = trash.Count > 0;
            };
            return m;
        }

        static string Shorten(string s, int max) { return s.Length > max ? s.Substring(0, max) + "..." : s; }

        static DateTime DeletedAt(TrashItem t)
        {
            var r = new ReminderData { At = t.DeletedAt };
            DateTime d = r.When();
            return d == DateTime.MaxValue ? DateTime.Now : d;
        }

        static string Ago(DateTime t)
        {
            TimeSpan s = DateTime.Now - t;
            if (s.TotalMinutes < 1) return "just now";
            if (s.TotalMinutes < 60) return (int)s.TotalMinutes + " min ago";
            if (s.TotalHours < 24) return (int)s.TotalHours + " h ago";
            int days = (int)s.TotalDays;
            return days == 1 ? "yesterday" : days + " days ago";
        }

        public void ToggleStartup() { SetStartup(!Product.StartupEnabled()); }

        void SetStartup(bool on)
        {
            try { Product.SetStartup(on, Application.ExecutablePath); }
            catch (Exception ex) { MessageBox.Show("Could not change the startup setting:\n" + ex.Message, "DeskNotes"); }
        }

        public void ToggleKeepOnDesktop()
        {
            settings.KeepOnDesktop = !KeepOnDesktop;
            try { WriteJson(settingsFile, settings, false); } catch { }
            foreach (var n in notes) n.ApplyDesktopMode();
        }

        // ---------- loading and saving ----------

        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }

        static T ReadJson<T>(string path) where T : class
        {
            try
            {
                if (!File.Exists(path)) return null;
                return Json().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { return null; }
        }

        // Write to a temp file, then swap it in, so a crash mid-write never leaves a half-written file.
        static void WriteJson(string path, object value, bool keepBackup)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Json().Serialize(value), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, keepBackup ? path + ".bak" : null, true);
            else File.Move(tmp, path);
        }

        void LoadNotes()
        {
            bool firstRun = !File.Exists(dataFile);
            List<NoteData> list = null;
            if (!firstRun)
            {
                list = ReadJson<List<NoteData>>(dataFile);
                if (list == null)
                {
                    // Keep the unreadable file aside rather than overwrite it, then fall back to the backup.
                    try { File.Copy(dataFile, Path.Combine(dataDir, "notes.unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json")); }
                    catch { }
                    list = ReadJson<List<NoteData>>(dataFile + ".bak");
                }
            }
            if (list == null) list = new List<NoteData>();
            if (firstRun) list.Add(WelcomeNote());
            foreach (var d in list) if (d != null) AddNote(d, false);
            if (notes.Count == 0) NewNote(null);
        }

        static NoteData WelcomeNote()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = UI.S(280), h = UI.S(250);
            string u = NoteForm.Unchecked + " ", c = NoteForm.Checked + " ";
            return new NoteData
            {
                Id = NewId(), Color = "Yellow", W = w, H = h,
                X = wa.Right - w - UI.S(40), Y = wa.Top + UI.S(40),
                Text = "Welcome to DeskNotes\n" +
                       u + "Click a box to tick it off\n" +
                       u + "Ctrl+T turns a line into a task\n" +
                       u + "The bell sets a reminder\n" +
                       u + "Ctrl+Alt+N makes a note from anywhere\n" +
                       u + "Ctrl+Alt+H hides or shows all notes\n" +
                       c + "Find all notes from the tray icon"
            };
        }

        static string NewId() { return Guid.NewGuid().ToString("N"); }

        static void Normalize(NoteData d)
        {
            if (string.IsNullOrEmpty(d.Id)) d.Id = NewId();
            if (d.Text == null) d.Text = "";
            if (d.Reminders == null) d.Reminders = new List<ReminderData>();
            d.Reminders.RemoveAll(r => r == null || r.When() == DateTime.MaxValue);
            if (!Palette.IsKnown(d.Color)) d.Color = "Yellow";
            if (d.W < NoteForm.MinWidth) d.W = Math.Max(UI.S(260), NoteForm.MinWidth);
            if (d.H < UI.S(110)) d.H = UI.S(240);

            // A note whose title bar is off every screen (monitor unplugged, resolution changed) comes back on screen.
            var titleBar = new Rectangle(d.X, d.Y, d.W, UI.S(30));
            bool visible = Screen.AllScreens.Any(s =>
            {
                var r = Rectangle.Intersect(s.WorkingArea, titleBar);
                return r.Width >= UI.S(40) && r.Height >= UI.S(10);
            });
            if (!visible)
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                d.X = wa.Left + UI.S(60);
                d.Y = wa.Top + UI.S(60);
            }
        }

        public void ScheduleSave()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void Save()
        {
            saveTimer.Stop();
            if (exited) return;
            try
            {
                foreach (var n in notes) { n.Tidy(); n.SyncData(); }
                WriteJson(dataFile, notes.Select(n => n.Data).ToList(), true);
            }
            catch (Exception ex)
            {
                if (!saveErrorShown)
                {
                    saveErrorShown = true;
                    tray.ShowBalloonTip(6000, "DeskNotes could not save", ex.Message, ToolTipIcon.Error);
                }
            }
        }

        void SaveTrash()
        {
            try { WriteJson(trashFile, trash, false); } catch { }
        }

        // ---------- notes ----------

        NoteForm AddNote(NoteData d, bool activate)
        {
            Normalize(d);
            var f = new NoteForm(this, d);
            notes.Add(f);
            if (!d.Hidden && !allHidden) f.Show();
            if (activate) { f.Activate(); f.FocusText(); }
            return f;
        }

        public bool HasNote(NoteForm n) { return notes.Contains(n); }

        public void NewNote(NoteForm near)
        {
            if (allHidden) UnhideAll();
            int w = UI.S(260), h = UI.S(240);
            var d = new NoteData { Id = NewId(), Text = "", Color = near != null ? near.Data.Color : "Yellow", W = w, H = h };
            if (near != null)
            {
                d.X = near.Left + UI.S(30);
                d.Y = near.Top + UI.S(30);
            }
            else
            {
                var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                int off = (notes.Count % 6) * UI.S(28);
                d.X = wa.Right - w - UI.S(40) - off;
                d.Y = wa.Top + UI.S(40) + off;
            }
            AddNote(d, true);
            ScheduleSave();
        }

        // Deleted notes go to "Recently deleted" in the tray menu (empty ones are just dropped).
        public void DeleteNote(NoteForm f)
        {
            f.SyncData();
            if (f.Data.Text.Trim().Length > 0)
            {
                trash.Insert(0, new TrashItem { DeletedAt = ReminderData.Stamp(DateTime.Now), Note = f.Data });
                if (trash.Count > TrashLimit) trash.RemoveRange(TrashLimit, trash.Count - TrashLimit);
                SaveTrash();
                if (!deleteHintShown)
                {
                    deleteHintShown = true;
                    tray.ShowBalloonTip(4000, "Note deleted", "Changed your mind? Tray icon > Recently deleted.", ToolTipIcon.None);
                }
            }
            notes.Remove(f);
            f.CloseForGood();
            Save();
        }

        void Restore(TrashItem t)
        {
            trash.Remove(t);
            SaveTrash();
            t.Note.Hidden = false;
            if (allHidden) UnhideAll();
            AddNote(t.Note, true);
            Save();
        }

        public void Reveal(NoteForm n)
        {
            if (!HasNote(n)) return;
            if (allHidden) UnhideAll();
            n.BringUp();
            n.Activate();
        }

        public void ShowAll()
        {
            if (allHidden) UnhideAll();
            if (notes.Count == 0) { NewNote(null); return; }
            foreach (var n in notes) n.BringUp();
            notes[notes.Count - 1].Activate();
        }

        public void NoteMinimized()
        {
            ScheduleSave();
            if (minimizeHintShown) return;
            minimizeHintShown = true;
            tray.ShowBalloonTip(4000, "Note minimized", "Click the DeskNotes tray icon to bring your notes back.", ToolTipIcon.None);
        }

        // ---------- hide all (Ctrl+Alt+H) ----------

        public void ToggleHideAll()
        {
            if (allHidden) UnhideAll();
            else HideAll();
        }

        void HideAll()
        {
            allHidden = true;
            foreach (var n in notes) if (n.Visible) n.Hide();
            tray.Text = "DeskNotes: notes hidden (Ctrl+Alt+H shows them)";
        }

        void UnhideAll()
        {
            allHidden = false;
            tray.Text = "DeskNotes";
            foreach (var n in notes) if (!n.Data.Hidden && !n.Visible) n.Show();
        }

        // ---------- every few seconds: reminders, and notes that should be on screen ----------

        void Tick()
        {
            if (exited) return;
            DateTime now = DateTime.Now;
            bool changed = false;
            foreach (var n in notes.ToList())
            {
                var note = n;
                if (!allHidden && !note.Data.Hidden && (note.IsDisposed || !note.IsHandleCreated || !note.Visible))
                    note = Revive(note);
                note.ApplyDesktopMode();

                var due = note.Data.Reminders.Where(r => r.When() <= now).OrderBy(r => r.When()).ToList();
                foreach (var r in due)
                {
                    note.Data.Reminders.Remove(r);
                    ShowReminder(note, r, (now - r.When()).TotalMinutes >= 2);
                    changed = true;
                }
                if (due.Count > 0) note.UpdateBell();
            }
            if (changed) Save();
        }

        // A note that should be visible but is not: its window was taken down from outside
        // (Explorer restarting destroys windows the desktop owns). Show it again, rebuilding it if needed.
        NoteForm Revive(NoteForm n)
        {
            try
            {
                if (!n.IsDisposed && n.IsHandleCreated) { n.Show(); return n; }
            }
            catch { }
            try { n.SyncData(); } catch { }
            var fresh = new NoteForm(this, n.Data);
            notes[notes.IndexOf(n)] = fresh;
            try { n.CloseForGood(); n.Dispose(); } catch { }
            fresh.Show();
            return fresh;
        }

        void ShowReminder(NoteForm note, ReminderData r, bool missed)
        {
            var p = new ReminderPopup(this, note, r, missed);
            popups.Add(p);
            p.FormClosed += delegate { popups.Remove(p); LayoutPopups(); };
            LayoutPopups();
            p.Show();
            System.Media.SystemSounds.Asterisk.Play();
        }

        void LayoutPopups()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            int y = wa.Bottom - UI.S(16);
            foreach (var p in popups)
            {
                y -= p.Height;
                p.Location = new Point(wa.Right - p.Width - UI.S(16), y);
                y -= UI.S(10);
            }
        }

        public void Snooze(NoteForm note, ReminderData r, int minutes)
        {
            if (!HasNote(note)) return;
            r.At = ReminderData.Stamp(DateTime.Now.AddMinutes(minutes));
            note.Data.Reminders.Add(r);
            note.UpdateBell();
            Save();
        }

        void ExitApp()
        {
            Save();
            exited = true;
            tickTimer.Stop();
            foreach (var p in popups.ToList()) p.Close();
            foreach (var n in notes.ToList()) n.CloseForGood();
            Native.UnregisterHotKey(msg.Handle, HotKeyNew);
            Native.UnregisterHotKey(msg.Handle, HotKeyHide);
            msg.Dispose();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    class NoteForm : Form
    {
        public const char Unchecked = '\u2610', Checked = '\u2611';
        static readonly Keys[] CtrlAllowed = {
            Keys.A, Keys.C, Keys.X, Keys.Z, Keys.Y, Keys.Back, Keys.Delete, Keys.Insert,
            Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown,
            Keys.ControlKey, Keys.ShiftKey, Keys.Menu };

        public static int MinWidth { get { return UI.S(240); } }
        static int HeaderHeight { get { return UI.S(30); } }

        public readonly NoteData Data;
        readonly App app;
        readonly Panel header;
        readonly RichTextBox box;
        readonly Label btnNew, btnTask, btnBell, btnColor, btnPin, btnFold, btnMin, btnDelete, titleLabel;
        readonly ToolTip tips = new ToolTip();
        readonly ContextMenuStrip colorMenu;
        readonly Font textFont, doneFont, boxFont, glyphFont, titleFont;
        Color iconIdle;
        bool formatting, textDirty, closingForGood;
        static readonly Color BellInk = Color.FromArgb(196, 92, 0); // bell colour while a reminder is set
        DateTime lastHeaderDown = DateTime.MinValue;
        Point lastHeaderPoint;

        public NoteForm(App app, NoteData data)
        {
            this.app = app;
            Data = data;

            SuspendLayout();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            MaximizeBox = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            Text = "DeskNotes";
            Icon = App.AppIcon;
            MinimumSize = new Size(MinWidth, UI.S(110));
            Bounds = new Rectangle(data.X, data.Y, data.W, data.H);
            TopMost = data.OnTop;

            textFont = new Font("Segoe UI", 11f);
            doneFont = new Font(textFont, FontStyle.Strikeout);
            boxFont = new Font("Segoe UI Symbol", 11f); // monochrome task boxes (avoids the colour emoji)
            glyphFont = new Font("Segoe MDL2 Assets", 9.5f);
            titleFont = new Font("Segoe UI Semibold", 9.5f);

            header = new Panel();
            header.MouseDown += HeaderMouseDown;
            header.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) colorMenu.Show(header, e.Location); };
            Controls.Add(header);

            // Shown in the top bar only while the note is folded.
            titleLabel = new Label
            {
                AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Visible = false,
                Font = titleFont, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent
            };
            titleLabel.MouseDown += HeaderMouseDown;
            titleLabel.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) colorMenu.Show(titleLabel, e.Location); };
            header.Controls.Add(titleLabel);

            btnNew = MakeButton("\uE710", "New note (Ctrl+N)", () => app.NewNote(this));
            btnTask = MakeButton("\uE73A", "Task box on this line (Ctrl+T)", () => { box.Focus(); ToggleTasks(); });
            btnBell = MakeButton("\uEA8F", "", ShowReminderMenu);
            btnColor = MakeButton("\uE712", "Colour and options", () => colorMenu.Show(btnColor, new Point(0, btnColor.Height)));
            btnPin = MakeButton("", "", () => SetOnTop(!TopMost));
            btnFold = MakeButton("", "", () => SetFolded(!Data.Folded));
            btnMin = MakeButton("\uE921", "Minimize to the tray", Minimize);
            btnDelete = MakeButton("\uE74D", "Delete note (restore it from the tray icon)", Delete);

            box = new RichTextBox
            {
                BorderStyle = BorderStyle.None,
                Font = textFont,
                ForeColor = UI.Ink,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = true,
                Text = data.Text
            };
            box.TextChanged += delegate { if (!formatting) { textDirty = true; app.ScheduleSave(); } };
            box.KeyDown += BoxKeyDown;
            box.MouseUp += BoxMouseUp;
            box.LinkClicked += (s, e) => { try { Process.Start(e.LinkText); } catch { } };
            box.ContextMenuStrip = BuildTextMenu();
            Controls.Add(box);

            colorMenu = BuildColorMenu();
            ApplyColor(data.Color);
            UpdatePin();
            UpdateBell();
            ApplyFold();
            ResumeLayout(false);

            LocationChanged += delegate { app.ScheduleSave(); };
            SizeChanged += delegate { LayoutParts(); app.ScheduleSave(); };
            Shown += delegate { FormatTasks(true); box.Select(box.TextLength, 0); ApplyDesktopMode(); };
        }

        // ---------- window chrome ----------

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: keep notes out of Alt+Tab and the taskbar
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int round = 2; // Windows 11 rounded corners; ignored on Windows 10
            Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
            ApplyBorder();
            ApplyDesktopMode();
        }

        void ApplyBorder()
        {
            if (!IsHandleCreated) return;
            Color c = UI.Blend(Palette.HeaderOf(Data.Color), Color.Black, 0.15f);
            int v = c.R | (c.G << 8) | (c.B << 16);
            Native.DwmSetWindowAttribute(Handle, 34, ref v, 4);
        }

        // Borderless window: report the outer strips as resize edges.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || m.Result != (IntPtr)1) return;
            long lp = m.LParam.ToInt64();
            Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int g = UI.S(8), c = UI.S(18), w = ClientSize.Width, h = ClientSize.Height;
            bool left = p.X < g, right = p.X >= w - g, bottom = p.Y >= h - g;
            if (p.X >= w - c && p.Y >= h - c && (right || bottom)) m.Result = (IntPtr)17;
            else if (p.X < c && p.Y >= h - c && (left || bottom)) m.Result = (IntPtr)16;
            else if (left) m.Result = (IntPtr)10;
            else if (right) m.Result = (IntPtr)11;
            else if (bottom) m.Result = (IntPtr)15;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 does nothing; notes are deleted with the x button.
            if (!closingForGood && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        // Drag the top bar to move; double-click it to fold or unfold.
        // (Double-clicks are detected here because the drag loop swallows the normal double-click event.)
        void HeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point p = Cursor.Position;
            Size dc = SystemInformation.DoubleClickSize;
            bool doubleClick = (DateTime.Now - lastHeaderDown).TotalMilliseconds <= SystemInformation.DoubleClickTime
                && Math.Abs(p.X - lastHeaderPoint.X) <= dc.Width && Math.Abs(p.Y - lastHeaderPoint.Y) <= dc.Height;
            if (doubleClick)
            {
                lastHeaderDown = DateTime.MinValue;
                SetFolded(!Data.Folded);
                return;
            }
            lastHeaderDown = DateTime.Now;
            lastHeaderPoint = p;
            Native.ReleaseCapture();
            Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
        }

        void LayoutParts()
        {
            if (titleLabel == null || btnDelete == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            int hh = HeaderHeight, bw = UI.S(28);
            header.SetBounds(0, 0, w, hh);
            btnNew.SetBounds(UI.S(3), 0, bw, hh);
            int x = w - UI.S(3) - bw;
            var right = Data.Folded
                ? (Data.Reminders.Count > 0 ? new[] { btnMin, btnFold, btnPin, btnBell } : new[] { btnMin, btnFold, btnPin })
                : new[] { btnDelete, btnMin, btnFold, btnPin, btnColor, btnBell, btnTask };
            foreach (var b in right)
            {
                b.SetBounds(x, 0, bw, hh);
                x -= bw;
            }
            int titleLeft = btnNew.Right + UI.S(2);
            titleLabel.SetBounds(titleLeft, 0, Math.Max(0, x + bw - titleLeft - UI.S(4)), hh);
            if (!Data.Folded)
            {
                int top = hh + UI.S(6), left = UI.S(12), rightPad = UI.S(6), bottom = UI.S(10);
                box.SetBounds(left, top, w - left - rightPad, h - top - bottom);
            }
        }

        public void SetFolded(bool fold)
        {
            if (fold == Data.Folded) return;
            if (fold) Data.H = Height;
            Data.Folded = fold;
            ApplyFold();
            if (!fold) box.Focus();
            app.ScheduleSave();
        }

        void ApplyFold()
        {
            bool f = Data.Folded;
            if (f)
            {
                MinimumSize = new Size(MinWidth, HeaderHeight);
                Height = HeaderHeight;
            }
            else
            {
                MinimumSize = new Size(MinWidth, UI.S(110));
                Height = Math.Max(Data.H, UI.S(110));
            }
            box.Visible = !f;
            btnTask.Visible = btnColor.Visible = btnDelete.Visible = !f;
            btnBell.Visible = !f || Data.Reminders.Count > 0;
            titleLabel.Visible = f;
            titleLabel.Text = Title();
            btnFold.Text = f ? "\uE70D" : "\uE70E";
            tips.SetToolTip(btnFold, f ? "Unfold (or double-click the top bar)" : "Fold up to the top bar (or double-click it)");
            LayoutParts();
        }

        void Minimize()
        {
            Data.Hidden = true;
            Hide();
            app.NoteMinimized();
        }

        // First non-empty line, without its task box: the folded title and the tray menu entry.
        public string Title() { return TitleOf(box.Text); }

        public static string TitleOf(string text)
        {
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length > 0 && IsBox(line[0])) line = line.Substring(1).Trim();
                if (line.Length > 0) return line;
            }
            return "Empty note";
        }

        // "Keep notes on the desktop": owned by the desktop window, a note stays visible when
        // "show desktop" (Win+D) raises the desktop, and otherwise sits among normal windows as usual.
        // Applied after the window is shown (WinForms resets the owner while creating it) and
        // re-checked every few seconds, which also re-attaches notes after Explorer restarts.
        public void ApplyDesktopMode()
        {
            if (!IsHandleCreated) return;
            IntPtr want = app.KeepOnDesktop ? Native.DesktopWindow() : IntPtr.Zero;
            if (Native.GetWindow(Handle, 4) != want) Native.SetOwner(Handle, want);
        }

        Color IdleColor(Label l)
        {
            return l == btnBell && Data.Reminders.Count > 0 ? BellInk : iconIdle;
        }

        // ---------- reminders ----------

        public void UpdateBell()
        {
            if (btnBell == null) return;
            var next = Data.Reminders.OrderBy(r => r.When()).FirstOrDefault();
            btnBell.ForeColor = IdleColor(btnBell);
            tips.SetToolTip(btnBell, next == null
                ? "Set a reminder"
                : "Reminder: " + ReminderData.Friendly(next.When()) + (Data.Reminders.Count > 1 ? " (+" + (Data.Reminders.Count - 1) + " more)" : ""));
            btnBell.Visible = !Data.Folded || Data.Reminders.Count > 0;
            LayoutParts();
        }

        void ShowReminderMenu()
        {
            if (Data.Reminders.Count == 0) { AddReminder(); return; }
            var m = new ContextMenuStrip();
            m.Items.Add("Set a reminder...", null, delegate { AddReminder(); });
            m.Items.Add(new ToolStripSeparator());
            foreach (var r in Data.Reminders.OrderBy(x => x.When()).ToList())
            {
                var rem = r;
                string text = rem.Text.Length > 36 ? rem.Text.Substring(0, 36) + "..." : rem.Text;
                var item = new ToolStripMenuItem(ReminderData.Friendly(rem.When()) + "  \u2014  " + text);
                item.DropDownItems.Add("Cancel this reminder", null, delegate
                {
                    Data.Reminders.Remove(rem);
                    UpdateBell();
                    app.ScheduleSave();
                });
                m.Items.Add(item);
            }
            m.Show(btnBell, new Point(0, btnBell.Height));
        }

        void AddReminder()
        {
            string prefill = CurrentTaskText() ?? Title();
            if (prefill == "Empty note") prefill = "";
            using (var d = new ReminderDialog(prefill))
            {
                var wa = Screen.FromControl(this).WorkingArea;
                int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - d.Width));
                int y = Math.Max(wa.Top, Math.Min(Top + HeaderHeight, wa.Bottom - d.Height));
                d.Location = new Point(x, y);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Data.Reminders.Add(new ReminderData
                {
                    At = ReminderData.Stamp(d.When),
                    Text = d.ReminderText.Length > 0 ? d.ReminderText : Title()
                });
            }
            UpdateBell();
            app.ScheduleSave();
        }

        // Text of the unticked task the caret is on, if any.
        string CurrentTaskText()
        {
            if (Data.Folded) return null;
            int ls, le;
            string line = CurrentLine(out ls, out le);
            if (line.Length == 0 || line[0] != Unchecked) return null;
            string t = line.Substring(1).Trim();
            return t.Length > 0 ? t : null;
        }

        int FindOpenTask(string text)
        {
            string t = box.Text, want = (text ?? "").Trim();
            for (int i = 0; i < t.Length; )
            {
                int nl = t.IndexOf('\n', i);
                if (nl < 0) nl = t.Length;
                if (nl > i && t[i] == Unchecked && t.Substring(i + 1, nl - i - 1).Trim() == want) return i;
                i = nl + 1;
            }
            return -1;
        }

        public bool HasOpenTask(string text) { return FindOpenTask(text) >= 0; }

        // Ticks the task with this text (used by the reminder pop-up).
        public void TickTask(string text)
        {
            int i = FindOpenTask(text);
            if (i < 0) return;
            int ss = box.SelectionStart, sl = box.SelectionLength;
            box.Select(i, 1);
            box.SelectedText = Checked.ToString();
            box.Select(ss, sl);
            FormatTasks(true);
            app.ScheduleSave();
        }

        Label MakeButton(string glyph, string tip, Action click)
        {
            var l = new Label
            {
                Text = glyph, Font = glyphFont, AutoSize = false, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleCenter, Cursor = Cursors.Hand, BackColor = Color.Transparent
            };
            l.MouseEnter += delegate { l.ForeColor = UI.Ink; };
            l.MouseLeave += delegate { l.ForeColor = IdleColor(l); };
            l.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) click(); };
            if (tip.Length > 0) tips.SetToolTip(l, tip);
            header.Controls.Add(l);
            return l;
        }

        ContextMenuStrip BuildColorMenu()
        {
            var m = new ContextMenuStrip();
            foreach (string n in Palette.Names)
            {
                string name = n;
                m.Items.Add(new ToolStripMenuItem(name, Swatch(name), delegate { ApplyColor(name); }) { Tag = name });
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("New note", null, delegate { app.NewNote(this); });
            var fold = new ToolStripMenuItem("Fold", null, delegate { SetFolded(!Data.Folded); });
            m.Items.Add(fold);
            m.Items.Add("Minimize to the tray", null, delegate { Minimize(); });
            m.Items.Add("Delete note", null, delegate { Delete(); });
            m.Items.Add(new ToolStripSeparator());
            var desktop = new ToolStripMenuItem("Keep notes on the desktop", null, delegate { app.ToggleKeepOnDesktop(); });
            m.Items.Add(desktop);
            var startup = new ToolStripMenuItem("Start with Windows", null, delegate { app.ToggleStartup(); });
            m.Items.Add(startup);
            m.Opening += delegate
            {
                fold.Text = Data.Folded ? "Unfold" : "Fold";
                desktop.Checked = app.KeepOnDesktop;
                startup.Checked = Product.StartupEnabled();
                foreach (ToolStripItem it in m.Items)
                {
                    var mi = it as ToolStripMenuItem;
                    if (mi != null && mi.Tag != null) mi.Checked = (string)mi.Tag == Data.Color;
                }
            };
            return m;
        }

        ContextMenuStrip BuildTextMenu()
        {
            var m = new ContextMenuStrip();
            m.Items.Add("Cut", null, delegate { box.Cut(); });
            m.Items.Add("Copy", null, delegate { box.Copy(); });
            m.Items.Add("Paste", null, delegate { PastePlain(); });
            m.Items.Add("Select all", null, delegate { box.SelectAll(); });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem("Task box", null, delegate { ToggleTasks(); }) { ShortcutKeyDisplayString = "Ctrl+T" });
            return m;
        }

        static Bitmap Swatch(string name)
        {
            int s = UI.S(16);
            var b = new Bitmap(s, s);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                Color c = Palette.HeaderOf(name);
                using (var br = new SolidBrush(c)) g.FillRectangle(br, 1, 1, s - 2, s - 2);
                using (var p = new Pen(UI.Blend(c, Color.Black, 0.3f))) g.DrawRectangle(p, 1, 1, s - 3, s - 3);
            }
            return b;
        }

        void ApplyColor(string name)
        {
            Data.Color = Palette.IsKnown(name) ? name : "Yellow";
            Color body = Palette.BodyOf(Data.Color), head = Palette.HeaderOf(Data.Color);
            BackColor = body;
            box.BackColor = body;
            header.BackColor = head;
            iconIdle = UI.Blend(head, Color.Black, 0.45f);
            foreach (Control c in header.Controls) c.ForeColor = iconIdle;
            titleLabel.ForeColor = UI.Ink;
            if (btnBell != null) btnBell.ForeColor = IdleColor(btnBell);
            ApplyBorder();
            app.ScheduleSave();
        }

        void SetOnTop(bool on)
        {
            TopMost = on;
            Data.OnTop = on;
            UpdatePin();
            app.ScheduleSave();
        }

        void UpdatePin()
        {
            btnPin.Text = TopMost ? "\uE840" : "\uE718";
            tips.SetToolTip(btnPin, TopMost ? "Pinned on top (click to unpin)" : "Pin on top of other windows");
        }

        // No "are you sure?": deleted notes can be restored from the tray (Recently deleted).
        void Delete() { app.DeleteNote(this); }

        // ---------- used by App ----------

        public void CloseForGood() { closingForGood = true; Close(); }
        public void FocusText() { box.Focus(); }

        public void SyncData()
        {
            Data.Text = box.Text;
            Data.X = Left; Data.Y = Top; Data.W = Width;
            if (!Data.Folded) Data.H = Height;
            Data.OnTop = TopMost;
        }

        public void Tidy()
        {
            if (!textDirty) return;
            textDirty = false;
            FormatTasks(false);
        }

        public void BringUp()
        {
            if (Data.Hidden) { Data.Hidden = false; app.ScheduleSave(); }
            if (!Visible) Show();
            const uint flags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, flags);
            if (!TopMost) Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
        }

        // ---------- text and tasks ----------

        static bool IsBox(char c) { return c == Unchecked || c == Checked; }

        string CurrentLine(out int start, out int end)
        {
            string t = box.Text;
            int c = box.SelectionStart;
            start = c > 0 ? t.LastIndexOf('\n', c - 1) + 1 : 0;
            end = t.IndexOf('\n', c);
            if (end < 0) end = t.Length;
            return t.Substring(start, end - start);
        }

        void BoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && !e.Alt)
            {
                if (e.KeyCode == Keys.N) { e.SuppressKeyPress = true; app.NewNote(this); return; }
                if (e.KeyCode == Keys.T) { e.SuppressKeyPress = true; ToggleTasks(); return; }
                if (e.KeyCode == Keys.V) { e.SuppressKeyPress = true; PastePlain(); return; }
                // Block rich-text shortcuts (alignment, bold, line spacing...): notes are plain text.
                if (Array.IndexOf(CtrlAllowed, e.KeyCode) < 0) { e.SuppressKeyPress = true; return; }
            }
            if (e.Shift && !e.Control && e.KeyCode == Keys.Insert) { e.SuppressKeyPress = true; PastePlain(); return; }
            if (e.KeyCode == Keys.Enter && !e.Control && !e.Alt && !e.Shift && ContinueList()) e.SuppressKeyPress = true;
        }

        // Enter on a task line starts a new task; Enter on an empty task ends the list.
        bool ContinueList()
        {
            int ls, le;
            string line = CurrentLine(out ls, out le);
            if (line.Length == 0 || !IsBox(line[0]) || box.SelectionStart == ls) return false;
            if (line.Substring(1).Trim().Length == 0)
            {
                box.Select(ls, le - ls);
                box.SelectedText = "";
                return true;
            }
            box.SelectionFont = textFont;
            box.SelectionColor = UI.Ink;
            box.SelectedText = "\n" + Unchecked + " ";
            FormatTasks(true);
            return true;
        }

        // Adds or removes the task box on the current line, or on every selected line.
        void ToggleTasks()
        {
            string t = box.Text;
            int s = box.SelectionStart, e = s + box.SelectionLength;
            if (e > s && t[e - 1] == '\n') e--;
            int first = s > 0 ? t.LastIndexOf('\n', s - 1) + 1 : 0;

            var starts = new List<int>();
            for (int p = first; ; )
            {
                starts.Add(p);
                int nl = t.IndexOf('\n', p);
                if (nl < 0 || nl >= e) break;
                p = nl + 1;
            }

            bool multi = starts.Count > 1;
            Func<int, bool> isTask = i => i < t.Length && IsBox(t[i]);
            Func<int, bool> isBlank = i => i >= t.Length || t[i] == '\n';
            bool remove = starts.Any(isTask) && starts.Where(i => !(multi && isBlank(i))).All(isTask);

            int shift = 0;
            for (int k = starts.Count - 1; k >= 0; k--)
            {
                int i = starts[k];
                if (remove)
                {
                    if (!isTask(i)) continue;
                    int n = (i + 1 < t.Length && t[i + 1] == ' ') ? 2 : 1;
                    box.Select(i, n);
                    box.SelectedText = "";
                    if (k == 0) shift = -n;
                }
                else
                {
                    if (isTask(i) || (multi && isBlank(i))) continue;
                    box.Select(i, 0);
                    box.SelectionFont = textFont;
                    box.SelectionColor = UI.Ink;
                    box.SelectedText = Unchecked + " ";
                    if (k == 0) shift = 2;
                }
            }
            box.Select(multi ? first : Math.Max(first, s + shift), 0);
            FormatTasks(true);
        }

        // Clicking a box ticks or unticks it.
        void BoxMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || box.SelectionLength > 0) return;
            string t = box.Text;
            if (t.Length == 0) return;
            int i = Math.Min(box.GetCharIndexFromPosition(e.Location), t.Length);
            int ls = i > 0 ? t.LastIndexOf('\n', i - 1) + 1 : 0;
            if (ls >= t.Length || !IsBox(t[ls])) return;

            Point p0 = box.GetPositionFromCharIndex(ls);
            int x1 = ls + 1 < t.Length ? box.GetPositionFromCharIndex(ls + 1).X : p0.X + UI.S(18);
            int lineH = (int)(box.Font.Height * box.ZoomFactor) + UI.S(2);
            if (e.X < p0.X - UI.S(4) || e.X > x1 + UI.S(2) || e.Y < p0.Y || e.Y > p0.Y + lineH) return;

            box.Select(ls, 1);
            box.SelectedText = (t[ls] == Unchecked ? Checked : Unchecked).ToString();
            box.Select(Math.Min(ls + 2, box.TextLength), 0);
            FormatTasks(true);
        }

        void PastePlain()
        {
            if (!Clipboard.ContainsText()) return;
            string s = Clipboard.GetText().Replace("\r\n", "\n").Replace('\r', '\n');
            // Markdown-style checklists ("- [ ] item", "[x] item") become task boxes.
            s = Regex.Replace(s, @"(?m)^[ \t]*(?:[-*+][ \t]+)?\[ \][ \t]*", Unchecked + " ");
            s = Regex.Replace(s, @"(?m)^[ \t]*(?:[-*+][ \t]+)?\[[xX]\][ \t]*", Checked + " ");
            box.SelectionFont = textFont;
            box.SelectionColor = UI.Ink;
            box.SelectedText = s;
            FormatTasks(true);
        }

        // Ticked lines are grey and struck through; everything else is plain ink.
        // force=false only fixes lines whose formatting is visibly wrong, to keep the undo history clean.
        public void FormatTasks(bool force)
        {
            if (!box.IsHandleCreated) return;
            string t = box.Text;
            if (t.Length == 0) return;

            int ss = box.SelectionStart, sl = box.SelectionLength;
            var scroll = new Native.POINT();
            Native.SendMessage(box.Handle, 0x4DD, IntPtr.Zero, ref scroll);   // EM_GETSCROLLPOS
            Native.SendMessage(box.Handle, 0x0B, IntPtr.Zero, IntPtr.Zero);   // WM_SETREDRAW off
            formatting = true;
            try
            {
                for (int i = 0; i < t.Length; )
                {
                    int nl = t.IndexOf('\n', i);
                    if (nl < 0) nl = t.Length;
                    if (nl > i)
                    {
                        bool done = t[i] == Checked;
                        Color ink = done ? UI.DoneInk : UI.Ink;
                        bool ok = false;
                        if (!force)
                        {
                            box.Select(nl - 1, 1);
                            Font f = box.SelectionFont;
                            ok = f != null && f.Strikeout == done && box.SelectionColor.ToArgb() == ink.ToArgb();
                        }
                        if (!ok)
                        {
                            box.Select(i, nl - i);
                            box.SelectionFont = done ? doneFont : textFont;
                            box.SelectionColor = ink;
                            if (IsBox(t[i])) { box.Select(i, 1); box.SelectionFont = boxFont; }
                        }
                    }
                    i = nl + 1;
                }
            }
            finally
            {
                box.Select(ss, sl);
                Native.SendMessage(box.Handle, 0x4DE, IntPtr.Zero, ref scroll); // EM_SETSCROLLPOS
                Native.SendMessage(box.Handle, 0x0B, (IntPtr)1, IntPtr.Zero);
                box.Invalidate();
                formatting = false;
            }
        }
    }
}
