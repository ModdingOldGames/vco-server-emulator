using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using OpenVCO.Client.Net;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Client
{
    /// <summary>
    /// Headless Voyage Century Online client.
    /// <para>Thread model: the socket is read on a background task, which only queues messages (and completes the awaited
    /// login-phase steps). <see cref="Pump"/> applies queued messages to <see cref="World"/> and raises the events, on the
    /// calling thread - call it every frame from Unity's main thread, or from a bot loop.</para>
    /// <para>Typical flow: ConnectAsync, LoginAsync, (CreateCharacterAsync), EnterWorldAsync(slot), then Pump + actions.</para>
    /// </summary>
    public sealed class GameClient : IDisposable
    {
        private static readonly long ClockStart = GameClock.Timestamp;

        private readonly ConcurrentQueue<byte[]> _inbox = new ConcurrentQueue<byte[]>();
        private readonly List<Waiter> _waiters = new List<Waiter>();
        private readonly PropertySchema _schema = new PropertySchema();
        private VcoConnection? _connection;
        private volatile bool _closedPending;
        private Exception? _closeError;

        public GameClient(GameClientOptions options) => Options = options;

        public GameClientOptions Options { get; }

        public ClientState State { get; private set; } = ClientState.Disconnected;

        public WorldState World { get; } = new WorldState();

        public HandshakeMessage? Handshake { get; private set; }

        public CharacterListMessage? Characters { get; private set; }

        public CreateInfoMessage? CreateInfo { get; private set; }

        /// <summary>Property dictionary announced by the server (0x09).</summary>
        public PropertySchema Schema => _schema;

        /// <summary>Monotonic seconds used for entity extrapolation (<see cref="Entity.PositionAt"/>), on the game clock
        /// (<see cref="GameClock"/>, real time unless a test speeds it up).</summary>
        public static double Now => (GameClock.Timestamp - ClockStart) / (double)GameClock.Frequency;

        public bool IsConnected => _connection?.IsOpen == true;

        /// <summary>Messages applied by <see cref="Pump"/> so far, by id.</summary>
        public Dictionary<ServerMsg, int> Received { get; } = new Dictionary<ServerMsg, int>();

        /// <summary>Messages this client could not parse or does not model (id, reason).</summary>
        public List<string> Problems { get; } = new List<string>();

        // ---- events (raised from Pump) -------------------------------------------------------------------------------

        public event Action<int>? SceneEntered;
        public event Action<int>? SceneLeft;
        public event Action<Entity>? EntitySpawned;
        public event Action<Entity>? EntityMoved;
        public event Action<Entity, IReadOnlyDictionary<string, object>>? EntityUpdated;
        public event Action<Entity>? EntityDespawned;
        public event Action<ChatLine>? ChatReceived;
        public event Action<SystemTextMessage>? SystemMessageReceived;

        /// <summary>The server sends its lines and dialogues in the player's language. Code that knows a line by its English
        /// words (autopilot, Auto Navigate, Find NPC) reads it through this; the game client sets it to its own tables
        /// (Loc.ToEnglish). Bots are sent English.</summary>
        public Func<string, string>? ToEnglish { get; set; }

        /// <summary>The English of a text the server sent; the text itself without a table or an entry.</summary>
        public string English(string? text) => string.IsNullOrEmpty(text) ? "" : ToEnglish?.Invoke(text!) ?? text!;

        /// <summary>The English of a notice of the server, for code that acts on its words; empty for a line that begins with a bracket
        /// ("[Whisper] Marco: pirates, he engages you!"): what people say is no event.</summary>
        public string Notice(string? text) => English(text) is var line && line.StartsWith("[", StringComparison.Ordinal) ? "" : line;

        /// <summary>The player's own properties changed (HP, SP, Money, Level...); argument holds only the changed values.</summary>
        public event Action<IReadOnlyDictionary<string, object>>? StatsChanged;
        public event Action<NpcDialogueMessage>? DialogueOpened;
        public event Action<ScriptMessage>? ScriptReceived;
        public event Action<ActionMessage>? ActionPlayed;
        public event Action<ItemView>? ItemsChanged;
        public event Action<ClientTable>? TableChanged;

        /// <summary>A wn_3dwnd text table changed (table id, owner object id; ut/dt/ct, docs/protocol.md section 14).</summary>
        public event Action<int, int>? TextTableChanged;
        public event Action<CharacterListMessage>? CharacterListReceived;
        /// <summary>Every message, before it is applied (id, body including id).</summary>
        public event Action<ServerMsg, byte[]>? MessageReceived;
        public event Action<Exception?>? Disconnected;

        // ---- connection / login -------------------------------------------------------------------------------------

        /// <summary>Asks a list server for its game servers (connect, handshake, read 0x28, disconnect).</summary>
        public static async Task<IReadOnlyList<ServerEntry>> GetServerListAsync(string host, int listPort, TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            using var client = new GameClient(new GameClientOptions { Host = host, ListPort = listPort, ResponseTimeout = timeout });
            Task<byte[]> list = client.Expect(cancellationToken, ServerMsg.ServerList);
            await client.OpenAsync(host, listPort, cancellationToken).ConfigureAwait(false);
            return ServerMessages.ServerList(await list.ConfigureAwait(false)).Servers;
        }

        /// <summary>Connects to the game server and completes the handshake (until the verification picture arrives).</summary>
        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            int port = Options.GamePort;
            string host = Options.Host;
            if (port == 0)
            {
                IReadOnlyList<ServerEntry> servers = await GetServerListAsync(Options.Host, Options.ListPort, Options.ResponseTimeout, cancellationToken)
                    .ConfigureAwait(false);
                if (servers.Count == 0) throw new InvalidOperationException("the list server announced no game server");
                port = servers[0].Port;
                if (!string.IsNullOrEmpty(servers[0].Address) && servers[0].Address != "0.0.0.0") host = servers[0].Address;
            }
            if (Options.ClientVersion == ProtocolVersion.V070)
            {
                // 0.70: the handshake is answered after the login (LoginAsync); no verification picture follows.
                await OpenAsync(host, port, cancellationToken).ConfigureAwait(false);
                State = ClientState.Connected;
                return;
            }
            Task<byte[]> picture = Expect(cancellationToken, ServerMsg.VerifyPicture);
            await OpenAsync(host, port, cancellationToken).ConfigureAwait(false);
            await picture.ConfigureAwait(false);
            State = ClientState.Connected;
        }

        private async Task OpenAsync(string host, int port, CancellationToken cancellationToken)
        {
            _connection?.Dispose();
            var connection = new VcoConnection();
            _connection = connection;
            Task<byte[]> handshake = Expect(cancellationToken, ServerMsg.Handshake);
            connection.MessageReceived += OnNetworkMessage;
            connection.Closed += OnNetworkClosed;
            await connection.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            connection.StartReading();
            Handshake = ServerMessages.Handshake(await handshake.ConfigureAwait(false));
            if (Options.ClientVersion == ProtocolVersion.V070) return;
            connection.Send(ClientPackets.Hello());
            connection.Send(Options.BetaHandshakeReply ? ClientPackets.HandshakeReply(Handshake) : ClientPackets.HandshakeReply());
        }

        /// <summary>Sends the account and password; returns the character list or throws <see cref="LoginFailedException"/>.</summary>
        public async Task<CharacterListMessage> LoginAsync(CancellationToken cancellationToken = default)
        {
            Task<byte[]> reply = Expect(cancellationToken, ServerMsg.CharacterList, ServerMsg.Result);
            Send(ClientPackets.Login(BetaCredentials.EncodeIdentity(Options.Account, Options.IdentityTail), BetaCredentials.EncodePassword(Options.Password),
                language: Options.Language ?? "", drawsItemModels: Options.DrawsItemModels, opensRooms: Options.OpensRooms));
            if (Options.ClientVersion == ProtocolVersion.V070 && Handshake != null) Send(ClientPackets.HandshakeReply(Handshake));
            CharacterListMessage list = CharacterListOrThrow(await reply.ConfigureAwait(false), "login");
            State = ClientState.LoggedIn;
            return list;
        }

        public async Task<CreateInfoMessage> RequestCreateInfoAsync(CancellationToken cancellationToken = default)
        {
            Task<byte[]> reply = Expect(cancellationToken, ServerMsg.CreateInfo);
            Send(ClientPackets.RequestCreateInfo());
            CreateInfo = ServerMessages.CreateInfo(await reply.ConfigureAwait(false));
            return CreateInfo;
        }

        public async Task<CharacterListMessage> CreateCharacterAsync(CharacterCreation creation, CancellationToken cancellationToken = default)
        {
            Task<byte[]> reply = Expect(cancellationToken, ServerMsg.CharacterList, ServerMsg.Result);
            Send(ClientPackets.CreateCharacter(creation.Name, creation.RoleIndex, creation.FaceIndex, creation.Hair, creation.HairColor, creation.CityIndex));
            return CharacterListOrThrow(await reply.ConfigureAwait(false), "character creation");
        }

        public async Task<CharacterListMessage> DeleteCharacterAsync(string name, CancellationToken cancellationToken = default)
        {
            Task<byte[]> reply = Expect(cancellationToken, ServerMsg.CharacterList, ServerMsg.Result);
            Send(ClientPackets.DeleteCharacter(name));
            return CharacterListOrThrow(await reply.ConfigureAwait(false), "character deletion");
        }

        /// <summary>Enters the world with a character slot; completes when the server sent the scene (then reports it loaded).</summary>
        public async Task EnterWorldAsync(int slot, CancellationToken cancellationToken = default)
        {
            Task<byte[]> scene = Expect(cancellationToken, ServerMsg.EnterScene);
            State = ClientState.EnteringWorld;
            Send(ClientPackets.EnterWorld(Options.Account, slot));
            await scene.ConfigureAwait(false);
            Send(ClientPackets.SceneLoaded());
            State = ClientState.InWorld;
        }

        /// <summary>Convenience: connect, log in, create a character if the account has none, enter the world in slot 0.</summary>
        public async Task<CharacterListMessage> JoinAsync(string? newCharacterName = null, CancellationToken cancellationToken = default)
        {
            await ConnectAsync(cancellationToken).ConfigureAwait(false);
            CharacterListMessage list = await LoginAsync(cancellationToken).ConfigureAwait(false);
            if (list.Count == 0)
            {
                await RequestCreateInfoAsync(cancellationToken).ConfigureAwait(false);
                list = await CreateCharacterAsync(new CharacterCreation { Name = newCharacterName ?? Options.Account }, cancellationToken).ConfigureAwait(false);
            }
            int slot = 0;
            while (slot < list.Slots.Count && list.Slots[slot] == null) slot++;
            await EnterWorldAsync(slot < list.Slots.Count ? slot : 0, cancellationToken).ConfigureAwait(false);
            return list;
        }

        public void Disconnect()
        {
            _connection?.Dispose();
            State = ClientState.Disconnected;
        }

        public void Dispose() => Disconnect();

        // ---- actions ------------------------------------------------------------------------------------------------

        /// <summary>Walk/run (or sail) to a ground position.</summary>
        public void MoveTo(float x, float z) => Send(ClientPackets.Move(x, z));

        /// <summary>Sail (or run) by these points, at most 31: the server takes the corners in one course, without a stop at each.</summary>
        public void FollowPath(IReadOnlyList<(float X, float Z)> points) => Send(ClientPackets.NativePath(points));

        /// <summary>Stop where the player is now ("3DST x z").</summary>
        public void Stop()
        {
            (float x, float z) = World.Self.PositionAt(Now);
            World.Self.X = x;
            World.Self.Z = z;
            World.Self.DestX = x;
            World.Self.DestZ = z;
            World.Self.MoveStartTime = Now;
            Command(TextCommands.Stop(x, z));
        }

        /// <summary>Local ("say") chat.</summary>
        public void Say(string text) => Send(ClientPackets.Text(Options.ClientVersion == ProtocolVersion.V070 && !text.StartsWith("/", StringComparison.Ordinal)
            ? text.Replace(' ', '\u0003') // 0.70 joins the words of a plain chat line with 0x03
            : text));

        public void SayOn(ChatChannel channel, string text) => Command(TextCommands.ChannelChat(channel, text));

        public void Whisper(string name, string text) => Command(TextCommands.Whisper(name, text));

        /// <summary>Click an object: talks to an NPC, attacks a monster, uses a door/scene link.</summary>
        public void Interact(int objectId) => Send(ClientPackets.Interact(objectId));

        public void Interact(Entity entity) => Interact(entity.Id);

        /// <summary>Attack a monster (the beta attacks by clicking; the server decides what a click means).</summary>
        public void Attack(int objectId) => Interact(objectId);

        /// <summary>Force attack (Ctrl+click: the Interact's option byte 1): attacks what a plain click would talk to, e.g. a city
        /// guard (server ClientSession.TalkToGuard), or a player without the PK switch.</summary>
        public void ForceAttack(int objectId) => Send(ClientPackets.Interact(objectId, 1));

        public void ChooseOption(int objectId, int option) => Send(ClientPackets.DialogueOption(objectId, option));

        public void ChooseOption(int objectId, DialogueAction option) => ChooseOption(objectId, (int)option);

        /// <summary>Use an active ("unique") skill by its row in the UniqueSkill table.</summary>
        public void UseSkill(int row) => Command(TextCommands.UseUniqueSkill(row));

        /// <summary>0.70: asks for the buff rows of the selected object (the server answers with ct/ut lines on that object).</summary>
        public void RequestBuffTable(int objectId) => Command("csBuffTable", objectId);

        /// <summary>Play an emote/action by code (e.g. "103").</summary>
        public void DoAction(string action) => Command(TextCommands.DoAction(action));

        public void SetWalking(bool walking) => Command(walking ? TextCommands.Walk : TextCommands.Run);

        /// <summary>Send any text command via 0x10 (always treated as a command), with an optional target object.</summary>
        public void Command(string text, int targetObjectId = 0) => Send(ClientPackets.Command(text, targetObjectId));

        /// <summary>
        /// Switches the language of the text the server sends (docs/i18n.md): the next login carries it, and a connected
        /// client tells the server at once ("Language de").
        /// </summary>
        public void SetLanguage(string code)
        {
            Options.Language = string.IsNullOrEmpty(code) ? "en" : code;
            if (State == ClientState.LoggedIn || State == ClientState.EnteringWorld || State == ClientState.InWorld)
                Command(TextCommands.Language(Options.Language));
        }

        public void Send(byte[] body)
        {
            VcoConnection connection = _connection ?? throw new InvalidOperationException("not connected");
            connection.Send(body);
        }

        // ---- pump ---------------------------------------------------------------------------------------------------

        /// <summary>Applies queued server messages to <see cref="World"/> and raises events. Returns the number applied.</summary>
        public int Pump(int maxMessages = int.MaxValue)
        {
            int applied = 0;
            while (applied < maxMessages && _inbox.TryDequeue(out byte[]? body))
            {
                applied++;
                Apply(body);
            }
            if (_closedPending && _inbox.IsEmpty)
            {
                _closedPending = false;
                State = ClientState.Disconnected;
                Disconnected?.Invoke(_closeError);
            }
            return applied;
        }

        /// <summary>Pumps until the condition holds (true) or the timeout passes (false). For bots, tests and tools.</summary>
        public async Task<bool> PumpUntilAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                Pump();
                if (condition()) return true;
                if (DateTime.UtcNow >= deadline) return false;
                await Task.Delay(15, cancellationToken).ConfigureAwait(false);
            }
        }

        private void Apply(byte[] body)
        {
            ServerMsg id = ServerMessages.IdOf(body);
            Received[id] = Received.TryGetValue(id, out int seen) ? seen + 1 : 1;
            MessageReceived?.Invoke(id, body);
            try
            {
                ApplyMessage(id, body);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                Problems.Add($"0x{(int)id:x2} {id}: {exception.Message}");
            }
        }

        private void ApplyMessage(ServerMsg id, byte[] body)
        {
            double now = Now;
            switch (id)
            {
                case ServerMsg.CharacterList:
                    Characters = ServerMessages.CharacterList(body);
                    CharacterListReceived?.Invoke(Characters);
                    break;
                case ServerMsg.PropertyTable:
                    _schema.Define(ServerMessages.PropertyTable(body));
                    break;
                case ServerMsg.OwnProperties:
                case ServerMsg.ObjectProperties:
                {
                    PropertiesMessage message = ServerMessages.Properties(body, _schema);
                    Entity? entity = id == ServerMsg.OwnProperties ? World.Self : World.Find(message.ObjectId);
                    if (entity == null) entity = World.GetOrAdd(message.ObjectId, out _);
                    foreach (KeyValuePair<string, object> pair in message.Values) entity.Properties[pair.Key] = pair.Value;
                    if (entity == World.Self) StatsChanged?.Invoke(message.Values);
                    EntityUpdated?.Invoke(entity, message.Values);
                    break;
                }
                case ServerMsg.SceneState:
                    foreach (KeyValuePair<string, object> pair in ServerMessages.Properties(body, _schema).Values) World.SceneProperties[pair.Key] = pair.Value;
                    World.ReadWeather();
                    break;
                case ServerMsg.EnterScene:
                {
                    EnterSceneMessage message = ServerMessages.EnterScene(body);
                    World.ClearScene();
                    World.SceneId = message.SceneId;
                    SceneEntered?.Invoke(message.SceneId);
                    break;
                }
                case ServerMsg.LeaveScene:
                {
                    int scene = World.SceneId;
                    World.ClearScene();
                    World.SceneId = 0;
                    SceneLeft?.Invoke(scene);
                    break;
                }
                case ServerMsg.CreateObject:
                {
                    CreateObjectMessage message = ServerMessages.CreateObject(body);
                    Entity entity = World.GetOrAdd(message.ObjectId, out _);
                    entity.Kind = message.Kind;
                    entity.Model = message.Model;
                    entity.Visible = false;
                    entity.MoveCount = 0;
                    break;
                }
                case ServerMsg.ShowObject:
                {
                    ShowObjectMessage message = ServerMessages.ShowObject(body);
                    Entity? entity = World.Find(message.ObjectId);
                    if (entity == null) break;
                    bool wasVisible = entity.Visible;
                    entity.Visible = message.Visible;
                    if (message.Visible && !wasVisible) EntitySpawned?.Invoke(entity);
                    break;
                }
                case ServerMsg.RemoveObject:
                {
                    RemoveObjectMessage message = ServerMessages.RemoveObject(body);
                    if (World.Remove(message.ObjectId, out Entity? entity) && entity != null) EntityDespawned?.Invoke(entity);
                    break;
                }
                case ServerMsg.PlaceObject:
                case ServerMsg.MoveObject:
                case ServerMsg.SetObjectPosition:
                {
                    PlacementMessage message = ServerMessages.Placement(body);
                    Entity entity = World.GetOrAdd(message.ObjectId, out _);
                    if (message.HasPosition)
                    {
                        entity.X = message.X;
                        entity.Y = message.Y;
                        entity.Z = message.Z;
                    }
                    else
                    {
                        (float x, float z) = entity.PositionAt(now);
                        entity.X = x;
                        entity.Z = z;
                    }
                    entity.DestX = message.HasDestination ? message.DestX : entity.X;
                    entity.DestZ = message.HasDestination ? message.DestZ : entity.Z;
                    entity.Speed = message.HasDestination ? message.Speed : 0;
                    entity.Heading = message.DestOrient;
                    entity.Orient = message.HasPosition ? message.Orient : entity.Orient;
                    entity.Turn = message.Turn;
                    if (message.Turn != 0) entity.TurnRate = Math.Abs(message.Turn);
                    entity.Action = message.Action;
                    entity.MoveStartTime = now;
                    entity.MoveCount++;
                    if (entity.Kind is ObjectKind.SeaSelf or ObjectKind.SeaPlayer or ObjectKind.SeaNpc)
                        (entity.Track ??= new ShipTrack()).Append(now, entity.X, entity.Z, entity.DestX, entity.DestZ, entity.Speed,
                            message.HasPosition ? entity.Orient : entity.Heading, entity.Heading, entity.Turn);
                    else entity.Track = null;
                    EntityMoved?.Invoke(entity);
                    break;
                }
                case ServerMsg.Chat:
                {
                    ChatMessage message = ServerMessages.Chat(body);
                    string speaker = World.Find(message.SpeakerId)?.Name ?? "";
                    AddChat(new ChatLine(ChatKind.Say, 0, message.SpeakerId, speaker, "", message.Text));
                    break;
                }
                case ServerMsg.SystemMessage:
                    SystemMessageReceived?.Invoke(ServerMessages.SystemMessage(body));
                    break;
                case ServerMsg.ServiceChat:
                {
                    ServiceChatMessage message = ServerMessages.ServiceChat(body);
                    AddChat(new ChatLine(ChatKind.Service, 0, 0, message.Sender, "", message.Text));
                    break;
                }
                case ServerMsg.Script:
                {
                    ScriptMessage message = ServerMessages.Script(body);
                    if (ScriptText.TryParseChannelChat(message.Text, out ChannelChatLine line))
                        AddChat(new ChatLine(line.Channel == 0 ? ChatKind.Whisper : ChatKind.Channel, line.Channel, 0, line.Sender, line.Title, line.Text));
                    if (message.Text.Length > 2 && message.Text[0] is 'u' or 'd' or 'c' && message.Text[1] == 't' && message.Text[2] == ' ')
                    {
                        int table = World.TextTables.Apply(message.ObjectId, ScriptCommand.Parse(message.Text), Now);
                        if (table >= 0) TextTableChanged?.Invoke(table, message.ObjectId);
                    }
                    ScriptReceived?.Invoke(message);
                    break;
                }
                case ServerMsg.NpcDialogue:
                {
                    NpcDialogueMessage message = ServerMessages.NpcDialogue(body);
                    World.Dialogue = message;
                    DialogueOpened?.Invoke(message);
                    break;
                }
                case ServerMsg.PlayAction:
                case ServerMsg.AttackAction:
                case ServerMsg.TimedAction:
                case ServerMsg.TimedAttackAction:
                    ActionPlayed?.Invoke(ServerMessages.Action(body));
                    break;
                case ServerMsg.SailState:
                {
                    SailStateMessage message = ServerMessages.SailState(body);
                    Entity? entity = World.Find(message.ObjectId);
                    if (entity != null) entity.Properties["SailState"] = (long)message.State;
                    break;
                }
                case ServerMsg.ViewCreate:
                {
                    ViewCreateMessage message = ServerMessages.ViewCreate(body);
                    ItemView view = View(message.View);
                    view.Capacity = message.Capacity;
                    view.Items.Clear();
                    ItemsChanged?.Invoke(view);
                    break;
                }
                case ServerMsg.ViewDelete:
                {
                    int viewId = ServerMessages.ViewDelete(body);
                    if (World.Views.TryGetValue(viewId, out ItemView? view))
                    {
                        World.Views.Remove(viewId);
                        view.Items.Clear();
                        ItemsChanged?.Invoke(view);
                    }
                    break;
                }
                case ServerMsg.ViewAddItem:
                case ServerMsg.ViewUpdateItem:
                case ServerMsg.ViewProperties:
                {
                    ViewItemMessage message = ServerMessages.ViewItem(body, _schema);
                    ItemView view = View(message.View);
                    Dictionary<string, object> target;
                    if (id == ServerMsg.ViewProperties) target = view.Properties;
                    else if (id == ServerMsg.ViewAddItem || !view.Items.TryGetValue(message.Index, out target!))
                    {
                        target = new Dictionary<string, object>();
                        view.Items[message.Index] = target;
                    }
                    foreach (KeyValuePair<string, object> pair in message.Values) target[pair.Key] = pair.Value;
                    ItemsChanged?.Invoke(view);
                    break;
                }
                case ServerMsg.ViewRemoveItem:
                {
                    ViewRemoveItemMessage message = ServerMessages.ViewRemoveItem(body);
                    ItemView view = View(message.View);
                    view.Items.Remove(message.Index);
                    ItemsChanged?.Invoke(view);
                    break;
                }
                case ServerMsg.TableCreate:
                {
                    TableDefinition definition = ServerMessages.TableCreate(body).Table;
                    var table = new ClientTable(definition);
                    World.Tables[definition.Id] = table;
                    TableChanged?.Invoke(table);
                    break;
                }
                case ServerMsg.TableRows:
                case ServerMsg.TableUpdateRow:
                case ServerMsg.TableDeleteRow:
                case ServerMsg.TableClear:
                {
                    int tableId = ServerMessages.TableIdOf(body);
                    if (!World.Tables.TryGetValue(tableId, out ClientTable? table))
                    {
                        Problems.Add($"0x{(int)id:x2} {id}: table {tableId} was never created");
                        break;
                    }
                    if (id == ServerMsg.TableRows) table.Rows.AddRange(ServerMessages.TableRows(body, table.Definition).Rows);
                    else if (id == ServerMsg.TableClear) table.Rows.Clear();
                    else if (id == ServerMsg.TableDeleteRow)
                    {
                        int row = ServerMessages.TableDeleteRow(body).Row;
                        if (row >= 0 && row < table.Rows.Count) table.Rows.RemoveAt(row);
                    }
                    else
                    {
                        foreach ((int row, int column, object value) in ServerMessages.TableCells(body, table.Definition).Cells)
                        {
                            while (table.Rows.Count <= row) table.Rows.Add(new object[table.Definition.Columns.Length]);
                            table.Rows[row][column] = value;
                        }
                    }
                    TableChanged?.Invoke(table);
                    break;
                }
                case ServerMsg.Result:
                case ServerMsg.CreateInfo:
                case ServerMsg.Handshake:
                case ServerMsg.VerifyPicture:
                case ServerMsg.ServerList:
                case ServerMsg.MailAcknowledge:
                    break;
                default:
                    Problems.Add($"0x{(int)id:x2}: not modelled ({body.Length} bytes)");
                    break;
            }
        }

        private ItemView View(int id)
        {
            if (!World.Views.TryGetValue(id, out ItemView? view))
            {
                view = new ItemView(id);
                World.Views[id] = view;
            }
            return view;
        }

        private void AddChat(ChatLine line)
        {
            World.AddChat(line);
            ChatReceived?.Invoke(line);
        }

        private static CharacterListMessage CharacterListOrThrow(byte[] body, string what)
        {
            if (ServerMessages.IdOf(body) == ServerMsg.Result)
                throw new LoginFailedException(ServerMessages.Result(body).Code, what);
            return ServerMessages.CharacterList(body);
        }

        // ---- network task side --------------------------------------------------------------------------------------

        private void OnNetworkMessage(byte[] body)
        {
            ServerMsg id = ServerMessages.IdOf(body);
            Waiter? matched = null;
            lock (_waiters)
            {
                for (int i = 0; i < _waiters.Count; i++)
                {
                    if (Array.IndexOf(_waiters[i].Ids, id) < 0) continue;
                    matched = _waiters[i];
                    _waiters.RemoveAt(i);
                    break;
                }
            }
            _inbox.Enqueue(body);
            matched?.Completion.TrySetResult(body);
        }

        private void OnNetworkClosed(Exception? error)
        {
            List<Waiter> pending;
            lock (_waiters)
            {
                pending = new List<Waiter>(_waiters);
                _waiters.Clear();
            }
            foreach (Waiter waiter in pending)
                waiter.Completion.TrySetException(new InvalidOperationException("connection closed by the server", error));
            _closeError = error;
            _closedPending = true;
        }

        /// <summary>Registers interest in the next message with one of the ids (before sending the request).</summary>
        private Task<byte[]> Expect(CancellationToken cancellationToken, params ServerMsg[] ids)
        {
            var waiter = new Waiter(ids);
            lock (_waiters) _waiters.Add(waiter);
            var timeout = new CancellationTokenSource(Options.ResponseTimeout);
            CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            CancellationTokenRegistration registration = linked.Token.Register(() =>
            {
                lock (_waiters) _waiters.Remove(waiter);
                if (cancellationToken.IsCancellationRequested) waiter.Completion.TrySetCanceled(cancellationToken);
                else waiter.Completion.TrySetException(new TimeoutException($"no {string.Join("/", ids)} from the server within {Options.ResponseTimeout.TotalSeconds:F0} s"));
            });
            waiter.Completion.Task.ContinueWith(_ =>
            {
                registration.Dispose();
                linked.Dispose();
                timeout.Dispose();
            }, TaskScheduler.Default);
            return waiter.Completion.Task;
        }

        private sealed class Waiter
        {
            public Waiter(ServerMsg[] ids) => Ids = ids;

            public ServerMsg[] Ids { get; }

            public TaskCompletionSource<byte[]> Completion { get; } = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
