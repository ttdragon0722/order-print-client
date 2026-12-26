using System;
using System.IO;
using System.Text;

namespace OrderPrintClient
{
    internal static class SafeFile
    {
        /// <summary>先寫暫存檔再換上去，寫到一半斷電時舊檔還在。</summary>
        public static void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }

        public static bool IsFileError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException;
        }
    }
}
