using System;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace ThockWin.Core
{
    /// <summary>
    /// Windows equivalent of Thock's PipeListenerService: listens on the named pipe
    /// \\.\pipe\thock and accepts the same line commands:
    ///   set-soundpack &lt;uuid&gt;
    ///   set-enabled true|false
    /// Arguments may be quoted. Commands are delivered on a background thread;
    /// the GUI marshals them to the UI thread.
    /// </summary>
    public sealed class PipeServer : IDisposable
    {
        public const string PipeName = "thock";
        private volatile bool _running;
        private Thread _thread;

        /// <summary>Raised with the parsed arguments of a command (e.g. ["set-soundpack", "uuid"]).</summary>
        public Action<string[]> OnCommand;

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(ListenLoop) { IsBackground = true, Name = "ThockWin pipe" };
            _thread.Start();
        }

        private void ListenLoop()
        {
            while (_running)
            {
                try
                {
                    using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.None);
                    server.WaitForConnection();
                    using var reader = new System.IO.StreamReader(server, Encoding.UTF8);
                    string line = reader.ReadLine();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        var args = Parse(line.Trim());
                        if (args.Count > 0) OnCommand?.Invoke(args.ToArray());
                    }
                }
                catch (Exception)
                {
                    if (!_running) break;
                    Thread.Sleep(250);
                }
            }
        }

        /// <summary>Tokenizes a command line: "quoted args" or bare words (same regex as PipeListenerService).</summary>
        public static List<string> Parse(string command)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(command)) return result;
            int i = 0;
            while (i < command.Length)
            {
                while (i < command.Length && char.IsWhiteSpace(command[i])) i++;
                if (i >= command.Length) break;
                if (command[i] == '"')
                {
                    int end = command.IndexOf('"', i + 1);
                    if (end < 0) { result.Add(command.Substring(i + 1)); break; }
                    result.Add(command.Substring(i + 1, end - i - 1));
                    i = end + 1;
                }
                else
                {
                    int start = i;
                    while (i < command.Length && !char.IsWhiteSpace(command[i])) i++;
                    result.Add(command.Substring(start, i - start));
                }
            }
            return result;
        }

        public void Dispose()
        {
            _running = false;
            try
            {
                // Unblock WaitForConnection with a dummy client.
                using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                c.Connect(200);
            }
            catch (Exception) { }
            try { _thread?.Join(1000); } catch (Exception) { }
        }
    }
}
