using System;
using System.Threading.Tasks;
using System.Windows;
using Opticon.Services;

namespace Opticon.Views
{
    public partial class FeedbackWindow : Window
    {
        string pcInfo = "", log = "";

        public FeedbackWindow(string prefill = null, bool bug = true)
        {
            InitializeComponent();
            if (!string.IsNullOrEmpty(prefill)) Msg.Text = prefill;
            RbBug.IsChecked = bug; RbIdea.IsChecked = !bug;
            ChkLog.Checked += (s, e) => UpdatePreview(); ChkLog.Unchecked += (s, e) => UpdatePreview();
            Loaded += async (s, e) =>
            {
                try { DarkTitle(); } catch { }
                Msg.Focus(); Msg.CaretIndex = Msg.Text.Length;
                Preview.Text = "Henter pc-info…";
                await Task.Run(() => { pcInfo = Feedback.PcInfo(); log = Feedback.LogTail(); });
                UpdatePreview();
            };
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        void DarkTitle() { var h = new System.Windows.Interop.WindowInteropHelper(this).Handle; int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }

        void UpdatePreview() { Preview.Text = ChkLog.IsChecked == true ? pcInfo + "\n\n--- Log (seneste linjer) ---\n" + log : "(Kun din tekst og Opticons versionsnummer)"; }

        async void Send_Click(object sender, RoutedEventArgs e)
        {
            if (Msg.Text.Trim().Length < 3) { Status.Text = "Skriv lige et par ord om, hvad der skete."; return; }
            BtnSend.IsEnabled = false; Status.Text = "Sender…";
            string type = RbBug.IsChecked == true ? "fejl" : "idé", text = Msg.Text.Trim(), mail = Mail.Text.Trim();
            bool attach = ChkLog.IsChecked == true;
            string err;
            try { err = await Task.Run(() => Feedback.Send(type, text, mail, attach ? pcInfo : "", attach ? log : "")); }
            catch (Exception ex) { err = ex.Message; }
            if (err == null)
            {
                MessageBox.Show("Tak! Din " + (type == "fejl" ? "fejlrapport" : "idé") + " er sendt.", "Opticon", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
                return;
            }
            Status.Text = "Kunne ikke sende (" + err + "). Tjek internettet og prøv igen, eller skriv på GitHub.";
            BtnSend.IsEnabled = true;
        }

        void Cancel_Click(object sender, RoutedEventArgs e) { Close(); }
    }
}
