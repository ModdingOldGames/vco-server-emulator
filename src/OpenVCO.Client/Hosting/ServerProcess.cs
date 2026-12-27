using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OpenVCO.Client.Hosting
{
    public sealed class ServerProcessOptions
    {
        /// <summary>Path of VoyageCentury.Server.exe (the self-contained publish output) or of VoyageCentury.Server.dll (run with dotnet).</summary>
        public string ServerPath { get; set; } = "";

        /// <summary>Folder with config/ and data/ (default: the server's own folder).</summary>
        public string? Root { get; set; }

        /// <summary>The original client install (the folder holding resource/).</summary>
        public string? ClientPath { get; set; }

        /// <summary>0 = ephemeral (the bound ports are read back from the server's "Ready" line).</summary>
        public int ListPort { get; set; }
        public int GamePort { get; set; }

        /// <summary>Server-side bots; null keeps the config value.</summary>
        public int? Bots { get; set; }

        public string? ExtraArguments { get; set; }

        /// <summary>The server watches this process and, when it is gone, saves and stops by itself (<see cref="ServerProcess.WatchesParent"/>
        /// says whether the server knows how).</summary>
        public bool StopWithParent { get; set; }

        public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Told the name of a save file that another program has locked, each time the starting server says that it waits
        /// for it, and null when the start goes on (on a thread-pool thread).</summary>
        public Action<string?>? WaitsForFile { get; set; }
    }

    /// <summary>The server did not start because of one of its save files. Nothing was changed.</summary>
    public sealed class SaveFileStartException : InvalidOperationException
    {
        public SaveFileStartException(string file, bool damaged, string message) : base(message)
        {
            File = file;
            Damaged = damaged;
        }

        /// <summary>Full path of the file.</summary>
        public string File { get; }
        /// <summary>False: another program holds it. True: the file with the characters is broken.</summary>
        public bool Damaged { get; }
    }

    /// <summary>
    /// Runs the emulator as a child process (the offline-play path for hosts that cannot load the net9 server in-process,
    /// such as Unity's Mono runtime). Reads the "Ready list=N game=M" line to learn the bound ports.
    /// </summary>
    public sealed class ServerProcess : IDisposable
    {
        private static readonly Regex ReadyLine = new Regex(@"Ready list=(\d+) game=(\d+)", RegexOptions.Compiled);

        private static readonly Regex WaitLine = new Regex(@"Waiting for a save file that another program has locked: (.+)$", RegexOptions.Compiled);
        private static readonly Regex StoppedLine = new Regex(@"^Save file (locked|damaged): (.+)$", RegexOptions.Compiled);

        private readonly Process _process;

        private ServerProcess(Process process, int listPort, int gamePort)
        {
            _process = process;
            ListPort = listPort;
            GamePort = gamePort;
        }

        public int ListPort { get; }
        public int GamePort { get; }
        public bool HasExited => _process.HasExited;
        public int ProcessId => _process.Id;

        /// <summary>The server has said that it watches the process that started it (older servers do not).</summary>
        public bool WatchesParent { get; private set; }

        /// <summary>How long <see cref="Stop"/> waits for the server to save. The server itself gives up after 90 s.</summary>
        public static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(60);

        /// <summary>Server console output lines (raised on a thread-pool thread).</summary>
        public event Action<string>? Output;

        public static async Task<ServerProcess> StartAsync(ServerProcessOptions options, CancellationToken cancellationToken = default)
        {
            if (!File.Exists(options.ServerPath)) throw new FileNotFoundException("server executable not found", options.ServerPath);
            var arguments = new List<string> { "--list-port", options.ListPort.ToString(), "--game-port", options.GamePort.ToString() };
            if (options.Root != null) arguments.AddRange(new[] { "--root", Quote(options.Root) });
            if (options.ClientPath != null) arguments.AddRange(new[] { "--client-path", Quote(options.ClientPath) });
            if (options.Bots.HasValue) arguments.AddRange(new[] { "--bots", options.Bots.Value.ToString() });
            if (options.StopWithParent)
            {
                using Process self = Process.GetCurrentProcess();
                arguments.AddRange(new[] { "--parent", self.Id.ToString() });
            }
            if (!string.IsNullOrWhiteSpace(options.ExtraArguments)) arguments.Add(options.ExtraArguments!);

            bool dll = options.ServerPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
            var info = new ProcessStartInfo
            {
                FileName = dll ? "dotnet" : options.ServerPath,
                Arguments = (dll ? Quote(options.ServerPath) + " " : "") + string.Join(" ", arguments),
                WorkingDirectory = options.Root ?? Path.GetDirectoryName(Path.GetFullPath(options.ServerPath))!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
            };
            var process = new Process { StartInfo = info, EnableRaisingEvents = true };
            var ready = new TaskCompletionSource<(int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
            ServerProcess? server = null;
            bool watches = false;
            var early = new List<string>();
            void OnLine(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                if (server != null) server.Output?.Invoke(e.Data);
                else lock (early) early.Add(e.Data);
                if (e.Data.Contains("Watching the game, process ")) watches = true;
                if (server == null && options.WaitsForFile != null)
                {
                    Match wait = WaitLine.Match(e.Data);
                    if (wait.Success) options.WaitsForFile(Path.GetFileName(wait.Groups[1].Value.Trim()));
                    else if (e.Data.Contains(" is free again; the start goes on.")) options.WaitsForFile(null);
                }
                Match match = ReadyLine.Match(e.Data);
                if (match.Success) ready.TrySetResult((int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value)));
            }
            process.OutputDataReceived += OnLine;
            process.ErrorDataReceived += OnLine;
            process.Exited += (_, __) => ready.TrySetException(new InvalidOperationException($"server exited with code {SafeExitCode(process)} before it was ready"));
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeout = new CancellationTokenSource(options.StartTimeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            using (linked.Token.Register(() => ready.TrySetException(new TimeoutException("server did not report ready in time"))))
            {
                try
                {
                    (int list, int game) = await ready.Task.ConfigureAwait(false);
                    server = new ServerProcess(process, list, game) { WatchesParent = watches };
                    return server;
                }
                catch
                {
                    try
                    {
                        if (!process.HasExited) process.Kill();
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    Match? stopped = null;
                    // its last lines may still be on their way when it is gone
                    for (int i = 0; i < 30 && stopped == null && SafeExitCode(process) is (4 or 5); i++)
                    {
                        lock (early) stopped = early.ConvertAll(line => StoppedLine.Match(line)).Find(match => match.Success);
                        if (stopped == null) await Task.Delay(100).ConfigureAwait(false);
                    }
                    string log;
                    lock (early) log = string.Join(Environment.NewLine, early);
                    if (stopped != null)
                        throw new SaveFileStartException(stopped.Groups[2].Value.Trim(), stopped.Groups[1].Value == "damaged", "server failed to start:" + Environment.NewLine + log);
                    throw new InvalidOperationException("server failed to start:" + Environment.NewLine + log);
                }
            }
        }

        /// <summary>Stops the server gracefully ("quit" on its console, which saves accounts); kills it after <see cref="StopTimeout"/>.</summary>
        public void Stop()
        {
            try
            {
                if (_process.HasExited) return;
                try
                {
                    _process.StandardInput.WriteLine("quit");
                    _process.StandardInput.Flush();
                }
                catch (IOException)
                {
                }
                if (!_process.WaitForExit((int)StopTimeout.TotalMilliseconds))
                {
                    _process.Kill();
                    _process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        public void Dispose()
        {
            Stop();
            _process.Dispose();
        }

        private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

        private static int SafeExitCode(Process process)
        {
            try
            {
                return process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return -1;
            }
        }
    }
}
