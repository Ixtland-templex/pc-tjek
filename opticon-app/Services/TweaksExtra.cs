using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Opticon.Services
{
    /// <summary>Flere optimeringer: bærbar (batteri og strøm), DNS, diskplads og et hurtigere Windows.</summary>
    public static class TweaksExtra
    {
        static string BackupFile { get { return Path.Combine(App.DataDir, "tweaks-backup.json"); } }
        static Dictionary<string, string> LoadBackup() { try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(BackupFile)) ?? new Dictionary<string, string>(); } catch { return new Dictionary<string, string>(); } }
        static void SaveBackup(Dictionary<string, string> b) { Directory.CreateDirectory(App.DataDir); File.WriteAllText(BackupFile, JsonSerializer.Serialize(b)); }

        static readonly string[] AdminFixes = { "dns-", "dns-auto", "hiboff", "faststartoff" };
        public static bool NeedsAdmin(string ids) { return ids.Split(',').Any(id => AdminFixes.Any(a => id == a || (a.EndsWith("-") && id.StartsWith(a)))); }

        public static void Add(List<TweakCard> cards, bool laptop)
        {
            Safe(() => { if (laptop) cards.Add(BatteryCard()); });
            Safe(() => cards.Add(DnsCard()));
            Safe(() => cards.Add(SpaceCard(laptop)));
            Safe(() => cards.Add(SnappyCard()));
        }
        static void Safe(Action a) { try { a(); } catch (Exception e) { App.Log("Optimering (ekstra): " + e.Message); } }

        static string Ps(string exe, string args) { return Health.Run(Path.Combine(Environment.SystemDirectory, exe), args); }

        // ================= Bærbar: batteri og strøm =================
        static TweakCard BatteryCard()
        {
            var c = new TweakCard { Icon = "🔋", Title = "Bærbar: batteri og strøm" };
            var tips = new List<string>(); var ok = new List<string>(); var fixes = new List<string>();
            string maker = "";
            try { maker = Convert.ToString(Wmi.Prop(Wmi.First(@"root\cimv2", "SELECT Manufacturer FROM Win32_ComputerSystem"), "Manufacturer")) ?? ""; } catch { }

            // Batteriets slid
            try
            {
                var b = Battery.Read().FirstOrDefault();
                if (b != null)
                {
                    int h = (int)Math.Round(b.Health);
                    if (h < 80) tips.Add("⚠ Batteriet kan kun holde " + h + " % af den oprindelige opladning. Det er normalt efter nogle år, men så betyder skånsom opladning (herunder) endnu mere.");
                    else ok.Add("Batteri " + h + " % af det oprindelige ✓");
                }
            }
            catch { }

            // Ladegrænse hos producenten
            string vendor = null, vendorApp = null;
            if (maker.IndexOf("Lenovo", StringComparison.OrdinalIgnoreCase) >= 0) { vendor = "Lenovo Vantage → Enhed → Strøm → \"Batteribeskyttelse\" (Conservation Mode). Batteriet stopper så ved ca. 80 %."; vendorApp = @"shell:AppsFolder\E046963F.LenovoCompanion_k1h2ywk1493x8!App"; }
            else if (maker.IndexOf("ASUS", StringComparison.OrdinalIgnoreCase) >= 0) { vendor = "MyASUS → Tilpasning → Strøm og ydelse → \"Batteriets sundhedsopladning\" → Balanceret (80 %)."; vendorApp = @"shell:AppsFolder\B9ECED6F.ASUSPCAssistant_qmba6cd70vzyy!App"; }
            else if (maker.IndexOf("HP", StringComparison.OrdinalIgnoreCase) >= 0 || maker.IndexOf("Hewlett", StringComparison.OrdinalIgnoreCase) >= 0) vendor = "HP: slå \"Adaptive Battery Optimizer\" eller \"Battery Health Manager\" til i BIOS (tryk F10 ved opstart).";
            else if (maker.IndexOf("Dell", StringComparison.OrdinalIgnoreCase) >= 0) vendor = "Dell Optimizer eller Dell Power Manager → Batteriindstillinger → \"Primært AC-brug\".";
            else if (maker.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) vendor = "Surface-appen → Batteri → \"Smart opladning\" (eller \"Batterigrænse\" i UEFI).";
            else if (maker.IndexOf("Acer", StringComparison.OrdinalIgnoreCase) >= 0) vendor = "Acer Care Center eller NitroSense → \"Batteriopladningsgrænse\" (80 %).";
            else if (maker.IndexOf("MSI", StringComparison.OrdinalIgnoreCase) >= 0 || maker.IndexOf("Micro-Star", StringComparison.OrdinalIgnoreCase) >= 0) vendor = "MSI Center → Funktioner → Batterisundhed → \"Bedst til batteri\" (80 %).";
            tips.Add("💡 Har den bærbare tit opladeren i, så slå en ladegrænse på ca. 80 % til. Det kan næsten fordoble batteriets levetid. " + (vendor ?? "Se efter \"Battery Care\", \"ladegrænse\" eller \"Conservation\" i producentens app eller BIOS."));

            // Energisparer-grænse
            try
            {
                var o = Ps("powercfg.exe", "/q SCHEME_CURRENT SUB_ENERGYSAVER ESBATTTHRESHOLD");
                var m = Regex.Matches(o, @"0x([0-9a-fA-F]{8})");
                if (m.Count >= 2)
                {
                    int dc = Convert.ToInt32(m[m.Count - 1].Groups[1].Value, 16);
                    if (dc < 25) { tips.Add("💡 Energisparer slår først til ved " + dc + " %. Sæt den til 30 %, så holder batteriet længere, når det begynder at blive lavt."); fixes.Add("esaver30"); }
                    else ok.Add("Energisparer ved " + dc + " % ✓");
                }
            }
            catch { }

            tips.Add("💡 Vælg \"Bedste energieffektivitet\" som strømtilstand, når den kører på batteri (Indstillinger → System → Strøm og batteri → Strømtilstand → På batteri). Den skifter selv tilbage, når opladeren sættes i.");

            c.State = tips.Any(t => t.StartsWith("⚠")) || fixes.Count > 0 ? "tip" : "info";
            c.Badge = "💡 " + tips.Count + " forslag";
            c.Text = string.Join("\n\n", tips.Concat(ok.Count > 0 ? new[] { string.Join(" · ", ok) } : new string[0]));
            if (fixes.Count > 0) { c.Action = "✓  Energisparer ved 30 %"; c.ActionId = "fix:" + string.Join(",", fixes); }
            else if (vendorApp != null) { c.Action = "🔋  Åbn " + (vendorApp.Contains("Lenovo") ? "Lenovo Vantage" : "MyASUS"); c.ActionId = vendorApp; }
            c.Action2 = "⚙  Strøm og batteri"; c.Action2Id = "ms-settings:powersleep";
            return c;
        }

        // ================= DNS =================
        static NetworkInterface ActiveNic()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                    && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.ToString().StartsWith("0.")))
                .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 1 : 0).FirstOrDefault();
        }

        static readonly string[] Domains = { "google.com", "youtube.com", "microsoft.com", "discord.com", "steamcommunity.com", "netflix.com", "dr.dk", "facebook.com" };

        /// <summary>Median-svartid i ms for én DNS-server, eller null, hvis den ikke svarer.</summary>
        static double? DnsTime(IPAddress server)
        {
            var times = new List<double>();
            var rnd = new Random();
            foreach (var d in Domains)
            {
                try
                {
                    var pkt = new List<byte>();
                    int id = rnd.Next(1, 65535);
                    pkt.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 });
                    foreach (var label in d.Split('.')) { pkt.Add((byte)label.Length); pkt.AddRange(System.Text.Encoding.ASCII.GetBytes(label)); }
                    pkt.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        s.ReceiveTimeout = 1000;
                        var sw = Stopwatch.StartNew();
                        s.SendTo(pkt.ToArray(), new IPEndPoint(server, 53));
                        var buf = new byte[1024]; EndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                        int n = s.ReceiveFrom(buf, ref ep);
                        sw.Stop();
                        if (n > 2 && buf[0] == (byte)(id >> 8) && buf[1] == (byte)id) times.Add(sw.Elapsed.TotalMilliseconds);
                    }
                }
                catch { }
            }
            if (times.Count < Domains.Length / 2) return null;
            times.Sort();
            return times[times.Count / 2];
        }

        static readonly Tuple<string, string, string>[] PublicDns =
        {
            Tuple.Create("Cloudflare", "1.1.1.1", "1.0.0.1"),
            Tuple.Create("Google", "8.8.8.8", "8.8.4.4"),
            Tuple.Create("Quad9", "9.9.9.9", "149.112.112.112"),
        };

        static TweakCard DnsCard()
        {
            var c = new TweakCard { Icon = "🌐", Title = "Hurtigere internet (DNS)" };
            var nic = ActiveNic();
            if (nic == null) { c.State = "info"; c.Badge = "Ingen forbindelse"; c.Text = "Opticon kunne ikke finde en aktiv netværksforbindelse."; return c; }
            var cur = nic.GetIPProperties().DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();
            if (cur.Count == 0) { c.State = "info"; c.Badge = "Ukendt"; c.Text = "Kunne ikke læse, hvilken DNS-server du bruger."; return c; }
            var curPub = PublicDns.FirstOrDefault(p => cur.Any(a => a.ToString() == p.Item2 || a.ToString() == p.Item3));
            string curName = curPub != null ? curPub.Item1 + " (" + cur[0] + ")" : (cur[0].ToString().StartsWith("192.168.") || cur[0].ToString().StartsWith("10.") || cur[0].ToString().StartsWith("172.") ? "din router (" + cur[0] + ")" : "din udbyder (" + cur[0] + ")");

            var results = new Dictionary<string, double?>();
            var tasks = new List<System.Threading.Tasks.Task>();
            var lk = new object();
            Action<string, IPAddress> run = (name, ip) => { var t = DnsTime(ip); lock (lk) results[name] = t; };
            tasks.Add(System.Threading.Tasks.Task.Run(() => run("nu", cur[0])));
            foreach (var p in PublicDns) { var pp = p; tasks.Add(System.Threading.Tasks.Task.Run(() => run(pp.Item1, IPAddress.Parse(pp.Item2)))); }
            System.Threading.Tasks.Task.WaitAll(tasks.ToArray(), 12000);

            double? now = results.ContainsKey("nu") ? results["nu"] : null;
            var best = PublicDns.Where(p => results.ContainsKey(p.Item1) && results[p.Item1].HasValue).OrderBy(p => results[p.Item1].Value).FirstOrDefault();
            Func<double?, string> ms = v => v.HasValue ? Math.Round(v.Value) + " ms" : "intet svar";
            c.Now = "Nu: " + ms(now);
            var line = "Svartid: " + curName + " " + ms(now) + " · " + string.Join(" · ", PublicDns.Select(p => p.Item1 + " " + ms(results.ContainsKey(p.Item1) ? results[p.Item1] : null)));
            bool backup = LoadBackup().ContainsKey("dns");
            if (best != null && curPub == null && now.HasValue && results[best.Item1].Value + 10 < now.Value && results[best.Item1].Value < now.Value * 0.75)
            {
                c.State = "tip"; c.Badge = "Kan blive hurtigere"; c.Can = best.Item1 + ": " + ms(results[best.Item1]);
                c.Text = "Hver gang du åbner en side eller et spil kobler på, slår pc'en navnet op hos en DNS-server. " + best.Item1 + " svarer hurtigere end " + curName + ". Det gør sider og spil-lobbyer lidt kvikkere. Det giver ikke lavere ping i selve spillet.\n\n" + line + "\n\nSkiftet gælder kun denne pc og kan altid sættes tilbage.";
                c.Action = "🌐  Skift til " + best.Item1; c.ActionId = "fix:dns-" + best.Item1.ToLowerInvariant();
            }
            else
            {
                c.State = "good"; c.Badge = "✓ Hurtig nok";
                c.Text = (curPub != null ? "Du bruger allerede " + curPub.Item1 + ". " : "Din nuværende DNS er lige så hurtig som de offentlige. Ingen grund til at skifte. ") + "\n\n" + line;
            }
            if (backup || curPub != null) { c.Action2 = "↩  Brug routerens DNS igen"; c.Action2Id = "fix:dns-auto"; }
            return c;
        }

        // ================= Frigør plads =================
        static long FileSize(string path)
        {
            try
            {
                var dir = Path.GetDirectoryName(path); var name = Path.GetFileName(path);
                var f = new DirectoryInfo(dir).EnumerateFiles(name, new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true }).FirstOrDefault();
                return f != null ? f.Length : 0;
            }
            catch { return 0; }
        }

        static TweakCard SpaceCard(bool laptop)
        {
            var c = new TweakCard { Icon = "🗄", Title = "Frigør diskplads" };
            var sys = Path.GetPathRoot(Environment.SystemDirectory);
            var tips = new List<string>(); var ok = new List<string>(); var fixes = new List<string>();
            long hib = FileSize(Path.Combine(sys, "hiberfil.sys")), page = FileSize(Path.Combine(sys, "pagefile.sys"));
            double gb(long b) => Math.Round(b / 1073741824.0, 1);
            if (hib > 2L << 30)
            {
                if (!laptop) { tips.Add("💡 Dvalefilen fylder " + gb(hib) + " GB. Stationære pc'er bruger næsten aldrig dvale, så slå den fra og få pladsen tilbage. (Det slår også \"Hurtig start\" fra, så pc'en lukker helt ned, når du slukker.)"); fixes.Add("hiboff"); }
                else ok.Add("Dvalefil " + gb(hib) + " GB (bruges af den bærbare ✓)");
            }
            else if (hib == 0) ok.Add("Ingen dvalefil ✓");
            if (Directory.Exists(Path.Combine(sys, "Windows.old"))) tips.Add("💡 Der ligger en gammel Windows-installation (Windows.old). Den fylder typisk 10-30 GB. Er Windows kørt fint i et par uger, kan den slettes: Diskoprydning → \"Ryd systemfiler\" → \"Tidligere Windows-installationer\".");
            if (page > 0)
            {
                double ram = 0; try { ram = Convert.ToDouble(Wmi.Prop(Wmi.First(@"root\cimv2", "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"), "TotalPhysicalMemory") ?? 0); } catch { }
                if (ram > 0 && page > ram * 1.5 && page > 16L << 30) tips.Add("💡 Sidefilen fylder " + gb(page) + " GB, hvilket er meget. Står den til en fast størrelse, så sæt den til \"Systemstyret\": Start → \"Juster Windows' udseende og ydeevne\" → Avanceret → Virtuel hukommelse.");
                else ok.Add("Sidefil " + gb(page) + " GB ✓");
            }
            tips.Add("💡 Windows gemmer gamle opdateringer, som kan fylde flere GB. Diskoprydning → \"Ryd systemfiler\" → sæt flueben ved \"Windows Update-oprydning\".");
            c.State = fixes.Count > 0 || tips.Count > 1 ? "tip" : "info";
            c.Badge = "💡 " + tips.Count + " forslag";
            c.Text = string.Join("\n\n", tips.Concat(ok.Count > 0 ? new[] { string.Join(" · ", ok) } : new string[0]));
            if (fixes.Count > 0) { c.Action = "✓  Slå dvale fra (" + gb(hib) + " GB)"; c.ActionId = "fix:" + string.Join(",", fixes); }
            c.Action2 = "🧹  Diskoprydning"; c.Action2Id = "run:cleanmgr.exe";
            return c;
        }

        // ================= Snappy Windows =================
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref bool vparam, uint winIni);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr vparam, uint winIni);
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042, SPI_SETCLIENTAREAANIMATION = 0x1043;
        const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        static bool Animations() { bool v = true; SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref v, 0); return v; }
        static void SetAnimations(bool on) { SystemParametersInfo(SPI_SETCLIENTAREAANIMATION, 0, on ? new IntPtr(1) : IntPtr.Zero, 0x01 | 0x02); }

        static TweakCard SnappyCard()
        {
            var c = new TweakCard { Icon = "⚡", Title = "Et kvikkere Windows" };
            var tips = new List<string>(); var ok = new List<string>(); var fixes = new List<string>();
            double ramGb = 0; try { ramGb = Convert.ToDouble(Wmi.Prop(Wmi.First(@"root\cimv2", "SELECT TotalVisibleMemorySize FROM Win32_OperatingSystem"), "TotalVisibleMemorySize") ?? 0) / 1048576.0; } catch { }
            bool weak = (ramGb > 0 && ramGb <= 8.5) || Environment.ProcessorCount <= 4;
            bool anim = Animations();
            int transp; using (var k = Registry.CurrentUser.OpenSubKey(Personalize)) transp = k == null ? 1 : Convert.ToInt32(k.GetValue("EnableTransparency", 1));
            string delay; using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) delay = Convert.ToString(k?.GetValue("MenuShowDelay", "400")) ?? "400";
            int delayMs; int.TryParse(delay, out delayMs);
            if (weak && (anim || transp == 1)) { tips.Add("💡 Din pc har " + Math.Round(ramGb) + " GB RAM og " + Environment.ProcessorCount + " tråde. Slå animationer og gennemsigtighed fra, så vinduer og menuer reagerer med det samme."); fixes.Add("snappy"); }
            else if (anim || transp == 1) ok.Add("Animationer er slået til (din pc er kraftig nok, så det koster ikke mærkbart)");
            else ok.Add("Animationer og gennemsigtighed er slået fra ✓");
            if (delayMs > 200) { tips.Add("💡 Menuer venter " + delayMs + " ms, før de åbner. Sæt det til 100 ms, så føles Windows hurtigere."); if (!fixes.Contains("snappy")) fixes.Add("menudelay"); }
            else ok.Add("Menuer åbner hurtigt ✓");

            // Hurtig start: "Luk computeren" lukker ikke helt ned
            int? hiberboot = null;
            try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power")) hiberboot = k == null ? (int?)null : Convert.ToInt32(k.GetValue("HiberbootEnabled", 0)); } catch { }
            double days = Environment.TickCount64 / 86400000.0;
            if (hiberboot == 1 && days >= 3) { tips.Add("💡 Windows har kørt i " + Math.Round(days, 1) + " dage uden at starte helt forfra. Det er \"Hurtig start\": når du slukker, går Windows i en slags dvale i stedet for at lukke ned. Det kan give sære fejl og hukommelse, der langsomt fyldes. Genstart en gang om ugen, eller slå Hurtig start fra."); fixes.Add("faststartoff"); }
            else if (hiberboot == 1) ok.Add("Hurtig start er slået til (genstart en gang om ugen)");

            bool backup = LoadBackup().ContainsKey("snappy");
            c.State = fixes.Count > 0 ? "tip" : "good";
            c.Badge = fixes.Count > 0 ? "💡 " + tips.Count + " forslag" : "✓ Alt godt";
            c.Text = string.Join("\n\n", tips.Concat(ok.Count > 0 ? new[] { string.Join(" · ", ok) } : new string[0]));
            var userFixes = fixes.Where(f => f != "faststartoff").ToList();
            if (userFixes.Count > 0) { c.Action = "⚡  Gør Windows kvikkere"; c.ActionId = "fix:" + string.Join(",", userFixes); }
            else if (fixes.Contains("faststartoff")) { c.Action = "✓  Slå Hurtig start fra"; c.ActionId = "fix:faststartoff"; }
            if (backup) { c.Action2 = "↩  Sæt animationer tilbage"; c.Action2Id = "fix:unsnappy"; }
            else if (userFixes.Count > 0 && fixes.Contains("faststartoff")) { c.Action2 = "✓  Slå Hurtig start fra"; c.Action2Id = "fix:faststartoff"; }
            return c;
        }

        // ================= Rettelser =================
        /// <summary>Udfører én rettelse og returnerer en kort tekst (eller null, hvis id'et ikke er herfra).</summary>
        public static string Fix(string id)
        {
            try
            {
                if (id == "esaver30")
                {
                    Ps("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT SUB_ENERGYSAVER ESBATTTHRESHOLD 30");
                    Ps("powercfg.exe", "/setactive SCHEME_CURRENT");
                    return "Energisparer slår nu til ved 30 %";
                }
                if (id.StartsWith("dns-"))
                {
                    var nic = ActiveNic(); if (nic == null) return "Fandt ingen aktiv netværksforbindelse";
                    if (id == "dns-auto")
                    {
                        Ps("netsh.exe", "interface ipv4 set dnsservers name=\"" + nic.Name + "\" source=dhcp");
                        var b = LoadBackup(); b.Remove("dns"); SaveBackup(b);
                        return "DNS er sat tilbage til routerens (automatisk)";
                    }
                    var p = PublicDns.FirstOrDefault(x => "dns-" + x.Item1.ToLowerInvariant() == id); if (p == null) return null;
                    Ps("netsh.exe", "interface ipv4 set dnsservers name=\"" + nic.Name + "\" source=static address=" + p.Item2 + " register=primary validate=no");
                    Ps("netsh.exe", "interface ipv4 add dnsservers name=\"" + nic.Name + "\" address=" + p.Item3 + " index=2 validate=no");
                    Ps("ipconfig.exe", "/flushdns");
                    var bk = LoadBackup(); bk["dns"] = nic.Name; SaveBackup(bk);
                    return "DNS er skiftet til " + p.Item1 + " (" + p.Item2 + ") på \"" + nic.Name + "\". Kan sættes tilbage samme sted";
                }
                if (id == "hiboff") { Ps("powercfg.exe", "/hibernate off"); return "Dvale er slået fra, og pladsen er frigjort"; }
                if (id == "faststartoff")
                {
                    using (var k = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", true)) k.SetValue("HiberbootEnabled", 0, RegistryValueKind.DWord);
                    return "Hurtig start er slået fra. Nu lukker pc'en helt ned, når du slukker";
                }
                if (id == "snappy" || id == "menudelay")
                {
                    var b = LoadBackup();
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop", true))
                    {
                        if (!b.ContainsKey("menudelay")) b["menudelay"] = Convert.ToString(k.GetValue("MenuShowDelay", "400"));
                        k.SetValue("MenuShowDelay", "100", RegistryValueKind.String);
                    }
                    if (id == "snappy")
                    {
                        using (var k = Registry.CurrentUser.CreateSubKey(Personalize, true))
                        {
                            if (!b.ContainsKey("transparency")) b["transparency"] = Convert.ToString(k.GetValue("EnableTransparency", 1));
                            k.SetValue("EnableTransparency", 0, RegistryValueKind.DWord);
                        }
                        if (!b.ContainsKey("animations")) b["animations"] = Animations() ? "1" : "0";
                        SetAnimations(false);
                    }
                    b["snappy"] = "1"; SaveBackup(b);
                    return id == "snappy" ? "Animationer og gennemsigtighed er slået fra, og menuer åbner hurtigere (nogle ændringer ses først efter log ud/ind)" : "Menuer åbner nu hurtigere (efter log ud/ind)";
                }
                if (id == "unsnappy")
                {
                    var b = LoadBackup();
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop", true)) if (b.ContainsKey("menudelay")) k.SetValue("MenuShowDelay", b["menudelay"], RegistryValueKind.String);
                    using (var k = Registry.CurrentUser.CreateSubKey(Personalize, true)) if (b.ContainsKey("transparency")) k.SetValue("EnableTransparency", int.Parse(b["transparency"]), RegistryValueKind.DWord);
                    if (b.ContainsKey("animations")) SetAnimations(b["animations"] == "1");
                    foreach (var key in new[] { "menudelay", "transparency", "animations", "snappy" }) b.Remove(key);
                    SaveBackup(b);
                    return "Animationer, gennemsigtighed og menuer er sat tilbage, som de var";
                }
            }
            catch (Exception e) { App.Log("Retter " + id + ": " + e); return "Det lykkedes ikke (" + e.Message + ")"; }
            return null;
        }
    }
}
