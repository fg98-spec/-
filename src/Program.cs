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
        internal ComboBox cmbDev;
        Label lblRoot, lblAdb, lblPreview, lblScale;
        Button btnRefresh, btnDlAdb, btnRoot, btnPick, btnBackup, btnReplace, btnRestore, btnReboot, btnScale, btnAdv;
        CheckedListBox lstSlots; TextBox txtLog, txtFont; TrackBar trkScale;
        internal string serial = "", sudoMode = "", fontPath = "";
        internal string backupDir;
        PrivateFontCollection pfc = new PrivateFontCollection();

        public MainForm()
        {
            Text = "换字助手 · ADB 字体替换";
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(245, 247, 250);
            Size = new Size(960, 760);
            StartPosition = FormStartPosition.CenterScreen;
            backupDir = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FontSwap"), "backup");

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12, 10, 12, 4) };
            var r1 = new FlowLayoutPanel { AutoSize = true };
            lblAdb = new Label { Text = "ADB: 未就绪", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(4, 10, 12, 0) };
            btnDlAdb = Btn("下载/检测ADB", (s, e) => EnsureAdb(true), 130);
            cmbDev = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
            btnRefresh = Btn("刷新设备", (s, e) => RefreshDevices(), 100);
            btnRoot = Btn("检测Root", (s, e) => CheckRoot(), 100);
            btnAdv = Btn("进阶方案", (s, e) => OpenAdvanced(), 100);
            lblRoot = new Label { Text = "Root: 未检测", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(8, 10, 4, 0) };
            r1.Controls.AddRange(new Control[] { lblAdb, btnDlAdb, cmbDev, btnRefresh, btnRoot, btnAdv, lblRoot });
            var r2 = new FlowLayoutPanel { AutoSize = true };
            txtFont = new TextBox { Width = 380, Margin = new Padding(4) };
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

        internal void Log(string s)
        {
            if (InvokeRequired) { Invoke((Action)(() => Log(s))); return; }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + s + "\r\n");
        }

        void OpenAdvanced()
        {
            if (cmbDev.SelectedItem == null) RefreshDevices();
            if (cmbDev.SelectedItem == null) { MessageBox.Show("未检测到设备。请开USB调试并授权。"); return; }
            serial = cmbDev.SelectedItem.ToString();
            if (sudoMode == "") CheckRoot();
            var f = new AdvancedForm(this);
            f.Show(this);
        }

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
            catch (Exception ex) { Log("下载失败: " + ex.Message); }
        }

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
            if (cmbDev.Items.Count == 0) { Log("未检测到已授权设备。请开[USB调试]并在手机上点[允许]。"); return; }
            cmbDev.SelectedIndex = 0;
            Log("检测到设备: " + string.Join(", ", cmbDev.Items.Cast<object>().Select(x => x.ToString())));
            LoadSlots();
        }

        internal void CheckRoot()
        {
            if (cmbDev.SelectedItem == null) { Log("先选择设备"); return; }
            serial = cmbDev.SelectedItem.ToString();
            string id = Adb.Run("-s " + serial + " shell id");
            if (id.Contains("uid=0")) sudoMode = "root";
            else
            {
                string su = Adb.Run("-s " + serial + " shell su -c id");
                sudoMode = su.Contains("uid=0") ? "su" : "";
            }
            if (sudoMode == "")
            {
                lblRoot.Text = "Root: 无（系统字体不可改）";
                lblRoot.ForeColor = Color.FromArgb(229, 72, 77);
                Log("未root：/system只读受校验保护。可用[进阶方案]里的免root实验项或[全局字号]。");
            }
            else
            {
                lblRoot.Text = "Root: 有(" + sudoMode + ")";
                lblRoot.ForeColor = Color.FromArgb(34, 160, 107);
                Log("Root可用(" + sudoMode + ")。推荐[进阶方案-Magisk模块/bind-mount]。");
                LoadSlots();
            }
        }

        internal string RunRoot(string cmd)
        {
            if (sudoMode == "su") return Adb.Run("-s " + serial + " shell su -c \"" + cmd.Replace("\"", "\\\"") + "\"");
            return Adb.Run("-s " + serial + " shell " + cmd);
        }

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
            Log("已加载 " + names.Count + " 个字槽。");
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

        internal List<string> CheckedSlots()
        {
            var list = new List<string>();
            foreach (var o in lstSlots.CheckedItems) list.Add(o.ToString());
            return list.Where(x => x.EndsWith(".ttf", true, null) || x.EndsWith(".otf", true, null) || x.EndsWith(".ttc", true, null)).ToList();
        }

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
            if (sudoMode == "") { MessageBox.Show("未root，无法直刷/system。\n请用[进阶方案]的Magisk模块(需root)或免root实验项。", "权限不足", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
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
            if (cmbDev.SelectedItem == null) { RefreshDevices(); if (cmbDev.SelectedItem == null) { MessageBox.Show("未检测到设备。"); return false; } }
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
            Log("已设置全局字号 " + v.ToString("0.00") + "x（免root立即生效）。" + (r == "" ? "" : r));
        }
    }

    // ================= 进阶方案 =================
    public class AdvancedForm : Form
    {
        MainForm o;
        TextBox txtInfo;
        NumericUpDown numDensity;
        string Serial { get { return o.cmbDev.SelectedItem != null ? o.cmbDev.SelectedItem.ToString() : ""; } }

        public AdvancedForm(MainForm owner)
        {
            o = owner;
            Text = "进阶方案 · " + Serial;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(245, 247, 250);
            Size = new Size(760, 700);
            StartPosition = FormStartPosition.CenterParent;

            var page = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(12) };

            txtInfo = new TextBox { Width = 700, Height = 130, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(4) };
            page.Controls.Add(Group("设备 / OEM 识别", txtInfo));

            var g1 = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Width = 700 };
            g1.Controls.Add(Row(
                Btn("推送字体到 /sdcard/Fonts/", (s, e) => PushPublic(), 220),
                Btn("生成MIUI字体包(.mtz)+推送+拉起主题", (s, e) => MiuiMtz(), 300)));
            var rd = new FlowLayoutPanel { AutoSize = true };
            rd.Controls.Add(new Label { Text = "显示密度dpi:", AutoSize = true, Margin = new Padding(4, 10, 4, 0) });
            numDensity = new NumericUpDown { Minimum = 120, Maximum = 640, Value = 440, Width = 80, Margin = new Padding(4) };
            rd.Controls.Add(numDensity);
            rd.Controls.Add(Btn("应用密度", (s, e) => SetDensity(false), 100));
            rd.Controls.Add(Btn("重置密度", (s, e) => SetDensity(true), 100));
            g1.Controls.Add(rd);
            g1.Controls.Add(new Label { Text = "免root说明: 推送公共目录供阅读类App导入; MIUI/三星/OPPO主题引擎换字依版本/地区, 实验性不保证成功。", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(4) });
            page.Controls.Add(Group("免root 进阶（实验性）", g1));

            var g2 = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Width = 700 };
            g2.Controls.Add(Row(
                Btn("生成Magisk模块并推送(系统less)", (s, e) => MagiskModule(), 260),
                Btn("bind-mount 即时替换(可逆)", (s, e) => BindMount(true), 240)));
            g2.Controls.Add(Row(Btn("解除 bind-mount", (s, e) => BindMount(false), 160)));
            g2.Controls.Add(new Label { Text = "Root进阶: Magisk模块不写/system、可卸载还原; bind-mount重启自动失效。均需root。", AutoSize = true, ForeColor = Color.FromArgb(120, 130, 145), Margin = new Padding(4) });
            page.Controls.Add(Group("Root 进阶（可靠）", g2));

            Controls.Add(page);
            Load += (s, e) => ReadInfo();
        }

        static Button Btn(string t, EventHandler c, int w)
        {
            var b = new Button { Text = t, Width = w, Height = 32, FlatStyle = FlatStyle.Flat, Margin = new Padding(4), BackColor = Color.White, ForeColor = Color.FromArgb(45, 55, 75) };
            b.FlatAppearance.BorderColor = Color.FromArgb(200, 208, 220);
            b.Click += c;
            return b;
        }
        static FlowLayoutPanel Row(params Control[] cs) { var f = new FlowLayoutPanel { AutoSize = true, Width = 700 }; f.Controls.AddRange(cs); return f; }
        static GroupBox Group(string t, Control inner)
        {
            var g = new GroupBox { Text = t, AutoSize = true, Width = 710, Margin = new Padding(4, 4, 4, 10), Padding = new Padding(8) };
            inner.Dock = DockStyle.Top;
            g.Controls.Add(inner);
            return g;
        }
        void Log(string s) { o.Log(s); }
        string Shell(string c) { return Adb.Run("-s " + Serial + " shell " + c); }
        string Root(string c) { return o.RunRoot(c); }

        void ReadInfo()
        {
            string[] props = { "ro.product.brand", "ro.product.model", "ro.build.version.release", "ro.miui.ui.version.name", "ro.build.version.emui", "ro.build.version.opporom", "ro.build.display.id", "ro.boot.verifiedbootstate", "ro.build.type" };
            var sb = new StringBuilder();
            foreach (var p in props) sb.AppendLine(p + " = " + Shell("getprop " + p));
            sb.AppendLine("root模式 = " + (o.sudoMode == "" ? "无" : o.sudoMode));
            txtInfo.Text = sb.ToString();
        }

        void PushPublic()
        {
            if (o.fontPath == "" || !File.Exists(o.fontPath)) { MessageBox.Show("先在主界面选择字体文件"); return; }
            Shell("mkdir -p /sdcard/Fonts");
            string name = Path.GetFileName(o.fontPath);
            string r = Adb.Run("-s " + Serial + " push \"" + o.fontPath + "\" /sdcard/Fonts/" + name);
            Log("推送公共字体: " + (r == "" ? "成功" : r) + " -> /sdcard/Fonts/" + name);
            MessageBox.Show("已推送到 /sdcard/Fonts/" + name + "\n可在阅读/浏览器等App内导入该字体。");
        }

        void MiuiMtz()
        {
            if (o.fontPath == "" || !File.Exists(o.fontPath)) { MessageBox.Show("先选择字体文件"); return; }
            try
            {
                string mtz = Path.Combine(Path.GetTempPath(), "FontSwap.mtz");
                using (var z = ZipFile.Open(mtz, ZipArchiveMode.Create))
                {
                    AddEntry(z, "description.xml", Encoding.UTF8.GetBytes(
                        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<theme>\n<title>CustomFont</title>\n<designer>FontSwap</designer>\n<author>FontSwap</author>\n<version>1.0</version>\n</theme>\n"));
                    byte[] font = File.ReadAllBytes(o.fontPath);
                    AddEntry(z, "fonts/" + Path.GetFileName(o.fontPath), font);
                    AddEntry(z, Path.GetFileName(o.fontPath), font);
                }
                Shell("mkdir -p /sdcard/MIUI/theme");
                Adb.Run("-s " + Serial + " push \"" + mtz + "\" /sdcard/Download/FontSwap.mtz");
                Adb.Run("-s " + Serial + " push \"" + mtz + "\" /sdcard/MIUI/theme/FontSwap.mtz");
                Shell("am start -n com.android.thememanager/.ThemeResourceTabActivity 2>/dev/null; am start -n com.android.thememanager/.MainActivity 2>/dev/null");
                Log("MIUI字体包已推送(实验性)。若主题应用不识别: 主题→我的→导入/或把地区改为印度/印尼后重试。");
                MessageBox.Show("已推送 FontSwap.mtz 并尝试拉起主题应用。\n实验性: 成功率依MIUI/HyperOS版本与地区。\n若不识别: 主题App→我的→导入字体, 或临时把地区切到印度/印尼。", "MIUI 实验性");
            }
            catch (Exception ex) { Log("MTZ生成失败: " + ex.Message); }
        }

        void SetDensity(bool reset)
        {
            string r = reset ? Shell("wm density reset") : Shell("wm density " + (int)numDensity.Value);
            Log((reset ? "重置" : "设置") + "显示密度: " + (r == "" ? "成功" : r));
        }

        void MagiskModule()
        {
            if (o.sudoMode == "") { MessageBox.Show("Magisk模块需root。"); return; }
            var slots = o.CheckedSlots();
            if (slots.Count == 0) { MessageBox.Show("先在主界面勾选字槽"); return; }
            if (o.fontPath == "" || !File.Exists(o.fontPath)) { MessageBox.Show("先选择字体文件"); return; }
            try
            {
                string zip = Path.Combine(Path.GetTempPath(), "FontSwapMagisk.zip");
                byte[] font = File.ReadAllBytes(o.fontPath);
                using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
                {
                    AddEntry(z, "module.prop", Encoding.UTF8.GetBytes(
                        "id=fontswap_custom\nname=Custom Font (FontSwap)\nversion=v1.0\nversionCode=1\nauthor=FontSwap\ndescription=Replace system fonts systemlessly\n"));
                    foreach (var s in slots) AddEntry(z, "system/fonts/" + s, font);
                }
                string r = Adb.Run("-s " + Serial + " push \"" + zip + "\" /sdcard/Download/FontSwapMagisk.zip");
                Shell("am start -n com.topjohnwu.magisk/.ui.MainActivity 2>/dev/null");
                Log("Magisk模块已推送: " + (r == "" ? "成功" : r));
                MessageBox.Show("已推送 /sdcard/Download/FontSwapMagisk.zip\n打开 Magisk→模块→从存储安装→选该zip→重启。\n卸载模块即还原, 不写/system。", "Magisk 系统less");
            }
            catch (Exception ex) { Log("模块生成失败: " + ex.Message); }
        }

        void BindMount(bool on)
        {
            if (o.sudoMode == "") { MessageBox.Show("bind-mount需root。"); return; }
            var slots = o.CheckedSlots();
            if (slots.Count == 0) { MessageBox.Show("先勾选字槽"); return; }
            if (on)
            {
                if (o.fontPath == "" || !File.Exists(o.fontPath)) { MessageBox.Show("先选择字体文件"); return; }
                Adb.Run("-s " + Serial + " push \"" + o.fontPath + "\" /data/local/tmp/fontswap.ttf");
                Root("chmod 644 /data/local/tmp/fontswap.ttf");
                foreach (var s in slots)
                {
                    string r = Root("mount --bind /data/local/tmp/fontswap.ttf /system/fonts/" + s);
                    Log("bind " + s + ": " + (r == "" ? "成功" : r));
                }
                Log("bind-mount完成(重启自动失效)。可杀SystemUI或重启看效果。");
            }
            else
            {
                foreach (var s in slots)
                {
                    string r = Root("umount /system/fonts/" + s);
                    Log("umount " + s + ": " + (r == "" ? "成功" : r));
                }
            }
        }

        static void AddEntry(ZipArchive z, string name, byte[] data)
        {
            var e = z.CreateEntry(name);
            using (var s = e.Open()) s.Write(data, 0, data.Length);
        }
    }
}
