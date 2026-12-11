using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace FontSwap
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    static class Adb
    {
        public static string Exe = "";
        public static string Run(string args, int ms = 25000)
        {
            try
            {
                var psi = new ProcessStartInfo(Exe, args)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(ms)) { try { p.Kill(); } catch { } }
                    return (o + "\n" + e).Trim();
                }
            }
            catch (Exception ex) { return "ADB错误: " + ex.Message; }
        }
    }

    public class MainForm : Form
    {
        ComboBox cmbDev; Label lblRoot, lblAdb, lblPreview, lblScale;
        Button btnRefresh, btnDlAdb, btnRoot, btnPick, btnBackup, btnReplace, btnRestore, btnReboot, btnScale;
        CheckedListBox lstSlots; TextBox txtLog, txtFont; TrackBar trkScale;
        string serial = "", sudoMode = "", fontPath = "";
        string backupDir;
        PrivateFontCollection pfc = new PrivateFontCollection();

        public MainForm()
        {
            Text = "换字助手 · ADB 字体替换";
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(245, 247, 250);
            Size = new Size(900, 720);
            StartPosition = FormStartPosition.CenterScreen;
            backupDir = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FontSwap"), "backup");

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12, 10, 12, 4) };
            var r1 = new FlowLayoutPanel { AutoSize = true };
            lblAdb = new Label { Text = "ADB: 未就绪", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(4, 10, 12, 0) };
            btnDlAdb = Btn("下载/检测ADB", (s, e) => EnsureAdb(true), 130);
            cmbDev = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
            btnRefresh = Btn("刷新设备", (s, e) => RefreshDevices(), 100);
            btnRoot = Btn("检测Root", (s, e) => CheckRoot(), 100);
            lblRoot = new Label { Text = "Root: 未检测", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(8, 10, 4, 0) };
            r1.Controls.AddRange(new Control[] { lblAdb, btnDlAdb, cmbDev, btnRefresh, btnRoot, lblRoot });
            var r2 = new FlowLayoutPanel { AutoSize = true };
            txtFont = new TextBox { Width = 380, Margin = new Padding(4), PlaceholderText = "" };
            btnPick = Btn("选择字体文件(.ttf/.otf)", (s, e) => PickFont(), 190);
            lblPreview = new Label { Text = "字体预览 AaBbCc 中文测试", AutoSize = true, Margin = new Padding(10, 8, 4, 0), ForeColor = Color.FromArgb(40, 50, 70) };
            r2.Controls.AddRange(new Control[] { txtFont, btnPick, lblPreview });
            top.Controls.Add(r1); top.Controls.Add(r2);

            lstSlots = new CheckedListBox { Dock = DockStyle.Fill, BackColor = Color.White, BorderStyle = BorderStyle.None, Margin = new Padding(12), CheckOnClick = true };
            lstSlots.Items.Add("(先刷新设备并检测Root，再加载字槽)");

            var mid = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12, 4, 12, 8) };
            var r3 = new FlowLayoutPanel { AutoSize = true };
            btnBackup = Btn("① 仅备份原字体", (s, e) => DoBackup(), 150);
            btnReplace = Btn("② 备份并替换", (s, e) => DoReplace(), 150);
            btnRestore = Btn("③ 恢复备份", (s, e) => DoRestore(), 130);
            btnReboot = Btn("④ 重启设备生效", (s, e) => RunRoot("reboot"), 150);
            r3.Controls.AddRange(new Control[] { btnBackup, btnReplace, btnRestore, btnReboot });
            var r4 = new FlowLayoutPanel { AutoSize = true };
            lblScale = new Label { Text = "全局字号(免root): 1.0x", AutoSize = true, Margin = new Padding(4, 8, 8, 0) };
            trkScale = new TrackBar { Minimum = 70, Maximum = 200, Value = 100, Width = 260, TickFrequency = 10, Margin = new Padding(4) };
            trkScale.Scroll += (s, e) => lblScale.Text = "全局字号(免root): " + (trkScale.Value / 100.0).ToString("0.00") + "x";
            btnScale = Btn("应用字号", (s, e) => ApplyScale(), 100);
            r4.Controls.AddRange(new Control[] { lblScale, trkScale, btnScale });
            mid.Controls.Add(r3); mid.Controls.Add(r4);

            txtLog = new TextBox { Dock = DockStyle.Bottom, Height = 150, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(30, 34, 42), ForeColor = Color.FromArgb(200, 210, 225), Font = new Font("Consolas", 9F), BorderStyle = BorderStyle.None };

            Controls.Add(lstSlots); Controls.Add(mid); Controls.Add(txtLog); Controls.Add(top);
            Shown += (s, e) => EnsureAdb(false);
        }

        static Button Btn(string t, EventHandler c, int w)
        {
            var b = new Button { Text = t, Width = w, Height = 32, FlatStyle = FlatStyle.Flat, Margin = new Padding(4) };
            b.FlatAppearance.BorderColor = Color.FromArgb(200, 208, 220);
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(45, 55, 75);
            b.Click += c;
            return b;
        }

        void Log(string s)
        {
            if (InvokeRequired) { Invoke((Action)(() => Log(s))); return; }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\r\n");
        }

        // ---------- ADB 就绪 ----------
        void EnsureAdb(bool manual)
        {
            string cand = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "platform-tools", "adb.exe");
            if (!File.Exists(cand))
            {
                string[] tries = { @"C:\platform-tools\adb.exe", @"D:\platform-tools\adb.exe" };
                foreach (var t in tries) if (File.Exists(t)) { cand = t; break; }
            }
            if (!File.Exists(cand))
            {
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (var d in path.Split(';'))
                {
                    string f = Path.Combine(d, "adb.exe");
                    if (File.Exists(f)) { cand = f; break; }
                }
            }
            if (File.Exists(cand)) { Adb.Exe = cand; lblAdb.Text = "ADB: 就绪"; lblAdb.ForeColor = Color.FromArgb(34, 160, 107); Log("ADB: " + cand); RefreshDevices(); return; }
            lblAdb.Text = "ADB: 缺失";
            if (!manual) { Log("未找到adb.exe，可点[下载/检测ADB]自动下载platform-tools。"); return; }
            DownloadAdb();
        }

        void DownloadAdb()
        {
            Log("开始下载 platform-tools（约15MB）…");
            try
            {
                string zip = Path.Combine(Path.GetTempPath(), "platform-tools.zip");
                using (var wc = new WebClient()) wc.DownloadFile("https://dl.google.com/android/repository/platform-tools-latest-windows.zip", zip);
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "platform-tools");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                ZipFile.ExtractToDirectory(zip, AppDomain.CurrentDomain.BaseDirectory);
                Adb.Exe = Path.Combine(dir, "adb.exe");
                lblAdb.Text = "ADB: 就绪"; lblAdb.ForeColor = Color.FromArgb(34, 160, 107);
                Log("ADB 下载并解压完成。");
                RefreshDevices();
            }
            catch (Exception ex) { Log("下载失败: " + ex.Message + "（可手动下载platform-tools解压后把adb.exe路径告诉我）"); }
        }

        // ---------- 设备 / Root ----------
        void RefreshDevices()
        {
            if (Adb.Exe == "") { Log("ADB未就绪"); return; }
            string raw = Adb.Run("devices");
            cmbDev.Items.Clear();
            foreach (var line in raw.Split('\n'))
            {
                var t = line.Trim();
                if (t == "" || t.StartsWith("List") || t.StartsWith("*")) continue;
                var parts = t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && parts[1] == "device") cmbDev.Items.Add(parts[0]);
            }
            if (cmbDev.Items.Count == 0) { Log("未检测到已授权设备。请：手机开启[开发者选项-USB调试]，插线后在手机上点[允许USB调试]。"); return; }
            cmbDev.SelectedIndex = 0;
            Log("检测到设备: " + string.Join(", ", cmbDev.Items.Cast<object>().Select(x => x.ToString())));
            LoadSlots();
        }

        void CheckRoot()
        {
            if (cmbDev.SelectedItem == null) { Log("先选择设备"); return; }
            serial = cmbDev.SelectedItem.ToString();
            string id = Adb.Run("-s " + serial + " shell id");
            if (id.Contains("uid=0")) { sudoMode = "root"; }
            else
            {
                string su = Adb.Run("-s " + serial + " shell su -c id");
                if (su.Contains("uid=0")) sudoMode = "su";
                else sudoMode = "";
            }
            if (sudoMode == "")
            {
                lblRoot.Text = "Root: 无（系统字体不可改）";
                lblRoot.ForeColor = Color.FromArgb(229, 72, 77);
                Log("未root：/system只读且受校验保护，无法替换系统字体。仅可用[全局字号]。");
            }
            else
            {
                lblRoot.Text = "Root: 有(" + sudoMode + ")";
                lblRoot.ForeColor = Color.FromArgb(34, 160, 107);
                Log("Root可用(" + sudoMode + ")，可替换系统字体。");
                LoadSlots();
            }
        }

        string RunRoot(string cmd)
        {
            if (sudoMode == "su") return Adb.Run("-s " + serial + " shell su -c \"" + cmd.Replace("\"", "\\\"") + "\"");
            return Adb.Run("-s " + serial + " shell " + cmd);
        }

        // ---------- 字槽 ----------
        void LoadSlots()
        {
            if (cmbDev.SelectedItem == null) return;
            serial = cmbDev.SelectedItem.ToString();
            string ls = Adb.Run("-s " + serial + " shell ls /system/fonts");
            lstSlots.Items.Clear();
            var names = ls.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.EndsWith(".ttf", true, null) || x.EndsWith(".otf", true, null) || x.EndsWith(".ttc", true, null)).ToList();
            if (names.Count == 0) { lstSlots.Items.Add("(读取字槽失败，请先检测Root)"); return; }
            foreach (var n in names)
            {
                bool def = n.IndexOf("Roboto", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           n.IndexOf("DroidSansFallback", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           n.IndexOf("NotoSansCJK", StringComparison.OrdinalIgnoreCase) >= 0;
                lstSlots.Items.Add(n, def);
            }
            Log("已加载 " + names.Count + " 个字槽，默认勾选 Roboto/中文 相关。");
        }

        void PickFont()
        {
            using (var d = new OpenFileDialog { Filter = "字体文件|*.ttf;*.otf|所有文件|*.*" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                fontPath = d.FileName; txtFont.Text = fontPath;
                try
                {
                    pfc = new PrivateFontCollection();
                    pfc.AddFontFile(fontPath);
                    lblPreview.Font = new Font(pfc.Families[0], 14F);
                    Log("已选字体: " + fontPath);
                }
                catch (Exception ex) { Log("字体加载失败: " + ex.Message); }
            }
        }

        List<string> CheckedSlots()
        {
            var list = new List<string>();
            foreach (var o in lstSlots.CheckedItems) list.Add(o.ToString());
            return list.Where(x => x.EndsWith(".ttf", true, null) || x.EndsWith(".otf", true, null) || x.EndsWith(".ttc", true, null)).ToList();
        }

        // ---------- 备份 / 替换 / 恢复 ----------
        void DoBackup()
        {
            if (!PreCheck()) return;
            var slots = CheckedSlots();
            if (slots.Count == 0) { Log("请勾选要操作的字槽"); return; }
            Directory.CreateDirectory(backupDir);
            foreach (var s in slots)
            {
                string dst = Path.Combine(backupDir, s);
                string r = Adb.Run("-s " + serial + " pull /system/fonts/" + s + " \"" + dst + "\"");
                Log("备份 " + s + " -> " + (File.Exists(dst) ? "成功" : "失败: " + r));
            }
            Log("备份目录: " + backupDir);
        }

        void DoReplace()
        {
            if (!PreCheck()) return;
            if (sudoMode == "") { MessageBox.Show("未root，无法替换系统字体。\n量产机/system只读且受Verified Boot保护。\n如已root请先点[检测Root]。", "权限不足", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            if (fontPath == "" || !File.Exists(fontPath)) { MessageBox.Show("请先选择字体文件"); return; }
            var slots = CheckedSlots();
            if (slots.Count == 0) { Log("请勾选要替换的字槽"); return; }
            DoBackup();
            RunRoot("mount -o rw,remount /system 2>/dev/null; mount -o rw,remount / 2>/dev/null");
            string tmp = "/sdcard/fontswap_tmp.ttf";
            Adb.Run("-s " + serial + " push \"" + fontPath + "\" " + tmp);
            foreach (var s in slots)
            {
                string cp = "cp " + tmp + " /system/fonts/" + s + " && chmod 644 /system/fonts/" + s + " && chown root:root /system/fonts/" + s;
                string r = RunRoot(cp);
                Log("替换 " + s + ": " + (r == "" ? "成功" : r));
            }
            RunRoot("rm " + tmp);
            Log("替换完成，点[④ 重启设备生效]。");
        }

        void DoRestore()
        {
            if (!PreCheck()) return;
            if (sudoMode == "") { MessageBox.Show("未root，无法恢复。", "权限不足"); return; }
            if (!Directory.Exists(backupDir)) { Log("无备份目录: " + backupDir); return; }
            RunRoot("mount -o rw,remount /system 2>/dev/null; mount -o rw,remount / 2>/dev/null");
            foreach (var f in Directory.GetFiles(backupDir))
            {
                string name = Path.GetFileName(f);
                string tmp = "/sdcard/fontswap_restore_" + name;
                Adb.Run("-s " + serial + " push \"" + f + "\" " + tmp);
                string r = RunRoot("cp " + tmp + " /system/fonts/" + name + " && chmod 644 /system/fonts/" + name + " && chown root:root /system/fonts/" + name + " && rm " + tmp);
                Log("恢复 " + name + ": " + (r == "" ? "成功" : r));
            }
            Log("恢复完成，重启生效。");
        }

        bool PreCheck()
        {
            if (Adb.Exe == "") { EnsureAdb(true); if (Adb.Exe == "") return false; }
            if (cmbDev.SelectedItem == null) { RefreshDevices(); if (cmbDev.SelectedItem == null) { MessageBox.Show("未检测到设备。请开USB调试并授权。"); return false; } }
            serial = cmbDev.SelectedItem.ToString();
            if (sudoMode == "") CheckRoot();
            return true;
        }

        void ApplyScale()
        {
            if (cmbDev.SelectedItem == null) { MessageBox.Show("先选择设备"); return; }
            serial = cmbDev.SelectedItem.ToString();
            double v = trkScale.Value / 100.0;
            string r = Adb.Run("-s " + serial + " shell settings put system font_scale " + (int)(v * 100));
            Log("已设置全局字号 " + v.ToString("0.00") + "x（免root，立即生效）。" + (r == "" ? "" : r));
        }
    }
}
