using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Opticon.Services;

namespace Opticon.Pages
{
    public partial class ToolsPage : UserControl
    {
        bool loaded;
        List<PickRow> ads, bloat, installs, priv, drvRows;
        List<DriverPkg> oldDrivers;

        public ToolsPage() { InitializeComponent(); }

        public void OnShown() { if (!loaded) { loaded = true; Load(); } }

        async void Load()
        {
            RestoreSub.Text += " " + await Task.Run(() => RestorePoint.Last());
            LoadAds();
            LoadPriv();
            try { bloat = await Task.Run(() => Bloat.Installed()); BloatList.ItemsSource = bloat; if (bloat.Count == 0) { BloatSub.Text = "✓ Ingen af de typiske forudinstallerede apps er på pc'en."; BtnBloat.IsEnabled = false; } }
            catch (Exception ex) { App.Log("Forudinstallerede apps: " + ex); BloatSub.Text = "Kunne ikke læse apps: " + ex.Message; }
            try { installs = await Task.Run(() => Installs.Rows()); InstallList.ItemsSource = installs; } catch (Exception ex) { App.Log("Programmer: " + ex); }
            try
            {
                var bats = await Task.Run(() => Battery.Read());
                if (bats.Count > 0)
                {
                    var b = bats[0]; var da = new CultureInfo("da-DK");
                    BatCard.Visibility = Visibility.Visible;
                    BatBig.Text = Math.Round(b.Health) + " % af den oprindelige kapacitet";
                    BatBig.Foreground = DotBrushes.For(b.Health >= 80 ? "#4ADE80" : b.Health >= 60 ? "#F6C344" : "#FF5D6C");
                    BatText.Text = string.Format(da, "{0}: kan nu holde {1:N0} mWh af de oprindelige {2:N0} mWh{3}. ", b.Name, b.Full, b.Design, b.Cycles > 0 ? " · " + b.Cycles + " opladninger" : "") +
                        (b.Health >= 80 ? "Batteriet er sundt." : b.Health >= 60 ? "Batteriet er slidt og holder mærkbart kortere end som nyt. Helt normalt efter et par år." : "Batteriet er meget slidt. Overvej at få det skiftet, især hvis pc'en slukker uventet.") +
                        " Tip: lader du altid op til 100 % og har den i stik hele dagen, så slå \"Smart opladning\" eller \"Batteribeskyttelse\" (80 %) til i producentens app (fx Lenovo Vantage).";
                }
            }
            catch (Exception ex) { App.Log("Batteri: " + ex.Message); }
        }

        async void LoadAds()
        {
            try { ads = await Task.Run(() => Ads.Rows()); }
            catch (Exception ex) { App.Log("Reklamer: " + ex); AdsSub.Text = "Kunne ikke læse indstillingerne: " + ex.Message; BtnAds.IsEnabled = false; return; }
            AdsList.ItemsSource = ads;
            int on = ads.Count(a => a.Installed);
            AdsSub.Text = on == 0 ? "✓ Alle reklamer og forslag er slået fra." : on + " af " + ads.Count + " er slået til. Slå dem fra med ét klik. Kan altid sættes tilbage.";
            AdsList.Visibility = on == 0 ? Visibility.Collapsed : Visibility.Visible;
            BtnAds.Visibility = on == 0 ? Visibility.Collapsed : Visibility.Visible;
            BtnAdsUndo.Visibility = Ads.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        }

        void Ads_Click(object sender, RoutedEventArgs e)
        {
            var sel = ads.Where(a => a.Selected && a.Installed).Select(a => a.Id).ToList();
            if (sel.Count == 0) return;
            try { Ads.TurnOff(sel); MessageBox.Show("✓ " + sel.Count + " ting er slået fra. Nogle træder først i kraft, når du logger ud og ind igen.", "Opticon", MessageBoxButton.OK, MessageBoxImage.Information); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Opticon"); }
            LoadAds();
        }

        void AdsUndo_Click(object sender, RoutedEventArgs e)
        {
            try { Ads.Restore(); MessageBox.Show("Indstillingerne er sat tilbage, som de var.", "Opticon"); } catch (Exception ex) { MessageBox.Show(ex.Message, "Opticon"); }
            LoadAds();
        }

        async void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (!Admin.IsElevated)
            {
                if (MessageBox.Show("Det kræver administrator at lave et gendannelsespunkt.\n\nGenstarte Opticon som administrator nu?", "Opticon", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Admin.RestartElevated("--page tools");
                return;
            }
            BtnRestore.IsEnabled = false; RestoreSub.Text = "Laver gendannelsespunkt (kan tage et minut)…";
            try { var m = await Task.Run(() => RestorePoint.Create("Opticon " + DateTime.Now.ToString("dd-MM-yyyy HH:mm"))); RestoreSub.Text = m + " " + await Task.Run(() => RestorePoint.Last()); }
            catch (Exception ex) { RestoreSub.Text = (ex.InnerException ?? ex).Message; }
            BtnRestore.IsEnabled = true;
        }

        void Rstrui_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "rstrui.exe")) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        async void Bloat_Click(object sender, RoutedEventArgs e)
        {
            var sel = bloat.Where(b => b.Selected && b.Installed).ToList();
            if (sel.Count == 0) return;
            if (MessageBox.Show("Disse apps fjernes for din bruger:\n\n" + string.Join("\n", sel.Select(s => "•  " + s.Name)) + "\n\nDe kan hentes igen gratis i Microsoft Store. Fortsæt?", "Fjern apps", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            BtnBloat.IsEnabled = false;
            try { foreach (var b in sel) { b.Status = "Fjerner…"; var r = b; b.Status = await Task.Run(() => Bloat.Remove(r)); if (b.Status.StartsWith("✓")) b.Installed = false; } }
            catch (Exception ex) { App.Log("Fjern apps: " + ex); MessageBox.Show(ex.Message, "Opticon"); }
            finally { BtnBloat.IsEnabled = true; }
            BloatSub.Text = "Færdig. Fjernede apps forsvinder fra listen næste gang, du åbner siden.";
        }

        async void Install_Click(object sender, RoutedEventArgs e)
        {
            var sel = installs.Where(i => i.Selected && !i.Installed).ToList();
            if (sel.Count == 0) { MessageBox.Show("Sæt flueben ved de programmer, du vil installere (dem, der ikke allerede er installeret).", "Opticon"); return; }
            BtnInstall.IsEnabled = false;
            int n = 0;
            try
            {
                foreach (var i in sel)
                {
                    n++; InstallSub.Text = "Installerer " + i.Name + " (" + n + " af " + sel.Count + ")… Windows kan spørge om lov.";
                    i.Status = "Installerer…"; var id = i.Id;
                    try { i.Status = await Task.Run(() => Installs.Install(id)); }
                    catch (Exception ex) { App.Log("winget " + id + ": " + ex.Message); i.Status = ex is System.ComponentModel.Win32Exception ? "winget mangler" : "Fejl"; }
                    if (i.Status.StartsWith("✓")) { i.Installed = true; i.Selected = false; }
                }
                InstallSub.Text = sel.Any(x => x.Status == "winget mangler") ? "winget (App Installer) mangler. Installér \"App Installer\" fra Microsoft Store, og prøv igen." : "Færdig. Programmerne ligger i Start-menuen.";
            }
            finally { BtnInstall.IsEnabled = true; }
        }

        // ---------- Lækket mail ----------
        void LeakMail_KeyDown(object sender, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Enter) Leak_Click(sender, null); }

        async void Leak_Click(object sender, RoutedEventArgs e)
        {
            var mail = LeakMail.Text.Trim();
            if (!System.Text.RegularExpressions.Regex.IsMatch(mail, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) { LeakResult.Visibility = Visibility.Visible; LeakResult.Foreground = DotBrushes.For("#F5B83D"); LeakResult.Text = "Skriv en gyldig e-mailadresse."; return; }
            BtnLeak.IsEnabled = false; LeakResult.Visibility = Visibility.Visible; LeakResult.Foreground = DotBrushes.For("#9AA3B5"); LeakResult.Text = "Slår op…";
            string err = null;
            var res = await Task.Run(() => Leak.Check(mail, out err));
            BtnLeak.IsEnabled = true;
            if (res == null) { LeakResult.Foreground = DotBrushes.For("#F5B83D"); LeakResult.Text = "Kunne ikke slå op (" + err + ")."; return; }
            if (res.Count == 0)
            {
                LeakResult.Foreground = DotBrushes.For("#4ADE80");
                LeakResult.Text = "✓ " + mail + " er ikke fundet i nogen kendte datalæk. Godt! Brug stadig forskellige adgangskoder overalt, fx med en adgangskode-manager.";
            }
            else
            {
                LeakResult.Foreground = DotBrushes.For("#F5B83D");
                LeakResult.Text = "⚠ " + mail + " er med i " + res.Count + (res.Count == 1 ? " kendt datalæk" : " kendte datalæk") + ":\n" + string.Join(", ", res.Take(25)) + (res.Count > 25 ? " og " + (res.Count - 25) + " til" : "") +
                    "\n\nHvad gør jeg? 1) Skift adgangskode på de sider, især hvis du stadig bruger dem. 2) Brugte du den samme kode andre steder, så skift den også dér. 3) Slå totrinsbekræftelse til på din mail og vigtige konti. Gratis hjælp: Bitwarden kan lave og huske stærke koder (se Installér programmer).";
            }
            App.Log("Mail-tjek: " + res.Count + " læk");
        }

        void Hibp_Click(object sender, RoutedEventArgs e) { try { Process.Start(new ProcessStartInfo("https://haveibeenpwned.com/") { UseShellExecute = true }); } catch { } }

        // ---------- Privatliv ----------
        async void LoadPriv()
        {
            try { priv = await Task.Run(() => Privacy.Rows()); }
            catch (Exception ex) { App.Log("Privatliv: " + ex); PrivSub.Text = "Kunne ikke læse indstillingerne: " + ex.Message; BtnPriv.IsEnabled = false; return; }
            PrivList.ItemsSource = priv;
            int on = priv.Count(a => a.Installed);
            PrivSub.Text = on == 0 ? "✓ Alt er slået fra." : on + " af " + priv.Count + " er slået til. Punkter, der kræver administrator, springes over, medmindre Opticon kører som administrator. Kan altid sættes tilbage.";
            PrivList.Visibility = on == 0 ? Visibility.Collapsed : Visibility.Visible;
            BtnPriv.Visibility = on == 0 ? Visibility.Collapsed : Visibility.Visible;
            BtnPrivUndo.Visibility = Privacy.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        }

        void Priv_Click(object sender, RoutedEventArgs e)
        {
            var sel = priv.Where(a => a.Selected && a.Installed).Select(a => a.Id).ToList();
            if (sel.Count == 0) return;
            if (!Admin.IsElevated && sel.Any(Privacy.NeedsAdmin))
            {
                var ans = MessageBox.Show("Nogle af de valgte punkter kræver administrator.\n\nJa: genstart Opticon som administrator (tryk så på knappen igen).\nNej: slå kun de andre fra nu.", "Opticon", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (ans == MessageBoxResult.Yes) { Admin.RestartElevated("--page tools"); return; }
                if (ans == MessageBoxResult.Cancel) return;
            }
            try { int skipped = Privacy.TurnOff(sel); MessageBox.Show("✓ " + (sel.Count - skipped) + " ting er slået fra." + (skipped > 0 ? " " + skipped + " kræver administrator og blev sprunget over." : "") + " Nogle træder først i kraft, når du logger ud og ind igen.", "Opticon", MessageBoxButton.OK, MessageBoxImage.Information); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Opticon"); }
            LoadPriv();
        }

        void PrivUndo_Click(object sender, RoutedEventArgs e)
        {
            try { Privacy.Restore(); MessageBox.Show(Privacy.HasBackup ? "Det meste er sat tilbage. Resten kræver administrator: kør Opticon som administrator, og tryk igen." : "Indstillingerne er sat tilbage, som de var.", "Opticon"); } catch (Exception ex) { MessageBox.Show(ex.Message, "Opticon"); }
            LoadPriv();
        }

        // ---------- Reparér ----------
        void RepAsk(string what, string time, Func<bool> run)
        {
            if (MessageBox.Show(what + "\n\nDet tager " + time + ". Et vindue viser, hvad der sker, og Windows spørger om lov. Du kan bruge pc'en imens.\n\nStart nu?", "Reparér Windows", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!run()) MessageBox.Show("Det blev ikke startet (Windows fik ikke lov).", "Opticon");
        }
        void RepSys_Click(object sender, RoutedEventArgs e) { RepAsk("Windows tjekker og reparerer sine egne systemfiler (DISM og SFC).", "10-30 minutter", Repair.SystemFiles); }
        void RepWu_Click(object sender, RoutedEventArgs e) { RepAsk("Windows Update nulstilles: tjenesterne genstartes, og den gamle opdateringscache lægges til side.", "et minut", Repair.WindowsUpdate); }
        void RepNet_Click(object sender, RoutedEventArgs e) { RepAsk("Netværket nulstilles (DNS, Winsock og IP). Internettet forsvinder et øjeblik, og du skal genstarte bagefter. VPN-programmer kan skulle sættes op igen.", "et minut", Repair.Network); }

        // ---------- Gamle drivere ----------
        async void DrvFind_Click(object sender, RoutedEventArgs e)
        {
            BtnDrvFind.IsEnabled = false; DrvSub.Text = "Leder i driverlageret…";
            try
            {
                oldDrivers = await Task.Run(() => OldDrivers.Old(OldDrivers.All()));
                drvRows = oldDrivers.Select(d => new PickRow { Id = d.Published, Name = d.Provider + " · " + d.Class + " · version " + d.Version, Note = d.Original + (d.Date > DateTime.MinValue ? " · fra " + d.Date.ToString("dd-MM-yyyy") : ""), State = d.Bytes > 0 ? Cleanup.Fmt(d.Bytes) : "", Selected = true, Installed = true }).ToList();
                DrvList.ItemsSource = drvRows;
                long total = oldDrivers.Sum(d => d.Bytes);
                DrvSub.Text = oldDrivers.Count == 0 ? "✓ Ingen gamle drivere. Driverlageret er ryddeligt." : oldDrivers.Count + " gamle drivere fylder " + Cleanup.Fmt(total) + ". Den nyeste version af hver beholdes. Bagefter kan du ikke \"rulle tilbage\" til en gammel version i Enhedshåndtering.";
                BtnDrv.IsEnabled = oldDrivers.Count > 0;
            }
            catch (Exception ex) { App.Log("Gamle drivere: " + ex); DrvSub.Text = "Kunne ikke læse driverlageret: " + ex.Message; }
            BtnDrvFind.IsEnabled = true;
        }

        async void Drv_Click(object sender, RoutedEventArgs e)
        {
            var sel = drvRows.Where(r => r.Selected && r.Installed).ToList();
            if (sel.Count == 0) return;
            if (!Admin.IsElevated)
            {
                if (MessageBox.Show("Det kræver administrator at fjerne drivere.\n\nGenstarte Opticon som administrator nu? Tryk så på \"Find gamle drivere\" igen.", "Opticon", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Admin.RestartElevated("--page tools");
                return;
            }
            if (MessageBox.Show(sel.Count + " gamle drivere fjernes. Den nyeste version af hver beholdes, og drivere i brug kan ikke fjernes.\n\nFortsæt?", "Gamle drivere", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            BtnDrv.IsEnabled = false; BtnDrvFind.IsEnabled = false;
            int ok = 0;
            try
            {
                foreach (var r in sel)
                {
                    r.Status = "Fjerner…";
                    var d = oldDrivers.First(x => x.Published == r.Id);
                    bool done = await Task.Run(() => OldDrivers.Remove(d));
                    r.Status = done ? "✓ Fjernet" : "I brug, beholdt";
                    if (done) { ok++; r.Installed = false; }
                }
            }
            finally { BtnDrvFind.IsEnabled = true; }
            DrvSub.Text = "Færdig: " + ok + " af " + sel.Count + " fjernet.";
        }

        void BatReport_Click(object sender, RoutedEventArgs e) { try { Battery.OpenReport(); } catch (Exception ex) { MessageBox.Show(ex.Message); } }

        async void Net_Click(object sender, RoutedEventArgs e)
        {
            BtnNet.IsEnabled = false;
            try
            {
                var r = await Task.Run(() => NetTest.Run(s => Dispatcher.BeginInvoke(new Action(() => NetSub.Text = s))));
                NetSub.Text = "Forbindelse: " + r.Item1;
                NetList.ItemsSource = r.Item2;
                NetAdvice.Text = string.Join("\n", r.Item3.Select(a => a.StartsWith("✓") ? a : "💡 " + a));
                App.Log("Netværkstest: " + r.Item1 + " · " + string.Join(" | ", r.Item2.Select(x => x.Target + " " + x.Result)));
            }
            catch (Exception ex) { NetSub.Text = "Testen fejlede: " + ex.Message; }
            BtnNet.IsEnabled = true;
        }
    }
}
