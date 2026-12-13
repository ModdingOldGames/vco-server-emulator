using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using OpenVCO.Protocol;

namespace OpenVCO.Client.Net
{
    /// <summary>
    /// One framed TCP connection. Reading runs on a background task and hands every complete message body to
    /// <see cref="MessageReceived"/> on that task; sending is thread-safe.
    /// </summary>
    public sealed class VcoConnection : IDisposable
    {
        private readonly TcpClient _client = new TcpClient { NoDelay = true };
        private readonly MessageDeframer _deframer = new MessageDeframer();
        private readonly object _writeGate = new object();
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private NetworkStream? _stream;
        private Task? _reader;
        private int _closed;

        /// <summary>Raised on the network task for every message body (id included).</summary>
        public event Action<byte[]>? MessageReceived;

        /// <summary>Raised once when the connection ends (null = closed by us or by an orderly remote close).</summary>
        public event Action<Exception?>? Closed;

        public bool IsOpen => _stream != null && Volatile.Read(ref _closed) == 0;

        public string Host { get; private set; } = "";

        public int Port { get; private set; }

        public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
        {
            Host = host;
            Port = port;
            using (cancellationToken.Register(() => _client.Dispose()))
            {
                try
                {
                    await _client.ConnectAsync(host, port).ConfigureAwait(false);
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }
            _stream = _client.GetStream();
        }

        /// <summary>Starts the background read loop (call after subscribing to <see cref="MessageReceived"/>).</summary>
        public void StartReading()
        {
            if (_stream == null) throw new InvalidOperationException("not connected");
            _reader ??= Task.Run(ReadLoopAsync);
        }

        public void Send(byte[] body)
        {
            NetworkStream stream = _stream ?? throw new InvalidOperationException("not connected");
            if (Volatile.Read(ref _closed) != 0) throw new InvalidOperationException("connection closed");
            byte[] framed = MessageFramer.Frame(body);
            try
            {
                lock (_writeGate) stream.Write(framed, 0, framed.Length);
            }
            catch (Exception exception) when (exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
                Close(exception);
                throw new InvalidOperationException("connection lost while sending", exception);
            }
        }

        private async Task ReadLoopAsync()
        {
            byte[] buffer = new byte[65536];
            Exception? error = null;
            try
            {
                while (!_closing.IsCancellationRequested)
                {
                    int read = await _stream!.ReadAsync(buffer.AsMemory(0, buffer.Length), _closing.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    foreach (byte[] message in _deframer.Feed(buffer.AsSpan(0, read)))
                        MessageReceived?.Invoke(message);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception) when (exception is IOException || exception is SocketException || exception is ObjectDisposedException)
            {
                if (!_closing.IsCancellationRequested) error = exception;
            }
            catch (Exception exception)
            {
                error = exception;
            }
            Close(error);
        }

        private void Close(Exception? error)
        {
            if (Interlocked.Exchange(ref _closed, 1) == 1) return;
            _closing.Cancel();
            _client.Dispose();
            Closed?.Invoke(error);
        }

        public void Dispose() => Close(null);
    }
}
