using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;

namespace SpicetifyButton
{
    // Only the user's two Spotify shortcuts are eligible. Startup, protocols,
    // scheduled tasks and Spotify.exe are left alone.
    internal sealed class LaunchSettings
    {
        internal const string LaunchArgument = "--open-spotify";
        internal readonly string Home, Player, Tool;
        readonly string[] links;
        internal string Marker { get { return Path.Combine(Home, "auto-update.txt"); } }
        internal string LastCheck { get { return Path.Combine(Home, "last-check.txt"); } }
        internal LaunchSettings(string home, string player, string tool, params string[] shortcuts)
        {
            Home = home; Player = player; Tool = tool;
            links = shortcuts;
        }
        internal static LaunchSettings Current()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpicetifyUpdateButton");
            return new LaunchSettings(dir,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Spotify","Spotify.exe"),
                Path.Combine(dir,"SpicetifyUpdate.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Spotify.lnk"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Spotify.lnk"));
        }
        internal bool Enabled
        {
            get
            {
                try { return File.Exists(Marker) && File.ReadAllText(Marker) == "on"; }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }
        static void Write(string path, byte[] data)
        {
            string temp = Path.Combine(Path.GetDirectoryName(path), "Spicetify-" + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                File.WriteAllBytes(temp, data);
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        internal void Record(Outcome result)
        {
            try
            {
                string summary = result.Summary;
                if (!result.Ok) summary = "Chưa xác nhận được bản cập nhật. Bạn có thể thử lại thủ công.";
                Write(LastCheck, System.Text.Encoding.UTF8.GetBytes(DateTime.Now.ToString("dd/MM HH:mm") + "  ·  " + summary));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        internal string ReadLast()
        {
            try { if(File.Exists(LastCheck)) return File.ReadAllText(LastCheck); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return "";
        }
        bool Matches(dynamic shell, string file, string target, string args)
        {
            if (!File.Exists(file)) return false;
            dynamic sc = shell.CreateShortcut(file);
            return String.Equals((string)sc.TargetPath, target, StringComparison.OrdinalIgnoreCase) &&
                   String.Equals((string)sc.Arguments, args, StringComparison.Ordinal);
        }
        string Backup(int index)
        {
            return Path.Combine(Home, index == 0 ? "Desktop.original.lnk" : "Start.original.lnk");
        }
        void Redirect(dynamic shell, int index)
        {
            string file = links[index], backup = Backup(index);
            byte[] original = File.ReadAllBytes(file);
            Write(backup, original);
            if (!Matches(shell,backup,Player,"")) throw new IOException("Không xác minh được lối tắt gốc.");
            string temp = Path.Combine(Home,"Spotify-" + Guid.NewGuid().ToString("N") + ".lnk");
            try
            {
                dynamic sc = shell.CreateShortcut(temp);
                sc.TargetPath = Tool;
                sc.Arguments = LaunchArgument;
                sc.WorkingDirectory = Home;
                sc.IconLocation = Player + ",0";
                sc.Description = "Spotify · Kiểm tra Spicetify trước khi mở";
                sc.Save();
                if (!Matches(shell,temp,Tool,LaunchArgument) || !Matches(shell,file,Player,""))
                    throw new IOException("Lối tắt Spotify vừa thay đổi.");
                Write(file, File.ReadAllBytes(temp));
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        void Revert(dynamic shell, int index)
        {
            string file = links[index];
            if (!Matches(shell,file,Tool,LaunchArgument)) return;
            string backup = Backup(index);
            if (!Matches(shell,backup,Player,"")) throw new IOException("Không tìm thấy lối tắt gốc của Spotify.");
            Write(file, File.ReadAllBytes(backup));
        }
        internal void Set(bool enable)
        {
            using (var gate = new Mutex(false, @"Local\SpicetifyUpdateButton.Settings"))
            {
                bool locked;
                try { locked = gate.WaitOne(0); }
                catch (AbandonedMutexException) { locked = true; }
                if (!locked) throw new IOException("Cửa sổ khác đang lưu cài đặt.");
                try
                {
                    Directory.CreateDirectory(Home);
                    // Fail closed, even if OneDrive or Explorer holds a shortcut open.
                    Write(Marker, System.Text.Encoding.ASCII.GetBytes("off"));
                    var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                    if (!enable)
                    {
                        Exception failure = null;
                        for(int i=0; i<links.Length; i++)
                        {
                            try { Revert(shell, i); } catch (Exception ex) { failure = ex; }
                        }
                        if (failure != null) throw new IOException("Đã tắt cập nhật. Một lối tắt chưa được khôi phục.", failure);
                        return;
                    }
                    if (!File.Exists(Player) || !File.Exists(Tool))
                        throw new IOException("Không tìm thấy Spotify hoặc công cụ cập nhật.");
                    var changed = new List<int>();
                    try
                    {
                        int usable = 0;
                        for (int i=0; i<links.Length; i++)
                        {
                            if (Matches(shell,links[i],Player,""))
                            {
                                Redirect(shell,i);
                                changed.Add(i);
                            }
                            if (Matches(shell,links[i],Tool,LaunchArgument) && Matches(shell,Backup(i),Player,"")) usable++;
                        }
                        if (usable == 0) throw new IOException("Không tìm thấy lối tắt Spotify chuẩn trên Desktop hoặc Start.");
                        Write(Marker, System.Text.Encoding.ASCII.GetBytes("on"));
                    }
                    catch
                    {
                        foreach (int i in changed) { try { Revert(shell,i); } catch { } }
                        throw;
                    }
                }
                finally { gate.ReleaseMutex(); }
            }
        }
    }

    internal static class Launcher
    {
        internal static bool PlayerRunning()
        {
            var group = Process.GetProcessesByName("Spotify");
            foreach (var p in group) p.Dispose();
            return group.Length != 0;
        }
        internal static void Open(string executable)
        {
            using (Process p = Process.Start(new ProcessStartInfo {
                FileName = executable, WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false
            })) { }
        }
        internal static void Launch(LaunchSettings settings, Func<Outcome> update, Func<bool> playing, Action<string> open)
        {
            using (var gate = new Mutex(false, @"Local\SpicetifyUpdateButton.SpotifyLaunch"))
            {
                bool locked;
                try { locked = gate.WaitOne(0); }
                catch (AbandonedMutexException) { locked = true; }
                if (!locked) return;
                try
                {
                    if (!settings.Enabled) { open(settings.Player); return; }
                    bool wasRunning = playing();
                    try
                    {
                        if (settings.Enabled) settings.Record(update());
                    }
                    catch (Exception) { settings.Record(new Outcome("Không thể cập nhật.", "", false)); }
                    // A real CLI upgrade can start the client itself. If it was
                    // already running, forward the user's request to show Spotify.
                    if (wasRunning || !playing()) open(settings.Player);
                }
                finally { gate.ReleaseMutex(); }
            }
        }
    }
}
