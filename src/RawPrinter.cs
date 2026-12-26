using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace OrderPrintClient
{
    /// <summary>印表機不存在或送出失敗。Message 直接顯示，也會回報給伺服器。</summary>
    public sealed class PrinterException : Exception
    {
        public PrinterException(string message) : base(message) { }
    }

    public interface IRawPrinter
    {
        void Print(byte[] data);
    }

    /// <summary>把資料原樣送進 Windows 列印佇列。不直接開 USB 或 COM，才能和其他軟體共用出單機。</summary>
    public sealed class RawPrinter : IRawPrinter
    {
        private const string DocumentName = "order-print-client";
        private readonly string queue;

        public RawPrinter(string queue) { this.queue = queue; }

        public void Print(byte[] data)
        {
            IntPtr handle;
            if (!OpenPrinter(queue, out handle, IntPtr.Zero)) throw Failure("找不到印表機「" + queue + "」");
            try { WriteDocument(handle, data); }
            finally { ClosePrinter(handle); }
        }

        private static void WriteDocument(IntPtr handle, byte[] data)
        {
            var info = new DocInfo { Name = DocumentName, DataType = "RAW" };
            if (StartDocPrinter(handle, 1, info) == 0) throw Failure("印表機無法開始列印");
            try
            {
                if (!StartPagePrinter(handle)) throw Failure("印表機無法開始列印頁面");
                int written;
                bool ok = WritePrinter(handle, data, data.Length, out written);
                // 先組好錯誤，EndPagePrinter 會蓋掉錯誤碼
                var failure = ok && written == data.Length ? null : Failure("送進列印佇列的資料不完整");
                EndPagePrinter(handle);
                if (failure != null) throw failure;
            }
            finally { EndDocPrinter(handle); }
        }

        private static PrinterException Failure(string message)
        {
            int code = Marshal.GetLastWin32Error();
            return new PrinterException(message + "：" + new Win32Exception(code).Message + "（錯誤碼 " + code + "）");
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private sealed class DocInfo
        {
            public string Name;
            public string OutputFile;
            public string DataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool OpenPrinter(string name, out IntPtr handle, IntPtr defaults);
        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int StartDocPrinter(IntPtr handle, int level, [In] DocInfo info);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr handle);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool WritePrinter(IntPtr handle, byte[] data, int count, out int written);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr handle);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr handle);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr handle);
    }
}
