using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Opticon.Services
{
    // ---------------- Reparér Windows ----------------
    public static class Repair
    {
        /// <summary>Kører et lille script i et synligt vindue som administrator. Windows spørger om lov.</summary>
        public static bool Run(string title, string[] lines)
        {
            var f = Path.Combine(Path.GetTempPath(), "opticon-reparer-" + DateTime.Now.Ticks + ".cmd");
            var sb = new StringBuilder();
            sb.AppendLine("@echo off");
            sb.AppendLine("chcp 65001 >nul");
            sb.AppendLine("title Opticon: " + title);
            sb.AppendLine("echo.");
            sb.AppendLine("echo  " + title);
            sb.AppendLine("echo  Luk ikke vinduet, før der står Færdig.");
            sb.AppendLine("echo.");
            foreach (var l in lines) sb.AppendLine(l);
            sb.AppendLine("echo.");
            sb.AppendLine("echo  Færdig. Tryk på en tast for at lukke.");
            sb.AppendLine("pause >nul");
            File.WriteAllText(f, sb.ToString(), new UTF8Encoding(false));
            try
            {
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c \"" + f + "\"") { UseShellExecute = true, Verb = "runas" });
                App.Log("Reparér: " + title + " startet");
                return true;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }   // man sagde nej
        }

        public static bool SystemFiles()
        {
            return Run("Reparér Windows' systemfiler", new[]
            {
                "echo  [1/2] DISM tjekker og reparerer Windows-billedet (kan tage 10-20 minutter)...",
                "DISM /Online /Cleanup-Image /RestoreHealth",
                "echo.",
                "echo  [2/2] SFC tjekker alle systemfiler...",
                "sfc /scannow",
                "echo.",
                "echo  Står der, at filer blev repareret, så genstart pc'en.",
            });
        }

        public static bool WindowsUpdate()
        {
            return Run("Nulstil Windows Update", new[]
            {
                "echo  Stopper tjenester...",
                "net stop wuauserv /y >nul 2>&1",
                "net stop bits /y >nul 2>&1",
                "net stop cryptsvc /y >nul 2>&1",
                "net stop msiserver /y >nul 2>&1",
                "echo  Flytter den gamle opdateringscache til side...",
                "if exist \"%SystemRoot%\\SoftwareDistribution.old\" rd /s /q \"%SystemRoot%\\SoftwareDistribution.old\"",
                "if exist \"%SystemRoot%\\System32\\catroot2.old\" rd /s /q \"%SystemRoot%\\System32\\catroot2.old\"",
                "ren \"%SystemRoot%\\SoftwareDistribution\" SoftwareDistribution.old",
                "ren \"%SystemRoot%\\System32\\catroot2\" catroot2.old",
                "echo  Starter tjenesterne igen...",
                "net start cryptsvc >nul 2>&1",
                "net start bits >nul 2>&1",
                "net start wuauserv >nul 2>&1",
                "net start msiserver >nul 2>&1",
                "echo.",
                "echo  Windows Update er nulstillet. Åbn Indstillinger, Windows Update, og søg efter opdateringer.",
            });
        }

        public static bool Network()
        {
            return Run("Nulstil netværket", new[]
            {
                "ipconfig /flushdns",
                "netsh winsock reset",
                "netsh int ip reset",
                "ipconfig /release >nul 2>&1",
                "ipconfig /renew >nul 2>&1",
                "echo.",
                "echo  Netværket er nulstillet. Genstart pc'en, for at det virker helt.",
            });
        }
    }

    // ---------------- Privatliv og AI ----------------
    public class PrivValue { public RegistryHive Hive; public string Key, Name; public int Off, Default; }

    public static class Privacy
    {
        const RegistryHive U = RegistryHive.CurrentUser, M = RegistryHive.LocalMachine;
        static PrivValue V(RegistryHive h, string k, string n, int off, int def) { return new PrivValue { Hive = h, Key = k, Name = n, Off = off, Default = def }; }

        // (id, navn, note, værdier)
        static readonly Tuple<string, string, string, PrivValue[]>[] Items =
        {
            Tuple.Create("recall", "Recall (Windows gemmer billeder af din skærm)", "AI-funktion på nyere pc'er", new[] { V(U, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1, 0) }),
            Tuple.Create("copilot", "Copilot i Windows", "Microsofts AI-assistent på proceslinjen", new[] { V(U, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, 0) }),
            Tuple.Create("bing", "Websøgning (Bing) i Start-menuen", "Start søger kun på din pc. Træder i kraft efter log ud/ind", new[] { V(U, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, 0) }),
            Tuple.Create("typing", "Windows lærer af det, du skriver og håndskriver", "Bruges til personlige forslag", new[] { V(U, @"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1, 0), V(U, @"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1, 0), V(U, @"Software\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", 0, 1) }),
            Tuple.Create("feedback", "Windows beder om feedback", "Små spørgeskemaer fra Microsoft", new[] { V(U, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", 0, 1) }),
            Tuple.Create("telemetry", "Diagnosedata: kun det nødvendige", "Kræver administrator", new[] { V(M, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1, 3) }),
            Tuple.Create("activity", "Aktivitetshistorik (hvad du har åbnet)", "Kræver administrator", new[] { V(M, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0, 1), V(M, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0, 1) }),
            Tuple.Create("notepad", "AI i Notesblok", "Kræver administrator", new[] { V(M, @"SOFTWARE\Policies\WindowsNotepad", "DisableAIFeatures", 1, 0) }),
            Tuple.Create("paint", "AI i Paint (Cocreator, billedskaber)", "Kræver administrator", new[] { V(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableCocreator", 1, 0), V(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableGenerativeFill", 1, 0), V(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint", "DisableImageCreator", 1, 0) }),
            Tuple.Create("edge", "Copilot-sidepanelet i Edge", "Kræver administrator", new[] { V(M, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0, 1) }),
            Tuple.Create("companion", "Producenters apps installerer sig selv med drivere", "Fx Razer, Logitech, ASUS. Kræver administrator", new[] { V(M, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata", "PreventDeviceMetadataFromNetwork", 1, 0) }),
        };
        static string Backup { get { return Path.Combine(App.DataDir, "privatliv-backup.json"); } }

        static RegistryKey Root(RegistryHive h) { return h == M ? Registry.LocalMachine : Registry.CurrentUser; }
        static int Read(PrivValue v) { using (var k = Root(v.Hive).OpenSubKey(v.Key)) return k == null ? v.Default : Convert.ToInt32(k.GetValue(v.Name, v.Default)); }
        public static bool NeedsAdmin(string id) { var i = Items.FirstOrDefault(x => x.Item1 == id); return i != null && i.Item4.Any(v => v.Hive == M); }

        public static List<PickRow> Rows()
        {
            var r = new List<PickRow>();
            foreach (var i in Items)
            {
                bool on = i.Item4.Any(v => { try { return Read(v) != v.Off; } catch { return true; } });
                r.Add(new PickRow { Id = i.Item1, Name = i.Item2, Note = i.Item3, Installed = on, Selected = on && !NeedsAdmin(i.Item1) || on && Admin.IsElevated, State = on ? "Til" : "Fra ✓" });
            }
            return r;
        }

        /// <summary>Id'er, som Opticon har slået fra, men som nu er slået til igen (fx efter en Windows-opdatering).</summary>
        public static List<string> Reverted()
        {
            var bak = LoadBak();
            return Items.Where(i => bak.Keys.Any(k => k.StartsWith(i.Item1 + "|")) && i.Item4.Any(v => { try { return Read(v) != v.Off; } catch { return false; } })).Select(i => i.Item2).ToList();
        }

        static Dictionary<string, int?> LoadBak() { try { return File.Exists(Backup) ? JsonSerializer.Deserialize<Dictionary<string, int?>>(File.ReadAllText(Backup)) : new Dictionary<string, int?>(); } catch { return new Dictionary<string, int?>(); } }
        public static bool HasBackup { get { return File.Exists(Backup); } }

        /// <summary>Returnerer antal punkter, der blev sprunget over, fordi de kræver administrator.</summary>
        public static int TurnOff(IEnumerable<string> ids)
        {
            var bak = LoadBak(); int skipped = 0;
            foreach (var i in Items.Where(x => ids.Contains(x.Item1)))
            {
                if (NeedsAdmin(i.Item1) && !Admin.IsElevated) { skipped++; continue; }
                foreach (var v in i.Item4)
                    using (var k = Root(v.Hive).CreateSubKey(v.Key, true))
                    {
                        var key = i.Item1 + "|" + v.Hive + "|" + v.Key + "|" + v.Name;
                        if (!bak.ContainsKey(key)) { var cur = k.GetValue(v.Name); bak[key] = cur == null ? (int?)null : Convert.ToInt32(cur); }
                        k.SetValue(v.Name, v.Off, RegistryValueKind.DWord);
                    }
            }
            Directory.CreateDirectory(App.DataDir);
            File.WriteAllText(Backup, JsonSerializer.Serialize(bak));
            App.Log("Privatliv slået fra: " + string.Join(", ", ids) + (skipped > 0 ? " (" + skipped + " kræver administrator)" : ""));
            return skipped;
        }

        public static void Restore()
        {
            var bak = LoadBak(); var left = new Dictionary<string, int?>();
            foreach (var kv in bak)
            {
                var p = kv.Key.Split('|'); if (p.Length < 4) continue;
                var hive = (RegistryHive)Enum.Parse(typeof(RegistryHive), p[1]);
                if (hive == M && !Admin.IsElevated) { left[kv.Key] = kv.Value; continue; }
                try
                {
                    using (var k = Root(hive).CreateSubKey(p[2], true))
                    { if (kv.Value == null) k.DeleteValue(p[3], false); else k.SetValue(p[3], kv.Value.Value, RegistryValueKind.DWord); }
                }
                catch { left[kv.Key] = kv.Value; }
            }
            if (left.Count == 0) File.Delete(Backup); else File.WriteAllText(Backup, JsonSerializer.Serialize(left));
            App.Log("Privatliv sat tilbage" + (left.Count > 0 ? " (" + left.Count + " kræver administrator)" : ""));
        }
    }

    // ---------------- Gamle drivere ----------------
    public class DriverPkg { public string Published, Original, Provider, Class, Version; public DateTime Date; public long Bytes; }

    public static class OldDrivers
    {
        static Version Ver(string s) { Version v; return Version.TryParse(Regex.Match(s ?? "", @"\d+(\.\d+){1,3}").Value, out v) ? v : new Version(0, 0); }

        /// <summary>Alle tredjepartsdrivere i Windows' driverlager (pnputil). Felterne står i fast rækkefølge, uanset sprog.</summary>
        public static List<DriverPkg> All()
        {
            var o = Health.Run(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), "/enum-drivers");
            var list = new List<DriverPkg>();
            foreach (var block in Regex.Split(o.Replace("\r", ""), @"\n\s*\n"))
            {
                var vals = block.Split('\n').Where(l => l.Contains(":")).Select(l => l.Substring(l.IndexOf(':') + 1).Trim()).ToList();
                if (vals.Count < 6 || !Regex.IsMatch(vals[0], @"^oem\d+\.inf$", RegexOptions.IgnoreCase)) continue;
                var verLine = vals.FirstOrDefault(v => Regex.IsMatch(v, @"^\d{1,2}[/.-]\d{1,2}[/.-]\d{4}\s+\d")) ?? "";
                var dp = new DriverPkg { Published = vals[0], Original = vals[1], Provider = vals[2], Class = vals[3], Version = Regex.Match(verLine, @"\d+(\.\d+){1,3}$").Value };
                DateTime d; if (DateTime.TryParse(verLine.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d)) dp.Date = d;
                list.Add(dp);
            }
            // Størrelse: mappen i FileRepository med samme .inf-navn og samme version
            var repo = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository");
            try
            {
                foreach (var dir in Directory.GetDirectories(repo))
                {
                    var name = Path.GetFileName(dir);
                    var cands = list.Where(p => name.StartsWith(p.Original + "_", StringComparison.OrdinalIgnoreCase) && p.Bytes == 0).ToList();
                    if (cands.Count == 0) continue;
                    string ver = "";
                    try { var inf = Directory.GetFiles(dir, "*.inf").FirstOrDefault(); if (inf != null) ver = Regex.Match(File.ReadAllText(inf), @"DriverVer\s*=\s*[^,\r\n]*,\s*([\d.]+)", RegexOptions.IgnoreCase).Groups[1].Value; } catch { }
                    var hit = cands.FirstOrDefault(p => p.Version == ver) ?? (cands.Count == 1 ? cands[0] : null);
                    if (hit != null) try { hit.Bytes = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); } catch { }
                }
            }
            catch { }
            return list;
        }

        /// <summary>Ældre versioner af drivere, hvor der findes en nyere version af samme driver.</summary>
        public static List<DriverPkg> Old(List<DriverPkg> all)
        {
            return all.GroupBy(p => (p.Original + "|" + p.Provider + "|" + p.Class).ToLowerInvariant())
                .Where(g => g.Count() > 1)
                .SelectMany(g => { var newest = g.OrderByDescending(p => Ver(p.Version)).ThenByDescending(p => p.Date).First(); return g.Where(p => p != newest); })
                .OrderByDescending(p => p.Bytes).ToList();
        }

        /// <summary>Fjerner én driverpakke. Uden /force, så Windows nægter, hvis den er i brug.</summary>
        public static bool Remove(DriverPkg p)
        {
            var o = Health.Run(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), "/delete-driver " + p.Published);
            bool ok = !All().Any(x => x.Published.Equals(p.Published, StringComparison.OrdinalIgnoreCase));
            App.Log("Gammel driver " + p.Published + " (" + p.Original + " " + p.Version + "): " + (ok ? "fjernet" : "ikke fjernet: " + o.Trim().Replace("\n", " ")));
            return ok;
        }
    }

    // ---------------- Er min mail lækket? ----------------
    public static class Leak
    {
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };

        /// <summary>Slår e-mailen op i XposedOrNot (gratis, ingen nøgle). Returnerer listen af lækager (tom = ingen fundet) eller null + fejl.</summary>
        public static List<string> Check(string email, out string error)
        {
            error = null;
            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, "https://api.xposedornot.com/v1/check-email/" + Uri.EscapeDataString(email.Trim()));
                req.Headers.UserAgent.ParseAdd("Opticon/" + Updater.Current.ToString(3));
                var resp = http.SendAsync(req).Result;
                var txt = resp.Content.ReadAsStringAsync().Result;
                if ((int)resp.StatusCode == 404 || txt.Contains("\"Not found\"")) return new List<string>();
                if ((int)resp.StatusCode == 429) { error = "for mange opslag lige nu. Vent et minut"; return null; }
                using (var d = JsonDocument.Parse(txt))
                {
                    var list = new List<string>();
                    if (d.RootElement.TryGetProperty("breaches", out var b))
                        foreach (var x in b.EnumerateArray())
                        {
                            if (x.ValueKind == JsonValueKind.Array) foreach (var y in x.EnumerateArray()) { var s = y.GetString(); if (!string.IsNullOrEmpty(s)) list.AddRange(s.Split(';')); }
                            else if (x.ValueKind == JsonValueKind.String) list.AddRange(x.GetString().Split(';'));
                        }
                    return list.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct().ToList();
                }
            }
            catch (Exception e) { error = (e.InnerException ?? e).Message; return null; }
        }
    }
}
