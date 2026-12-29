// ExplorerShorts - Start, Hintergrundwächter, Explorer-Neustart
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("ExplorerShorts")]
[assembly: AssemblyProduct("ExplorerShorts")]
[assembly: AssemblyVersion("1.1.0.0")]

namespace ExplorerShorts
{
    static class Native
    {
        [DllImport("shell32.dll")] public static extern void SHChangeNotify(int ev, uint flags, IntPtr a, IntPtr b);
        [DllImport("advapi32.dll")]
        public static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, int filter, SafeWaitHandle ev, bool async);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    }

    static class Program
    {
        public const string Version = "1.1.0";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string QuitEvent = @"Local\ExplorerShorts.Quit";
        const string AgentMutex = @"Local\ExplorerShorts.Agent";

        [STAThread]
        static int Main(string[] args)
        {
            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (cmd == "--agent") return Agent();
            if (cmd == "--stop") { StopAgent(); return 0; }
            if (cmd == "--apply") return Nav.Apply(Config.Load(), null) ? 1 : 0;
            if (cmd == "--diagnose" && args.Length > 1) { File.WriteAllText(args[1], Nav.Diagnose()); return 0; }
            if (cmd == "--reset")
            {
                var errors = new List<string>();
                Reset(errors);
                return errors.Count;
            }
            bool first;
            using (var gui = new Mutex(true, @"Local\ExplorerShorts.Gui", out first))
            {
                if (!first) return 0;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
                GC.KeepAlive(gui);
            }
            return 0;
        }

        // ---------- Wächter ----------

        static int Agent()
        {
            bool first;
            using (var mutex = new Mutex(true, AgentMutex, out first))
            {
                if (!first || !File.Exists(Config.FilePath)) return 0;
                using (var quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitEvent))
                using (var changed = new AutoResetEvent(false))
                using (var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var k1 = hkcu.OpenSubKey(@"Software\Classes\CLSID"))
                using (var k2 = hkcu.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace"))
                using (var k3 = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager"))
                {
                    var fixes = new Queue<DateTime>();
                    while (true)
                    {
                        // Erst anmelden, dann prüfen: so geht keine Änderung dazwischen verloren.
                        foreach (var k in new[] { k1, k2, k3 })
                            if (k != null) Native.RegNotifyChangeKeyValue(k.Handle, true, 1 | 4, changed.SafeWaitHandle, true);
                        int wait = 10 * 60 * 1000;
                        try
                        {
                            if (!File.Exists(Config.FilePath)) return 0;
                            if (Nav.Apply(Config.Load(), null))
                            {
                                Refresh();
                                fixes.Enqueue(DateTime.UtcNow);
                                while (fixes.Count > 0 && fixes.Peek() < DateTime.UtcNow.AddMinutes(-2)) fixes.Dequeue();
                                // Schreibt ein anderes Programm ständig dagegen, wird pausiert statt gekämpft.
                                if (fixes.Count > 8) { fixes.Clear(); if (quit.WaitOne(5 * 60 * 1000)) return 0; }
                            }
                        }
                        catch (Exception) { wait = 30 * 1000; }
                        if (WaitHandle.WaitAny(new WaitHandle[] { quit, changed }, wait) == 0) return 0;
                        // Nextcloud schreibt viele Werte hintereinander, kurz ausreden lassen.
                        if (quit.WaitOne(1500)) return 0;
                    }
                }
            }
        }

        public static void StopAgent()
        {
            try { using (var e = EventWaitHandle.OpenExisting(QuitEvent)) e.Set(); }
            catch (WaitHandleCannotBeOpenedException) { return; }
            for (int i = 0; i < 40; i++)
            {
                try { using (Mutex.OpenExisting(AgentMutex)) { } }
                catch (WaitHandleCannotBeOpenedException) { return; }
                Thread.Sleep(100);
            }
        }

        public static void SetAgent(bool on)
        {
            string exe = Application.ExecutablePath;
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Nav.AppName, "\"" + exe + "\" --agent");
                else k.DeleteValue(Nav.AppName, false);
            }
            if (on) Process.Start(new ProcessStartInfo(exe, "--agent") { UseShellExecute = false });
            else StopAgent();
        }

        public static void Reset(List<string> errors)
        {
            var c = Config.Load();
            SetAgent(false);
            Nav.ResetAll(c, errors);
            if (errors.Count == 0 && File.Exists(Config.FilePath)) File.Delete(Config.FilePath);
            Refresh();
        }

        // ---------- Explorer ----------

        public static void Refresh() { Native.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }

        static List<string> OpenFolders()
        {
            var list = new List<string>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic w in shell.Windows())
                {
                    try
                    {
                        string p = w.Document.Folder.Self.Path;
                        if (!string.IsNullOrEmpty(p)) list.Add(p.StartsWith("::") ? "shell:" + p : p);
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>Beendet die Windows-Oberfläche sauber, startet sie neu und öffnet die Fenster wieder.</summary>
        public static void RestartExplorer()
        {
            var folders = OpenFolders();
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            int pid = 0;
            if (tray != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(tray, out pid);
                Native.PostMessage(tray, 0x5B4, IntPtr.Zero, IntPtr.Zero); // "Explorer beenden", wie Strg+Umschalt+Rechtsklick
            }
            int session = Process.GetCurrentProcess().SessionId;
            Func<Process[]> all = () => Process.GetProcessesByName("explorer").Where(p => p.SessionId == session).ToArray();
            for (int i = 0; i < 40 && all().Any(p => p.Id == pid); i++) Thread.Sleep(100);
            foreach (var p in all()) try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
            Thread.Sleep(800);
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            if (Native.FindWindow("Shell_TrayWnd", null) == IntPtr.Zero) Process.Start(exe);
            for (int i = 0; i < 100 && Native.FindWindow("Shell_TrayWnd", null) == IntPtr.Zero; i++) Thread.Sleep(100);
            Thread.Sleep(1000);
            foreach (var f in folders) try { Process.Start(exe, "\"" + f + "\""); } catch (Exception) { }
        }
    }
}
