using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ProgramSelector {
    class ProgramItem {
        public string Name;
        public string Path;
        public string WorkingDir;
    }

    class AppConfig {
        public string Title = "";
        public int Timeout = 0;
        public int DefaultIndex = 0;
        public int ButtonWidth = 260;
        public List<ProgramItem> Programs = new List<ProgramItem>();
    }

    class Program {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        static void Main(string[] args) {
            AppConfig cfg = LoadConfig();
            if (cfg == null || cfg.Programs.Count == 0) return;

            string exeDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
            string baseTitle = string.IsNullOrEmpty(cfg.Title) ? new DirectoryInfo(exeDir).Name : cfg.Title;

            int chosenIndex = ShowSelector(cfg, baseTitle);
            if (chosenIndex < 0 || chosenIndex >= cfg.Programs.Count) return;

            LaunchProgram(cfg.Programs[chosenIndex], exeDir, args);
        }

        static void LaunchProgram(ProgramItem item, string exeDir, string[] args) {
            string target = Path.IsPathRooted(item.Path) ? item.Path : Path.GetFullPath(Path.Combine(exeDir, item.Path));
            string workDir = exeDir;

            if (!string.IsNullOrEmpty(item.WorkingDir)) {
                workDir = Path.IsPathRooted(item.WorkingDir) ? item.WorkingDir : Path.GetFullPath(Path.Combine(exeDir, item.WorkingDir));
            }

            string cmdArgs = (args != null && args.Length > 0) ? string.Join(" ", args) : "";
            ProcessStartInfo psi = new ProcessStartInfo(target, cmdArgs) {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = workDir
            };

            Process p = Process.Start(psi);
            if (p != null) p.WaitForExit();
        }

        static AppConfig LoadConfig() {
            string content = null;
            Assembly asm = Assembly.GetExecutingAssembly();
            foreach (string res in asm.GetManifestResourceNames()) {
                if (res.EndsWith("config.ini")) {
                    using (Stream s = asm.GetManifestResourceStream(res))
                    using (StreamReader r = new StreamReader(s)) {
                        content = r.ReadToEnd();
                    }
                    break;
                }
            }

            if (string.IsNullOrEmpty(content)) return null;

            AppConfig cfg = new AppConfig();
            string defSetting = "";
            string sec = "";
            Dictionary<string, string> workDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            using (StringReader sr = new StringReader(content)) {
                string line;
                while ((line = sr.ReadLine()) != null) {
                    string t = line.Trim();
                    if (string.IsNullOrWhiteSpace(t)) continue;
                    if (t.StartsWith("[") && t.EndsWith("]")) {
                        sec = t.Substring(1, t.Length - 2).Trim().ToLower();
                        continue;
                    }
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1).Trim();

                    if (sec == "settings") {
                        string sk = k.ToLower();
                        if (sk == "title") cfg.Title = v;
                        else if (sk == "timeout") int.TryParse(v, out cfg.Timeout);
                        else if (sk == "default") defSetting = v;
                        else if (sk == "width") { int w; if (int.TryParse(v, out w) && w > 50) cfg.ButtonWidth = w; }
                    } else if (sec == "programs" || sec == "") {
                        cfg.Programs.Add(new ProgramItem { Name = k, Path = v });
                    } else if (sec == "workingdirs") {
                        workDirs[k] = v;
                    }
                }
            }

            for (int i = 0; i < cfg.Programs.Count; i++) {
                string pName = cfg.Programs[i].Name;
                string pIdx = (i + 1).ToString();
                if (workDirs.ContainsKey(pName)) cfg.Programs[i].WorkingDir = workDirs[pName];
                else if (workDirs.ContainsKey(pIdx)) cfg.Programs[i].WorkingDir = workDirs[pIdx];
            }

            int parsedIdx;
            if (int.TryParse(defSetting, out parsedIdx) && parsedIdx >= 1 && parsedIdx <= cfg.Programs.Count) {
                cfg.DefaultIndex = parsedIdx - 1;
            } else if (!string.IsNullOrEmpty(defSetting)) {
                int found = cfg.Programs.FindIndex(p => p.Name.Equals(defSetting, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) cfg.DefaultIndex = found;
            }

            return cfg;
        }

        static int ShowSelector(AppConfig cfg, string baseTitle) {
            int buttonHeight = 42;
            int padding = 12;
            int chosen = -1;

            Form f = new Form();
            f.Text = baseTitle;
            f.ShowIcon = true;
            f.Icon = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            f.ClientSize = new Size(cfg.ButtonWidth + (padding * 2), (padding * 2) + (cfg.Programs.Count * buttonHeight));
            f.StartPosition = FormStartPosition.CenterScreen;
            f.MaximizeBox = false;
            f.MinimizeBox = false;
            f.SizeGripStyle = SizeGripStyle.Hide;
            f.BackColor = Color.FromArgb(0, 0, 0);
            f.KeyPreview = true;

            f.HandleCreated += (s, e) => {
                int style = GetWindowLong(f.Handle, -16);
                style &= ~0x00040000;
                SetWindowLong(f.Handle, -16, style);
            };

            Timer autoTimer = null;
            int remaining = cfg.Timeout;
            bool ready = false;

            Action stopTimer = () => {
                if (autoTimer != null) {
                    autoTimer.Stop();
                    autoTimer.Dispose();
                    autoTimer = null;
                    f.Text = baseTitle;
                }
            };

            Action<int> selectItem = (idx) => {
                stopTimer();
                chosen = idx;
                f.Close();
            };

            f.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0) {
                    stopTimer();
                    chosen = -1;
                    f.Close();
                    return;
                }

                int num = -1;
                if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9) num = e.KeyCode - Keys.D1;
                else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad9) num = e.KeyCode - Keys.NumPad1;

                if (num >= 0 && num < cfg.Programs.Count) {
                    selectItem(num);
                    return;
                }

                if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Tab || e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) {
                    stopTimer();
                }
            };

            Button focusedBtn = null;
            Color defColor = Color.FromArgb(0, 0, 0);
            Color focusColor = Color.FromArgb(56, 56, 56);
            Font fFont = new Font("Segoe UI", 9.75f, FontStyle.Regular);

            for (int i = 0; i < cfg.Programs.Count; i++) {
                Button b = new Button();
                b.Text = cfg.Programs[i].Name;
                b.Font = fFont;
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(12, 0, 0, 0);
                b.Size = new Size(cfg.ButtonWidth, buttonHeight);
                b.Location = new Point(padding, padding + (i * buttonHeight));
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = focusColor;
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(45, 45, 45);
                b.BackColor = defColor;
                b.ForeColor = Color.White;

                int idx = i;
                b.GotFocus += (s, e) => {
                    ((Button)s).BackColor = focusColor;
                    if (ready && idx != cfg.DefaultIndex) stopTimer();
                };
                b.LostFocus += (s, e) => {
                    ((Button)s).BackColor = defColor;
                    if (ready) stopTimer();
                };
                b.MouseEnter += (s, e) => { if (ready) stopTimer(); };
                b.Click += (s, e) => { if (ready) selectItem(idx); };

                f.Controls.Add(b);
                if (i == cfg.DefaultIndex) focusedBtn = b;
            }

            f.Shown += (s, e) => {
                ShowWindow(f.Handle, 5);
                SetForegroundWindow(f.Handle);
                f.TopMost = true;
                f.TopMost = false;

                if (focusedBtn != null) {
                    f.ActiveControl = focusedBtn;
                    focusedBtn.Focus();
                    focusedBtn.BackColor = focusColor;
                }

                Timer delay = new Timer { Interval = 200 };
                delay.Tick += (ds, de) => {
                    delay.Stop();
                    delay.Dispose();
                    ready = true;
                };
                delay.Start();

                if (cfg.Timeout > 0) {
                    f.Text = string.Format("{0} ({1}s)", baseTitle, remaining);
                    autoTimer = new Timer { Interval = 1000 };
                    autoTimer.Tick += (ts, te) => {
                        remaining--;
                        if (remaining <= 0) {
                            selectItem(cfg.DefaultIndex);
                        } else {
                            f.Text = string.Format("{0} ({1}s)", baseTitle, remaining);
                        }
                    };
                    autoTimer.Start();
                }
            };

            f.ShowDialog();
            return chosen;
        }
    }
}
