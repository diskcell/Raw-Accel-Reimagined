using System;
using System.Runtime.InteropServices;
using RawAccelModern;

namespace RawAccelReimagined.Tests
{
    internal static class WindowsCommandLineTests
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        internal static void Run()
        {
            Test.Run("QuoteArgument wraps plain values in double quotes", delegate
            {
                Check.Equal("\"abc\"", WindowsCommandLine.QuoteArgument("abc"), "plain");
                Check.Equal("\"\"", WindowsCommandLine.QuoteArgument(""), "empty");
                Check.Equal("\"\"", WindowsCommandLine.QuoteArgument(null), "null");
                Check.Equal("\"C:\\Program Files\\Raw Accel\"", WindowsCommandLine.QuoteArgument("C:\\Program Files\\Raw Accel"), "path with spaces");
            });

            Test.Run("QuoteArgument doubles trailing backslashes before the closing quote", delegate
            {
                Check.Equal("\"C:\\Program Files\\Raw Accel\\\\\"", WindowsCommandLine.QuoteArgument("C:\\Program Files\\Raw Accel\\"), "one trailing backslash");
                Check.Equal("\"C:\\dir\\\\\"", WindowsCommandLine.QuoteArgument("C:\\dir\\"), "trailing backslash after text");
                Check.Equal("\"C:\\dir\\\\\\\\\"", WindowsCommandLine.QuoteArgument("C:\\dir\\\\"), "two trailing backslashes");
            });

            Test.Run("QuoteArgument escapes embedded quotes with backslashes", delegate
            {
                Check.Equal("\"a\\\"b\"", WindowsCommandLine.QuoteArgument("a\"b"), "embedded quote");
                Check.Equal("\"a\\\\\\\"b\"", WindowsCommandLine.QuoteArgument("a\\\"b"), "backslash before quote");
                Check.Equal("\"\\\"\"", WindowsCommandLine.QuoteArgument("\""), "only a quote");
            });

            Test.Run("QuoteArgument output round-trips through CommandLineToArgvW", delegate
            {
                string[] values =
                {
                    "",
                    "plain",
                    "with space",
                    "two  spaces",
                    "ends with space ",
                    " leading space",
                    "C:\\Program Files\\Raw Accel\\",
                    "a\"b",
                    "a\\\"b",
                    "\"quoted\"",
                    "\\\\server\\share\\dir\\",
                    "--version \"1.8.5\"",
                    "tab\there",
                    "trailing-backslash-and-quote\\\"",
                    "acao ção 日本語",
                    "settings.json"
                };
                for (int i = 0; i < values.Length; i++)
                {
                    string commandLine = "app.exe " + WindowsCommandLine.QuoteArgument(values[i]);
                    string[] parsed = ParseCommandLine(commandLine);
                    Check.Equal(values[i], parsed.Length > 1 ? parsed[1] : null, "round-trip of <" + values[i] + "> via <" + commandLine + ">");
                }
            });
        }

        private static string[] ParseCommandLine(string commandLine)
        {
            int count;
            IntPtr argv = CommandLineToArgvW(commandLine, out count);
            if (argv == IntPtr.Zero) throw new Exception("CommandLineToArgvW failed with Win32 error " + Marshal.GetLastWin32Error());
            try
            {
                string[] result = new string[count];
                for (int i = 0; i < count; i++)
                {
                    IntPtr value = Marshal.ReadIntPtr(argv, i * IntPtr.Size);
                    result[i] = Marshal.PtrToStringUni(value);
                }
                return result;
            }
            finally
            {
                LocalFree(argv);
            }
        }
    }
}
