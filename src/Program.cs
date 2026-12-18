using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

[assembly: AssemblyTitle("Spicetify Update")]
[assembly: AssemblyDescription("Spicetify updates on Spotify launch and on demand")]
[assembly: AssemblyVersion("2.0.0.0")]

namespace SpicetifyButton
{
    internal sealed class Outcome
    {
        internal string Summary;
        internal string Text;
        internal bool Ok;
        internal Outcome(string summary, string text, bool ok)
        {
            Summary = summary;
            Text = text;
            Ok = ok;
        }
    }

    internal static class Cli
    {
        internal static readonly string PathToCli = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "spicetify", "spicetify.exe");

        internal static ProcessStartInfo StartInfo()
        {
            return new ProcessStartInfo
            {
                FileName = PathToCli,
                Arguments = "update",
                WorkingDirectory = Path.GetDirectoryName(PathToCli),
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
        }

        internal static Outcome Parse(int code, string log)
        {
            string clean = Regex.Replace(log, @"\x1B\[[0-?]*[ -/]*[@-~]", "").Replace('\r', '\n');
            clean = Regex.Replace(clean, @"\n{2,}", "\n").Trim();
            string summary;
            bool ok = false;
            if (Regex.IsMatch(clean, "cannot fetch latest release|failed to download|network is unreachable|no such host", RegexOptions.IgnoreCase))
                summary = "Không tải được bản cập nhật. Kiểm tra kết nối rồi thử lại.";
            else if (code != 0 || Regex.IsMatch(clean, @"(?im)^\s*(error\b|fatal\b|panic:)|permission denied|failed to (apply|restore|update)"))
                summary = "Lệnh gặp lỗi. Xem chi tiết ở bên dưới.";
            else if (Regex.IsMatch(clean, "successfully updated spicetify", RegexOptions.IgnoreCase))
            {
                ok = true;
                summary = "Đã cập nhật Spicetify.";
            }
            else if (Regex.IsMatch(clean, "spicetify is up.to.date", RegexOptions.IgnoreCase))
            {
                ok = true;
                summary = "Spicetify đang ở phiên bản mới nhất.";
            }
            else
                summary = "Lệnh đã chạy xong. Xem kết quả để kiểm tra phiên bản.";
            string tail = clean.Length > 6000 ? clean.Substring(clean.Length - 6000) : clean;
            return new Outcome(summary, tail.Length == 0 ? "Exit code " + code : tail, ok);
        }

        internal static Outcome Update()
        {
            // No shell, updater tasks, network service, or arguments from a caller.
            if (!File.Exists(PathToCli))
                return new Outcome("Không tìm thấy Spicetify trên máy.", PathToCli, false);
            using (var gate = new Mutex(false, @"Local\SpicetifyUpdateButton.SingleUpdate"))
            {
                bool acquired;
                try { acquired = gate.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                    return new Outcome("Đang cập nhật trong cửa sổ khác.", "", false);
                try
                {
                    var others = Process.GetProcessesByName("spicetify");
                    foreach (var item in others) item.Dispose();
                    if (others.Length > 0)
                        return new Outcome("Spicetify đang chạy một lệnh khác. Hãy thử lại sau.", "", false);
                    using (var p = new Process())
                    {
                        p.StartInfo = StartInfo();
                        p.Start();
                        p.StandardInput.Close();
                        var output = p.StandardOutput.ReadToEndAsync();
                        var error = p.StandardError.ReadToEndAsync();
                        p.WaitForExit();
                        // Spotify itself may inherit a pipe from a child process.
                        Task.WaitAll(new Task[] { output, error }, 1800);
                        string text = (output.IsCompleted ? output.Result : "") + "\n" +
                                      (error.IsCompleted ? error.Result : "");
                        return Parse(p.ExitCode, text);
                    }
                }
                finally { gate.ReleaseMutex(); }
            }
        }
    }

    internal sealed class Panel
    {
        internal readonly Window Form;
        readonly ToggleButton allow;
        readonly TextBlock switchLabel, message;
        readonly Button run;
        readonly TextBox result;
        readonly Expander more;
        readonly ProgressBar progress;
        readonly Func<Outcome> update;
        readonly LaunchSettings settings;
        readonly TextBlock lastCheck;
        bool busy;

        internal Panel(Func<Outcome> updateCommand, LaunchSettings saved)
        {
            settings = saved;
            update = updateCommand;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml"))
                Form = (Window)XamlReader.Load(stream);

            allow = (ToggleButton)Form.FindName("Allow");
            switchLabel = (TextBlock)Form.FindName("SwitchLabel");
            run = (Button)Form.FindName("Run");
            result = (TextBox)Form.FindName("Result");
            more = (Expander)Form.FindName("More");
            message = (TextBlock)Form.FindName("Message");
            progress = (ProgressBar)Form.FindName("Progress");

            lastCheck = (TextBlock)Form.FindName("LastCheck");
            allow.Click += Save;
            Form.Activated += delegate { if (!busy) Sync(); };
            run.Click += Click;
            Form.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!busy) return;
                e.Cancel = true;
                message.Text = "Hãy đợi lệnh đang chạy kết thúc rồi đóng cửa sổ.";
            };
            Sync();
        }

        void Sync()
        {
            bool enabled = settings.Enabled;
            allow.IsChecked = enabled;
            switchLabel.Text = enabled ? "BẬT" : "TẮT";
            switchLabel.Foreground = (Brush)Form.FindResource(enabled ? "Accent" : "Quiet");
            allow.IsEnabled = !busy;
            run.IsEnabled = !busy;
            lastCheck.Text = settings.ReadLast();
            lastCheck.Visibility = String.IsNullOrEmpty(lastCheck.Text) ? Visibility.Collapsed : Visibility.Visible;
            run.Content = busy ? "Đang cập nhật…" : "Cập nhật ngay";
            progress.IsIndeterminate = busy;
            progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        void Save(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            bool value = allow.IsChecked == true;
            more.Visibility = Visibility.Collapsed;
            try
            {
                settings.Set(value);
                message.Text = value
                    ? "Đã bật và lưu. Mở Spotify bằng lối tắt để cập nhật."
                    : "Đã tắt và lưu. Bạn vẫn có thể cập nhật thủ công.";
                message.Foreground = (Brush)Form.FindResource("Accent");
            }
            catch (Exception ex)
            {
                message.Text = ex.Message;
                message.Foreground = Brushes.Wheat;
            }
            Sync();
        }

        async void Click(object sender, RoutedEventArgs e)
        {
            if (busy) return;
            busy = true;
            Sync();
            more.IsExpanded = false;
            more.Visibility = Visibility.Collapsed;
            message.Text = "Đang chạy spicetify update. Vui lòng đợi…";
            Outcome outcome;
            try { outcome = await Task.Run(update); }
            catch (Exception ex) {
                outcome = new Outcome("Không hoàn tất được lệnh. Xem chi tiết bên dưới.", ex.Message, false);
            }
            settings.Record(outcome);
            busy = false;
            Sync();
            message.Foreground = outcome.Ok ? (Brush)Form.FindResource("Accent") : Brushes.Wheat;
            message.Text = outcome.Summary;
            result.Text = outcome.Text;
            more.Visibility = outcome.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var saved = LaunchSettings.Current();
            if (args.Length == 1 && args[0] == LaunchSettings.LaunchArgument)
            {
                try { Launcher.Launch(saved, Cli.Update, Launcher.PlayerRunning, Launcher.Open); }
                catch (Exception ex) { MessageBox.Show("Không mở được Spotify. " + ex.Message, "Spicetify Update"); }
                return;
            }
            var app = new Application();
            var panel = new Panel(Cli.Update, saved);
            app.Run(panel.Form);
        }
    }
}
