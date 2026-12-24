// DeskNotes-Setup.exe: per-user installer. DeskNotes.exe is embedded as a resource.
// Installs to %LOCALAPPDATA%\Programs\DeskNotes (no admin rights), adds a Start menu entry,
// an optional desktop shortcut, optional Start with Windows, and an entry in Settings > Apps.
// Run with /S to install silently (startup and desktop shortcut on).
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("DeskNotes Setup")]
[assembly: AssemblyProduct("DeskNotes")]
[assembly: AssemblyVersion(DeskNotes.Product.Version)]
[assembly: AssemblyFileVersion(DeskNotes.Product.Version)]

namespace DeskNotes
{
    static class SetupProgram
    {
        [STAThread]
        static int Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase) || a == "--silent"))
                return Installer.Install(true, true, false) == null ? 0 : 1;

            Application.Run(new SetupForm());
            return 0;
        }
    }

    static class Installer
    {
        public static bool IsInstalled { get { return File.Exists(Product.InstalledExe); } }

        // Returns null on success, otherwise a message for the user.
        public static string Install(bool startup, bool desktopShortcut, bool launch)
        {
            try
            {
                if (!Product.CloseRunningApp())
                    return "DeskNotes is still running. Right-click its tray icon, choose Exit, then try again.";

                string exe = Product.InstalledExe;
                Directory.CreateDirectory(Product.InstallDir);
                using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskNotes.exe"))
                using (var dst = File.Create(exe))
                    src.CopyTo(dst);

                Product.CreateShortcut(Product.StartMenuLink, exe);
                if (desktopShortcut) Product.CreateShortcut(Product.DesktopLink, exe);
                else Product.DeleteFile(Product.DesktopLink);
                Product.SetStartup(startup, exe);

                using (var k = Registry.CurrentUser.CreateSubKey(Product.UninstallKey))
                {
                    k.SetValue("DisplayName", "DeskNotes");
                    k.SetValue("DisplayVersion", Product.Version);
                    k.SetValue("Publisher", "DeskNotes");
                    k.SetValue("DisplayIcon", exe + ",0");
                    k.SetValue("InstallLocation", Product.InstallDir);
                    k.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                    k.SetValue("QuietUninstallString", "\"" + exe + "\" --uninstall --quiet");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
                    k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                }

                if (launch) Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Product.InstallDir });
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }

    class SetupForm : Form
    {
        readonly float scale;
        readonly CheckBox cbStartup, cbDesktop, cbLaunch;
        readonly Button btnInstall, btnCancel;
        readonly Label status;

        int S(int v) { return (int)Math.Round(v * scale); }

        public SetupForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            bool installed = Installer.IsInstalled;

            Text = "DeskNotes Setup";
            Icon = IconArt.Make(S(16));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(S(440), S(300));

            var logo = new PictureBox { Image = IconArt.Draw(S(48)), SizeMode = PictureBoxSizeMode.AutoSize, Location = new Point(S(24), S(24)) };
            var title = new Label { Text = "DeskNotes", Font = new Font("Segoe UI Semibold", 16f), AutoSize = true, Location = new Point(S(84), S(20)) };
            var sub = new Label
            {
                Text = "Sticky notes for your desktop  \u00b7  version " + Product.Version,
                ForeColor = Color.FromArgb(100, 100, 100), AutoSize = true, Location = new Point(S(86), S(54))
            };
            var info = new Label
            {
                Text = installed
                    ? "DeskNotes is already installed. Setup will update it; your notes are kept."
                    : "Installs just for you. No admin rights needed.",
                AutoSize = false, Location = new Point(S(24), S(96)), Size = new Size(S(392), S(22))
            };

            cbStartup = new CheckBox { Text = "Start DeskNotes when Windows starts", Checked = true, AutoSize = true, Location = new Point(S(26), S(130)) };
            cbDesktop = new CheckBox
            {
                Text = "Add a desktop shortcut", AutoSize = true, Location = new Point(S(26), S(158)),
                Checked = !installed || File.Exists(Product.DesktopLink)
            };
            cbLaunch = new CheckBox { Text = "Open DeskNotes when done", Checked = true, AutoSize = true, Location = new Point(S(26), S(186)) };

            status = new Label { AutoSize = false, Location = new Point(S(24), S(216)), Size = new Size(S(392), S(36)), ForeColor = Color.FromArgb(180, 30, 30) };

            btnInstall = new Button { Text = installed ? "Update" : "Install", Size = new Size(S(96), S(30)), Location = new Point(S(216), S(256)) };
            btnCancel = new Button { Text = "Cancel", Size = new Size(S(96), S(30)), Location = new Point(S(320), S(256)), DialogResult = DialogResult.Cancel };
            btnInstall.Click += delegate { DoInstall(); };

            Controls.AddRange(new Control[] { logo, title, sub, info, cbStartup, cbDesktop, cbLaunch, status, btnInstall, btnCancel });
            AcceptButton = btnInstall;
            CancelButton = btnCancel;
        }

        void DoInstall()
        {
            btnInstall.Enabled = btnCancel.Enabled = false;
            status.ForeColor = Color.FromArgb(100, 100, 100);
            status.Text = "Installing...";
            UseWaitCursor = true;
            Refresh();

            string error = Installer.Install(cbStartup.Checked, cbDesktop.Checked, cbLaunch.Checked);

            UseWaitCursor = false;
            if (error == null)
            {
                if (!cbLaunch.Checked)
                    MessageBox.Show(this, "DeskNotes is installed. Find it in the Start menu.", "DeskNotes Setup");
                Close();
                return;
            }
            status.ForeColor = Color.FromArgb(180, 30, 30);
            status.Text = error;
            btnInstall.Enabled = btnCancel.Enabled = true;
        }
    }
}
