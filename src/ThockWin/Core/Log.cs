using System;
using System.IO;
using System.Text;

namespace ThockWin.Core
{
    /// <summary>
    /// Simple rotating text log in %APPDATA%\ThockWin\log.txt.
    /// Never throws: every public method swallows all exceptions.
    /// </summary>
    public static class Log
    {
        private static readonly object _lock = new object();
        private const long MaxBytes = 1024 * 1024; // 1 MB

        public static string FilePath
        {
            get { return Path.Combine(Settings.Dir, "log.txt"); }
        }

        private static string OldFilePath
        {
            get { return Path.Combine(Settings.Dir, "log.old.txt"); }
        }

        public static void Info(string message)
        {
            Write("[INFO] " + message);
        }

        public static void Error(string context, Exception ex)
        {
            try
            {
                Write("[ERROR] " + context + ": " + (ex != null ? ex.ToString() : "(null exception)"));
            }
            catch (Exception) { }
        }

        private static void Write(string line)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(Settings.Dir);
                    RotateIfNeeded();
                    string text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + line + Environment.NewLine;
                    File.AppendAllText(FilePath, text, new UTF8Encoding(false));
                }
            }
            catch (Exception) { }
        }

        private static void RotateIfNeeded()
        {
            try
            {
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    if (File.Exists(OldFilePath)) File.Delete(OldFilePath);
                    File.Move(FilePath, OldFilePath);
                }
            }
            catch (Exception) { }
        }

        /// <summary>Returns the last maxLines lines of the log, or "" if the log does not exist.</summary>
        public static string Tail(int maxLines = 40)
        {
            try
            {
                lock (_lock)
                {
                    if (!File.Exists(FilePath)) return "";
                    string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                    if (lines.Length == 0) return "";
                    int start = Math.Max(0, lines.Length - maxLines);
                    return string.Join(Environment.NewLine, lines, start, lines.Length - start);
                }
            }
            catch (Exception) { return ""; }
        }
    }
}