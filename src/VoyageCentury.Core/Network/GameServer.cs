using System.Net;
using System.Net.Sockets;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Network;

public sealed class GameServer
{
    private readonly string _name;
    private readonly IPEndPoint _endPoint;
    private readonly Func<GameConnection, CancellationToken, Task> _handleClient;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Task, bool> _serving = new();
    private TcpListener? _listener;

    public GameServer(string name, IPEndPoint endPoint, Func<GameConnection, CancellationToken, Task> handleClient)
    {
        _name = name;
        _endPoint = endPoint;
        _handleClient = handleClient;
    }

    /// <summary>The bound port (differs from the configured one when it was 0, i.e. ephemeral).</summary>
    public int Port => _listener != null ? ((IPEndPoint)_listener.LocalEndpoint).Port : _endPoint.Port;

    /// <summary>Binds the listening socket; throws <see cref="SocketException"/> when the port is taken.</summary>
    public void Start()
    {
        if (_listener != null) return;
        var listener = new TcpListener(_endPoint) { ExclusiveAddressUse = true };
        listener.Start();
        _listener = listener;
        Log.Info(_name, $"Listening on {listener.LocalEndpoint}");
    }

    /// <summary>Serves until cancelled; returns when the listener is closed and the sessions have ended (they save their
    /// characters then), at the latest after 5 s.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Start();
        TcpListener listener = _listener!;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
                Task serving = ServeAsync(client, cancellationToken);
                _serving[serving] = true;
                _ = serving.ContinueWith(done => _serving.TryRemove(done, out _), TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            listener.Stop();
            await Task.WhenAny(Task.WhenAll(_serving.Keys), Task.Delay(TimeSpan.FromSeconds(5)));
            Log.Info(_name, "Stopped.");
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
    {
        await using var connection = new GameConnection(client, Port);
        Log.Debug(_name, $"Connected    {connection.Tag}");
        try
        {
            await _handleClient(connection, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            Log.Debug(_name, $"Connection {connection.Tag} dropped: {exception.Message}");
        }
        catch (Exception exception)
        {
            Log.Error(_name, exception);
        }
        Log.Debug(_name, $"Disconnected {connection.Tag}");
    }
}
