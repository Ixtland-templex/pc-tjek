using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;

namespace Opticon.Services
{
    /// <summary>Sender fejlrapporter og idéer til samme Google-regneark som benchmark-resultaterne (fanen "Feedback").</summary>
    public static class Feedback
    {
        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public static string PcInfo()
        {
            try { return Health.SupportInfo(); } catch (Exception e) { return "Opticon " + Updater.Current.ToString(3) + " (pc-info fejlede: " + e.Message + ")"; }
        }

        /// <summary>De seneste linjer af loggen, uden brugernavn og brugermappe.</summary>
        public static string LogTail(int lines = 150)
        {
            try
            {
                var f = Path.Combine(App.DataDir, "opticon.log");
                if (!File.Exists(f)) return "(ingen log)";
                List<string> all;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs)) all = sr.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
                var txt = string.Join("\n", all.Skip(Math.Max(0, all.Count - lines)));
                return Scrub(txt.Length > 25000 ? txt.Substring(txt.Length - 25000) : txt);
            }
            catch (Exception e) { return "(kunne ikke læse loggen: " + e.Message + ")"; }
        }

        public static string Scrub(string s)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) s = s.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            var user = Environment.UserName;
            if (!string.IsNullOrEmpty(user) && user.Length >= 3) s = s.Replace(user, "<bruger>", StringComparison.OrdinalIgnoreCase);
            var pc = Environment.MachineName;
            if (!string.IsNullOrEmpty(pc) && pc.Length >= 3) s = s.Replace(pc, "<pc>", StringComparison.OrdinalIgnoreCase);
            return s;
        }

        /// <summary>Returnerer null ved succes, ellers en fejltekst.</summary>
        public static string Send(string type, string text, string mail, string pc, string log)
        {
            var url = Community.Url;
            if (string.IsNullOrEmpty(url)) return "ingen forbindelse til serveren";
            var body = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                { "type", "feedback" }, { "kind", type }, { "app", Updater.Current.ToString(3) },
                { "text", Scrub(text) }, { "mail", mail ?? "" }, { "pc", Scrub(pc ?? "") }, { "log", log ?? "" }
            });
            var resp = http.PostAsync(url, new StringContent(body, System.Text.Encoding.UTF8, "text/plain")).Result;
            var txt = resp.Content.ReadAsStringAsync().Result;
            try
            {
                using (var d = JsonDocument.Parse(txt))
                {
                    if (d.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean()) { App.Log("Feedback sendt (" + type + ")"); return null; }
                    return d.RootElement.TryGetProperty("error", out var er) ? er.GetString() : "ukendt svar";
                }
            }
            catch { return "uventet svar fra serveren"; }
        }
    }
}
