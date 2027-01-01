using System.Net.Sockets;
using System.Text;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions.Handlers;

namespace VoyageCentury.Core.Sessions;

public sealed class BotDirector
{
    private const string Tag = "Bots";

    private readonly ServerContext _context;
    private readonly List<(string Name, CancellationTokenSource Stop)> _bots = [];
    private readonly object _gate = new();

    public BotDirector(ServerContext context) => _context = context;

    public int Count
    {
        get { lock (_gate) return _bots.Count; }
    }

    public void SetCount(int count, CancellationToken serverStopping)
    {
        lock (_gate)
        {
            while (_bots.Count > count)
            {
                (string name, CancellationTokenSource stop) = _bots[^1];
                _bots.RemoveAt(_bots.Count - 1);
                stop.Cancel();
                Log.Info(Tag, $"{name} is leaving");
            }
            while (_bots.Count < count)
            {
                int index = _bots.Count;
                string name = NameOf(_context.Settings, _context.Data, index);
                var stop = CancellationTokenSource.CreateLinkedTokenSource(serverStopping);
                _bots.Add((name, stop));
                _ = RunBotAsync(name, index, stop.Token);
            }
        }
    }

    /// <summary>The name of hosted bot number index. When an operator's share of women decides his sex (CharacterModels.BalancedLook), a
    /// name of that sex; it then carries the number, from which EnterWorldHandler finds the same look.</summary>
    public static string NameOf(EmulatorSettings settings, GameData data, int index)
    {
        List<string> names = data.Bots.Names;
        int? sex = CharacterModels.BalancedLook(settings.CharacterModels, data.Creation, CharacterModels.DirectorStart(settings) + index, index)?.Role.Sex;
        List<string> fitting = sex == null ? [] : names.Where(name => BotNames.IsWoman(name) == (sex == 1)).ToList();
        return EnterWorldHandler.BotPrefix + (fitting.Count > 0 ? fitting[index % fitting.Count] + index : names[index % names.Count] + (index < names.Count ? "" : index.ToString()));
    }

    private async Task RunBotAsync(string name, int index, CancellationToken cancellationToken)
    {
        try
        {
            await GameClock.Delay(700 * index + 300, cancellationToken);
            await new Bot(_context, name).PlayAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            Log.Warn(Tag, $"{name} stopped: {exception.Message}");
        }
        catch (Exception exception)
        {
            Log.Error(Tag, $"{name} failed: {exception}");
        }
    }

    /// <summary>
    /// Whether a BotDirector bot may answer a line: only a human player's line, never a bot's (BotDirector bots and
    /// playerbots answered each other's lines, and every answer was a new line to answer: "Hello there! You said: ..." loops)
    /// and never an echo or a canned bot line.
    /// </summary>
    public static bool Echoable(ServerContext context, int speaker, string text)
    {
        if (speaker <= ProtocolConstants.FirstPlayerObjectId || text.Length == 0) return false;
        if (text.Contains("You said:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("Hello there", StringComparison.Ordinal)) return false;
        if (text.Contains(EnterWorldHandler.BotPrefix, StringComparison.OrdinalIgnoreCase) || context.Data.Bots.Lines.Contains(text)) return false;
        // No World.Sync here: a bot reads on its own thread while the server may hold the lock writing to the bot's socket.
        IReadOnlyList<ClientSession> sessions = context.World.Sessions;
        for (int i = 0; i < sessions.Count; i++)
        {
            ClientSession? session;
            try
            {
                session = sessions[i];
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }
            if (session?.ObjectId == speaker) return !session.IsBot && session.Persistent;
        }
        return false;
    }

    private sealed class Bot
    {
        private readonly ServerContext _context;
        private readonly string _name;
        private readonly MessageDeframer _deframer = new();
        private readonly Dictionary<int, int> _received = [];
        private NetworkStream _stream = null!;

        public Bot(ServerContext context, string name)
        {
            _context = context;
            _name = name;
        }

        public async Task PlayAsync(CancellationToken cancellationToken)
        {
            GameData data = _context.Data;
            var world = _context.Settings.World;
            using var client = new TcpClient { NoDelay = true };
            await client.ConnectAsync("127.0.0.1", _context.Settings.GamePort, cancellationToken);
            _stream = client.GetStream();
            Task reader = ReadAsync(cancellationToken);

            await GameClock.Delay(500, cancellationToken);
            await SendAsync(new PacketWriter(ClientMsg.HandshakeReply).WriteZeros(52), cancellationToken);
            await GameClock.Delay(500, cancellationToken);
            await SendAsync(new PacketWriter(ClientMsg.EnterWorld).WriteZeros(16).WriteFixedString(_name, 32).WriteByte(0), cancellationToken);
            await GameClock.Delay(1500, cancellationToken);
            await SendAsync(new PacketWriter(ClientMsg.SceneLoaded), cancellationToken);
            Log.Info(Tag, $"{_name} entered the world");

            List<NpcDefinition> shops = data.Npcs.Values.Where(npc => npc.Shop != null && npc.Scene == world.StartScene).ToList();
            List<MonsterDefinition> monsters = data.Monsters.Values.Where(monster => monster.Scene == world.StartScene).ToList();
            var random = new Random();
            try
            {
                while (!cancellationToken.IsCancellationRequested && !reader.IsCompleted)
                {
                    float x = world.StartX + (float)(random.NextDouble() * 22 - 10);
                    float z = world.StartZ + (float)(random.NextDouble() * 18 - 4);
                    await SendAsync(new PacketWriter(ClientMsg.Move).WriteSingle(x).WriteSingle(z), cancellationToken);
                    await GameClock.Delay(random.Next(3000, 7000), cancellationToken);

                    double roll = random.NextDouble();
                    string? reply = Interlocked.Exchange(ref _replyField, null);
                    if (reply != null)
                    {
                        await CommandAsync(reply, cancellationToken);
                    }
                    else if (roll < 0.25)
                    {
                        await CommandAsync(data.Bots.Lines[random.Next(data.Bots.Lines.Count)], cancellationToken);
                    }
                    else if (roll < 0.35 && shops.Count > 0)
                    {
                        NpcDefinition npc = shops[random.Next(shops.Count)];
                        await InteractAsync(npc.Id, cancellationToken);
                        await GameClock.Delay(500, cancellationToken);
                        await OptionAsync(npc.Id, DialogueAction.Trade, cancellationToken);
                        await GameClock.Delay(500, cancellationToken);
                        await CommandAsync($"Select {npc.Shop!.Keys.First()} 0 1", cancellationToken);
                        await OptionAsync(npc.Id, DialogueAction.Bye, cancellationToken);
                    }
                    else if (roll < 0.45 && monsters.Count > 0)
                    {
                        await InteractAsync(monsters[random.Next(monsters.Count)].Id, cancellationToken);
                    }
                    else if (roll < 0.5 && data.Bots.Emotes.Count > 0)
                    {
                        await CommandAsync($"DoAction {data.Bots.Emotes[random.Next(data.Bots.Emotes.Count)]}", cancellationToken);
                    }
                }
            }
            finally
            {
                string seen = string.Join(", ", _received.OrderBy(pair => pair.Key).Select(pair => $"0x{pair.Key:x2}:{pair.Value}"));
                Log.Info(Tag, $"{_name} left; messages received: {seen}");
            }
        }

        private string? _replyField;

        private async Task ReadAsync(CancellationToken cancellationToken)
        {
            byte[] buffer = new byte[65536];
            try
            {
                while (true)
                {
                    int read = await _stream.ReadAsync(buffer, cancellationToken);
                    if (read == 0) return;
                    foreach (byte[] message in _deframer.Feed(buffer.AsSpan(0, read)))
                        OnMessage(message);
                }
            }
            catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }

        private void OnMessage(byte[] message)
        {
            if (message.Length < 2) return;
            int id = message[0] | message[1] << 8;
            lock (_received) _received[id] = _received.GetValueOrDefault(id) + 1;
            if (id != (int)ServerMsg.Chat || message.Length < 7) return;

            uint speaker = BitConverter.ToUInt32(message, 2);
            string text = Encoding.Latin1.GetString(message, 6, message.Length - 6).Split('\0')[0];
            if (ShouldEcho((int)speaker, text, GameClock.TickCount64) && Random.Shared.NextDouble() < 0.5)
                Interlocked.Exchange(ref _replyField, $"{EchoPrefix}{(text.Length > 30 ? text[..30] : text)}");
        }

        private const string EchoPrefix = "Hello there! You said: ";
        private const long EchoGapMilliseconds = 30000;
        private readonly Dictionary<int, long> _echoedAt = [];

        /// <summary>Whether this bot answers a line it heard (<see cref="BotDirector.Echoable"/>), at most once per speaker
        /// every 30 seconds.</summary>
        private bool ShouldEcho(int speaker, string text, long now)
        {
            if (!Echoable(_context, speaker, text)) return false;
            lock (_echoedAt)
            {
                if (_echoedAt.TryGetValue(speaker, out long last) && now - last < EchoGapMilliseconds) return false;
                _echoedAt[speaker] = now;
            }
            return true;
        }

        private Task CommandAsync(string text, CancellationToken cancellationToken)
            => SendAsync(new PacketWriter(ClientMsg.TextCommand).WriteCString(text), cancellationToken);

        private Task InteractAsync(int objectId, CancellationToken cancellationToken)
            => SendAsync(new PacketWriter(ClientMsg.Interact).WriteZeros(16).WriteUInt32(0).WriteUInt32((uint)objectId).WriteUInt32(0).WriteByte(0),
                cancellationToken);

        private Task OptionAsync(int objectId, DialogueAction action, CancellationToken cancellationToken)
            => SendAsync(new PacketWriter(ClientMsg.DialogueOption).WriteUInt32((uint)objectId).WriteUInt32(0).WriteUInt16((ushort)action),
                cancellationToken);

        private async Task SendAsync(PacketWriter writer, CancellationToken cancellationToken)
            => await _stream.WriteAsync(MessageFramer.Frame(writer.ToArray()), cancellationToken);
    }
}
