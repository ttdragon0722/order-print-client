using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("order-print-client")]
[assembly: AssemblyDescription("向點餐伺服器取得單據並用 Windows 印表機列印")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.5")]

namespace OrderPrintClient
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool first;
            // 同時開兩個會搶同一張單，可能重複列印
            using (new Mutex(true, @"Local\order-print-client", out first))
            {
                if (first) Application.Run(new MainForm());
                else MessageBox.Show("POS 出單程式已經開著了。", "POS 出單程式", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
