using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Opticon
{
    public partial class App : Application
    {
        public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Opticon");

        public static bool VagtMode;
        public static bool Exiting;
        static System.Threading.Mutex single;

        public static void Log(string msg)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "opticon.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            DispatcherUnhandledException += OnUiError;
            AppDomain.CurrentDomain.UnhandledException += (s, a) => Log("Fejl: " + a.ExceptionObject);
            base.OnStartup(e);
            if (Array.IndexOf(e.Args, "--vagt") >= 0)
            {
                VagtMode = true;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Services.Vagt.Start();
                return;
            }
            // Kun én Opticon ad gangen: åbnes den igen, vises det vindue, der allerede kører (fx fra ikonet ved uret)
            bool created;
            try { single = new System.Threading.Mutex(true, "Local\\OpticonApp", out created); }
            catch (UnauthorizedAccessException) { created = false; single = null; }   // kører allerede som administrator
            if (!created && single != null && Array.IndexOf(e.Args, "--restart") >= 0)
            {
                try { created = single.WaitOne(8000); } catch (System.Threading.AbandonedMutexException) { created = true; }   // den gamle er ved at lukke (genstart som administrator)
            }
            if (!created)
            {
                // En anden Opticon kører. Bed den vise sit vindue, og tjek at den faktisk gør det.
                bool signaled = false;
                try { using (var ev = System.Threading.EventWaitHandle.OpenExisting("Local\\OpticonShow")) { ev.Set(); signaled = true; } } catch { }
                if (signaled && (OtherWindowAppears(6000) || OtherJustStarted())) { Exiting = true; Shutdown(); return; }
                // Den gamle svarer ikke (hænger, eller kører som administrator i baggrunden). Før lukkede vi bare stille, så det så ud som om Opticon ikke kunne åbne.
                Log("Start: en anden Opticon svarer ikke (" + (signaled ? "viste intet vindue" : "kunne ikke kontaktes") + ")");
                if (MessageBox.Show("Opticon kører allerede i baggrunden, men vinduet kommer ikke frem.\n\nSkal Opticon lukke den gamle og starte forfra?", "Opticon", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { Exiting = true; Shutdown(); return; }
                KillOthers();
                try
                {
                    if (single == null) single = new System.Threading.Mutex(false, "Local\\OpticonApp");
                    try { created = single.WaitOne(8000); } catch (System.Threading.AbandonedMutexException) { created = true; }
                }
                catch (Exception ex) { Log("Start: mutex " + ex.Message); }
                if (!created)
                {
                    MessageBox.Show("Den gamle Opticon kunne ikke lukkes. Genstart pc'en, eller luk \"Opticon\" i Jobliste (Ctrl+Shift+Esc), og prøv igen.", "Opticon", MessageBoxButton.OK, MessageBoxImage.Warning);
                    Exiting = true; Shutdown(); return;
                }
            }
            System.Threading.EventWaitHandle show;
            try { show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\OpticonShow"); }
            catch (Exception ex) { Log("Start: show-event " + ex.Message); show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset); }
            Log("Start " + typeof(App).Assembly.GetName().Version + (Services.Admin.IsElevated ? " (administrator)" : ""));
            MainWindow w;
            try { w = new MainWindow(); }
            catch (Exception ex)
            {
                // Uden dette blev processen hængende uden vindue og blokerede alle senere forsøg på at åbne Opticon
                Log("Fejl ved start: " + ex);
                var msg = (ex.InnerException ?? ex).Message;
                if (MessageBox.Show("Opticon kunne ikke starte:\n\n" + msg + "\n\nVil du sende en fejlrapport til udvikleren?", "Opticon", MessageBoxButton.YesNo, MessageBoxImage.Error) == MessageBoxResult.Yes)
                    try { new Views.FeedbackWindow("Opticon kunne ikke starte: " + msg + "\n\n") .ShowDialog(); } catch { }
                Exiting = true; Shutdown(); return;
            }
            var showEv = show;
            new System.Threading.Thread(() => { while (true) { showEv.WaitOne(); Dispatcher.BeginInvoke(new Action(() => w.ShowFromTray())); } }) { IsBackground = true }.Start();
            w.Show();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

        /// <summary>Er en anden Opticon startet for under 30 sekunder siden (den er stadig ved at åbne)?</summary>
        static bool OtherJustStarted()
        {
            var me = System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("Opticon"))
                try { if (p.Id != me && (DateTime.Now - p.StartTime).TotalSeconds < 30) return true; } catch { }
            return false;
        }

        /// <summary>Venter på, at en anden Opticon viser et synligt vindue.</summary>
        static bool OtherWindowAppears(int ms)
        {
            var me = System.Diagnostics.Process.GetCurrentProcess().Id;
            var until = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < until)
            {
                foreach (var p in System.Diagnostics.Process.GetProcessesByName("Opticon"))
                    try { if (p.Id != me) { p.Refresh(); if (p.MainWindowHandle != IntPtr.Zero && IsWindowVisible(p.MainWindowHandle)) return true; } } catch { }
                System.Threading.Thread.Sleep(250);
            }
            return false;
        }

        /// <summary>Lukker andre Opticon-vinduer (ikke Vagten). Kører de som administrator, beder Windows om lov.</summary>
        static void KillOthers()
        {
            var me = System.Diagnostics.Process.GetCurrentProcess().Id;
            var pids = new System.Collections.Generic.List<int>();
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'Opticon.exe'"))
                    foreach (System.Management.ManagementObject o in q.Get())
                    {
                        int pid = Convert.ToInt32(o["ProcessId"]); var cmd = Convert.ToString(o["CommandLine"]) ?? "";
                        if (pid != me && cmd.IndexOf("--vagt", StringComparison.OrdinalIgnoreCase) < 0) pids.Add(pid);
                    }
            }
            catch { foreach (var p in System.Diagnostics.Process.GetProcessesByName("Opticon")) if (p.Id != me) pids.Add(p.Id); }
            var denied = new System.Collections.Generic.List<int>();
            foreach (var pid in pids)
                try { var p = System.Diagnostics.Process.GetProcessById(pid); p.Kill(); p.WaitForExit(3000); }
                catch (System.ComponentModel.Win32Exception) { denied.Add(pid); }
                catch { }
            if (denied.Count > 0)
                try
                {
                    var tk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/F " + string.Join(" ", denied.Select(d => "/PID " + d))) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
                    tk.WaitForExit(10000);
                }
                catch (Exception ex) { Log("Start: kunne ikke lukke den gamle (" + ex.Message + ")"); }
            Log("Start: lukkede " + pids.Count + " gammel Opticon");
        }

        void OnUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log("Fejl: " + e.Exception);
            e.Handled = true;
            if (VagtMode) return;
            if (MessageBox.Show("Der skete en fejl:\n\n" + e.Exception.Message + "\n\nVil du sende en fejlrapport til udvikleren? Du kan se, hvad der sendes, før du trykker Send.", "Opticon", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                try { new Views.FeedbackWindow("Fejl: " + e.Exception.Message + "\n\nDet gjorde jeg lige før: ") { Owner = MainWindow != null && MainWindow.IsVisible ? MainWindow : null }.ShowDialog(); } catch { }
        }
    }
}
