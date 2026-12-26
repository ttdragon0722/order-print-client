using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OrderPrintClient
{
    /// <summary>不經過伺服器的測試單，只用 ASCII，不受出單機的中文編碼影響。</summary>
    internal static class TestPage
    {
        private static readonly byte[] Initialize = { 0x1B, 0x40 };
        private static readonly byte[] FeedAndCut = { 0x1D, 0x56, 0x42, 0x00 };

        public static byte[] Build(DateTime now)
        {
            string text = "order-print-client\nPrinter test OK\n" + now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\n";
            return Initialize.Concat(Encoding.ASCII.GetBytes(text)).Concat(FeedAndCut).ToArray();
        }
    }
}
