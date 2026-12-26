using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OrderPrintClient
{
    internal sealed class MainForm : Form
    {
        private const int MaxHistory = 100;
        private const int CloseWaitMs = 5000;
        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "order-print-client");
        private static readonly string SettingsPath = Path.Combine(Folder, "settings.json");
        private static readonly string JournalPath = Path.Combine(Folder, "jobs.json");

        private readonly TextBox address = new TextBox { AccessibleName = "伺服器網址", Dock = DockStyle.Fill };
        private readonly TextBox key = new TextBox { AccessibleName = "金鑰", Dock = DockStyle.Fill, UseSystemPasswordChar = true };
        private readonly ComboBox printer = new ComboBox { AccessibleName = "印表機", Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly Button toggle = new Button { Text = "開始", AutoSize = true, Padding = new Padding(16, 4, 16, 4) };
        private readonly Button testPrinter = new Button { Text = "只測這台印表機", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        private readonly Label status = new Label { AccessibleName = "狀態", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 8, 0, 8) };
        private readonly ListBox history = new ListBox { AccessibleName = "紀錄", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };
        private PrintLoop loop;

        public MainForm()
        {
            Text = "POS 出單程式";
            Font = new Font("Microsoft JhengHei UI", 10F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            ClientSize = new Size(560, 420);
            MinimumSize = new Size(480, 380);
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(BuildLayout());
            toggle.Click += (sender, args) => { if (loop == null) StartLoop(); else StopLoop(); };
            testPrinter.Click += (sender, args) => TestPrinter();
            printer.DropDown += (sender, args) => LoadPrinters(SelectedPrinter);
            LoadSettings();
        }

        private string SelectedPrinter { get { return printer.SelectedItem as string ?? ""; } }

        private Control BuildLayout()
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            AddRow(table, "伺服器網址", address);
            AddRow(table, "金鑰", key);
            AddRow(table, "印表機", printer);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            buttons.Controls.AddRange(new Control[] { toggle, testPrinter });
            AddRow(table, "", buttons);
            AddWide(table, status, new RowStyle(SizeType.AutoSize));
            AddWide(table, history, new RowStyle(SizeType.Percent, 100F));
            return table;
        }

        private static void AddRow(TableLayoutPanel table, string caption, Control control)
        {
            int row = table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            table.Controls.Add(control, 1, row);
        }

        private static void AddWide(TableLayoutPanel table, Control control, RowStyle style)
        {
            int row = table.RowStyles.Add(style);
            table.Controls.Add(control, 0, row);
            table.SetColumnSpan(control, 2);
        }

        private void LoadSettings()
        {
            var settings = ClientSettings.Load(SettingsPath);
            address.Text = settings.Address;
            key.Text = settings.Key;
            ShowStatus("輸入網址與金鑰、選好印表機後按「開始」。", false);
            if (settings.Notice != "") ShowStatus(settings.Notice, true);
            LoadPrinters(settings.Printer);
        }

        private void LoadPrinters(string selected)
        {
            try
            {
                var names = PrinterSettings.InstalledPrinters.Cast<string>().OrderBy(name => name).ToArray();
                printer.Items.Clear();
                printer.Items.AddRange(names);
                printer.SelectedItem = selected; // 不在清單裡時維持沒有選
                if (selected != "" && !names.Contains(selected)) ShowStatus("找不到之前選的印表機「" + selected + "」，請重新選擇。", true);
            }
            catch (Win32Exception error)
            {
                ShowStatus("讀不到印表機清單，請確認 Windows 的列印服務已啟動：" + error.Message, true);
            }
        }

        private void StartLoop()
        {
            try
            {
                var uri = ServerAddress.Parse(address.Text);
                string accessKey = AccessKey.Parse(key.Text);
                if (SelectedPrinter == "") throw new FormatException("請選擇印表機。");
                new ClientSettings(uri.ToString(), accessKey, SelectedPrinter).Save(SettingsPath);
                address.Text = uri.ToString();
                var journal = JobJournal.Open(JournalPath);
                if (journal.Notice != "") ShowStatus(journal.Notice, true);
                var worker = new PrintWorker(new HttpPrintServer(uri, accessKey), new RawPrinter(SelectedPrinter), journal);
                loop = new PrintLoop(worker, PrintLoop.DefaultIntervalMs, result => OnUi(() => ShowStep(result)), () => OnUi(LoopStopped));
            }
            catch (FormatException error) { ShowStatus(error.Message, true); return; }
            catch (NotSupportedException)
            {
                ShowStatus("這台電腦的 .NET Framework 太舊，不支援 TLS 1.2，請安裝 4.5 以上的版本。", true);
                return;
            }
            catch (Exception error)
            {
                if (!SafeFile.IsFileError(error)) throw;
                ShowStatus("無法讀寫設定或列印紀錄：" + error.Message, true);
                return;
            }
            SetRunning(true);
            toggle.Text = "停止";
            ShowStatus("連線中…", false);
            loop.Start();
        }

        private void StopLoop()
        {
            // 等背景真的結束才能再按開始，否則兩邊同時取工作會重印
            toggle.Enabled = false;
            ShowStatus("停止中…", false);
            loop.Stop();
        }

        private void LoopStopped()
        {
            loop = null;
            SetRunning(false);
            toggle.Text = "開始";
            toggle.Enabled = true;
            ShowStatus("已停止，不會列印新的工作。", false);
        }

        private void SetRunning(bool running)
        {
            address.ReadOnly = key.ReadOnly = running;
            printer.Enabled = testPrinter.Enabled = !running;
        }

        private void TestPrinter()
        {
            if (SelectedPrinter == "") { ShowStatus("請選擇印表機。", true); return; }
            try
            {
                new RawPrinter(SelectedPrinter).Print(TestPage.Build(DateTime.Now));
                ShowStatus("測試已送進列印佇列。沒有出紙時，請檢查出單機的電源、紙張與連接埠。", false);
            }
            catch (PrinterException error) { ShowStatus(error.Message, true); }
        }

        private void ShowStep(StepResult result)
        {
            bool stopping = !toggle.Enabled;
            // 停止前最後一張的結果還是要看得到；其他訊息會蓋掉「停止中…」，不顯示
            if (stopping && (result.Status == StepStatus.Waiting || result.Status == StepStatus.Problem)) return;
            ShowStatus(result.Message, result.Status == StepStatus.PrintFailed || result.Status == StepStatus.Problem, result.Status == StepStatus.Printed);
        }

        /// <summary>更新狀態；和上一則不同（或 always）時也留在紀錄裡，才看得到之前發生過什麼。</summary>
        private void ShowStatus(string message, bool failed, bool always = false)
        {
            bool changed = status.Text != message;
            status.Text = message;
            status.ForeColor = failed ? Color.Firebrick : SystemColors.ControlText;
            if (!changed && !always) return;
            history.Items.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + message);
            if (history.Items.Count > MaxHistory) history.Items.RemoveAt(MaxHistory);
        }

        private void OnUi(Action action)
        {
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { } // 視窗已經關閉，沒有畫面可以更新
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 給正在印的那一張時間做完並記下結果；來不及時下次開啟會回報「無法確定」
            if (loop != null)
            {
                loop.Stop();
                loop.WaitForExit(CloseWaitMs);
            }
            base.OnFormClosing(e);
        }
    }
}
