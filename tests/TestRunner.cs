using System;
using System.Linq;
using System.Reflection;

namespace OrderPrintClient.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    /// <summary>內建編譯器沒有測試框架，用最小的執行器：每個 [Test] 靜態方法是一個測試。</summary>
    public static class TestRunner
    {
        public static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            var tests = Assembly.GetExecutingAssembly().GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(method => method.IsDefined(typeof(TestAttribute), false)).ToArray();
            int failed = tests.Count(test => !Passes(test));
            Console.WriteLine("{0} 個測試，{1} 個失敗", tests.Length, failed);
            return failed == 0 && tests.Length > 0 ? 0 : 1;
        }

        private static bool Passes(MethodInfo test)
        {
            try
            {
                test.Invoke(null, null);
                return true;
            }
            catch (TargetInvocationException error)
            {
                Console.WriteLine("失敗 {0}.{1}\n  {2}", test.DeclaringType.Name, test.Name, error.InnerException);
                return false;
            }
        }
    }

    public static class Check
    {
        public static void Equal<T>(T expected, T actual)
        {
            if (!object.Equals(expected, actual))
                throw new InvalidOperationException(string.Format("預期 <{0}>，實際 <{1}>", expected, actual));
        }

        public static void Contains(string part, string text)
        {
            if (text == null || !text.Contains(part))
                throw new InvalidOperationException(string.Format("<{0}> 裡沒有 <{1}>", text, part));
        }

        public static string Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T error) { return error.Message; }
            throw new InvalidOperationException("應該要有 " + typeof(T).Name);
        }
    }
}
