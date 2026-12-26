using System;
using System.Runtime.InteropServices;

namespace OrderPrintClient
{
    /// <summary>RawPrinter 用到的列印佇列動作；測試時換成假的。</summary>
    internal interface ISpooler
    {
        bool Open(string queue, out IntPtr handle);
        bool StartDocument(IntPtr handle);
        bool StartPage(IntPtr handle);
        bool Write(IntPtr handle, byte[] data, out int written);
        void EndPage(IntPtr handle);
        void EndDocument(IntPtr handle);
        /// <summary>作廢還沒結束的文件，不印出來。</summary>
        void Abort(IntPtr handle);
        void Close(IntPtr handle);
    }

    internal sealed class WindowsSpooler : ISpooler
    {
        private const string DocumentName = "order-print-client";

        public bool Open(string queue, out IntPtr handle) { return OpenPrinter(queue, out handle, IntPtr.Zero); }
        public bool StartDocument(IntPtr handle) { return StartDocPrinter(handle, 1, new DocInfo { Name = DocumentName, DataType = "RAW" }) != 0; }
        public bool StartPage(IntPtr handle) { return StartPagePrinter(handle); }
        public bool Write(IntPtr handle, byte[] data, out int written) { return WritePrinter(handle, data, data.Length, out written); }
        public void EndPage(IntPtr handle) { EndPagePrinter(handle); }
        public void EndDocument(IntPtr handle) { EndDocPrinter(handle); }
        public void Abort(IntPtr handle) { AbortPrinter(handle); }
        public void Close(IntPtr handle) { ClosePrinter(handle); }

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
        private static extern bool AbortPrinter(IntPtr handle);
        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr handle);
    }
}
