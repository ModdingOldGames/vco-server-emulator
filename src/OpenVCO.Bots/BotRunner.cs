using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;

namespace OpenVCO.Bots
{
    public sealed class BotRunnerOptions
    {
        public string Host { get; set; } = "127.0.0.1";
        public int ListPort { get; set; } = 3000;

        /// <summary>0 = ask the list server.</summary>
        public int GamePort { get; set; }

        /// <summary>Accounts are named prefix + 2-digit index. Match the server's Bots.AccountPrefix so they are auto-provisioned.</summary>
        public string AccountPrefix { get; set; } = "ovbot";

        public string Password { get; set; } = "bot";

        public TimeSpan TickInterval { get; set; } = TimeSpan.FromMilliseconds(100);

        /// <summary>Delay between bot logins (spreads the load).</summary>
        public TimeSpan StaggerDelay { get; set; } = TimeSpan.FromMilliseconds(200);

        public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromSeconds(15);

        public int? Seed { get; set; }

        /// <summary>Index of the first account: accounts are prefix + (FirstIndex + i), two digits at least.</summary>
        public int FirstIndex { get; set; } = 1;

        /// <summary>Original client install (folder holding resource/) for walkability grids; null = straight lines.</summary>
        public string? ClientPath { get; set; }

        /// <summary>Shared world knowledge for all bots (see <see cref="WorldAtlas.Load"/>); null = none.</summary>
        public WorldAtlas? Atlas { get; set; }
    }

    public enum BotStatus
    {
        Starting,
        Running,
        Stopped,
        Failed,
    }

    /// <summary>One hosted bot: its client, brain and status.</summary>
    public sealed class BotHandle
    {
        internal BotHandle(string name, GameClient client, IBotBrain brain)
        {
            Name = name;
            Client = client;
            Brain = brain;
        }

        public string Name { get; }
        public GameClient Client { get; }
        public IBotBrain Brain { get; }
        public BotStatus Status { get; internal set; } = BotStatus.Starting;
        public Exception? Error { get; internal set; }
        public int Ticks { get; internal set; }

        /// <summary>The brain's view of the world (perception, navigation, stats); null until the bot is in the world.</summary>
        public BotContext? Context { get; internal set; }

        public BotStats? Stats => Context?.Stats;

        /// <summary>Straight-line distance between the spawn point and the furthest point seen so far.</summary>
        public float MaxDistanceFromSpawn { get; internal set; }

        /// <summary>Position updates the server sent for this bot's own character.</summary>
        public int SelfMoves => Client.World.Self.MoveCount;
    }

    /// <summary>
    /// Hosts N headless clients, each driven by an <see cref="IBotBrain"/>. Each bot runs its own async loop:
    /// join (connect, login, create a character if needed, enter world), then Pump + brain.Tick every TickInterval.
    /// </summary>
    public sealed class BotRunner
    {
        private readonly BotRunnerOptions _options;
        private readonly Func<int, IBotBrain> _brainFactory;
        private readonly List<BotHandle> _bots = new List<BotHandle>();

        public BotRunner(BotRunnerOptions options, Func<int, IBotBrain> brainFactory)
        {
            _options = options;
            _brainFactory = brainFactory;
        }

        public IReadOnlyList<BotHandle> Bots => _bots;

        /// <summary>Diagnostics sink (thread-pool threads).</summary>
        public event Action<string>? Log;

        public static string AccountName(string prefix, int index) => prefix + index.ToString("00", CultureInfo.InvariantCulture);

        /// <summary>
        /// Starts one bot on its own loop (the population host promotes bots one at a time): a headless client for
        /// <paramref name="account"/> driven by <paramref name="brain"/>. <paramref name="ready"/> runs once the bot is in the
        /// world, before the brain's first tick (orders, memory). The returned task ends when the loop ends (cancel the token to
        /// log the bot out).
        /// </summary>
        public (BotHandle Bot, Task Loop) StartBot(string account, IBotBrain brain, CancellationToken cancellationToken, int? seed = null,
            Action<BotContext>? ready = null)
        {
            var client = new GameClient(new GameClientOptions
            {
                Host = _options.Host,
                ListPort = _options.ListPort,
                GamePort = _options.GamePort,
                Account = account,
                Password = _options.Password,
                ResponseTimeout = _options.ResponseTimeout,
            });
            var bot = new BotHandle(account, client, brain);
            lock (_bots) _bots.Add(bot);
            int actual = seed ?? (Environment.TickCount ^ account.GetHashCode());
            return (bot, RunBotAsync(bot, new Random(actual), TimeSpan.Zero, cancellationToken, ready));
        }

        /// <summary>Forgets a bot whose loop ended (StartBot hosts).</summary>
        public void Forget(BotHandle bot)
        {
            lock (_bots) _bots.Remove(bot);
        }

        /// <summary>Runs <paramref name="count"/> bots until cancelled; returns when all bot loops ended. <paramref name="ready"/> as in StartBot.</summary>
        public async Task RunAsync(int count, CancellationToken cancellationToken, Action<BotContext>? ready = null)
        {
            var loops = new List<Task>();
            for (int i = 0; i < count; i++)
            {
                string account = AccountName(_options.AccountPrefix, _options.FirstIndex + i);
                var client = new GameClient(new GameClientOptions
                {
                    Host = _options.Host,
                    ListPort = _options.ListPort,
                    GamePort = _options.GamePort,
                    Account = account,
                    Password = _options.Password,
                    ResponseTimeout = _options.ResponseTimeout,
                });
                var bot = new BotHandle(account, client, _brainFactory(i));
                lock (_bots) _bots.Add(bot);
                int seed = _options.Seed.HasValue ? _options.Seed.Value + i : Environment.TickCount ^ (i * 7919);
                loops.Add(RunBotAsync(bot, new Random(seed), TimeSpan.FromTicks(_options.StaggerDelay.Ticks * i), cancellationToken, ready));
            }
            await Task.WhenAll(loops).ConfigureAwait(false);
        }

        private async Task RunBotAsync(BotHandle bot, Random random, TimeSpan delay, CancellationToken cancellationToken, Action<BotContext>? ready = null)
        {
            GameClient client = bot.Client;
            string botName = "";
            try
            {
                if (delay > TimeSpan.Zero) await OpenVCO.Protocol.GameClock.Delay(delay, cancellationToken).ConfigureAwait(false);
                await client.JoinAsync(bot.Name, cancellationToken).ConfigureAwait(false);
                await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, _options.ResponseTimeout, cancellationToken).ConfigureAwait(false);
                // Inventory, skills and tables follow the placement; let them arrive before the brain looks.
                await client.PumpUntilAsync(() => client.World.View(OpenVCO.Protocol.ViewId.BagItems) != null && client.World.Table("Skill") != null,
                    TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
                var context = new BotContext(bot.Name, client, random, message => Log?.Invoke(message), _options.Atlas, _options.ClientPath);
                context.LineLength = BotContext.WholeLineLength;
                context.Spawn = (client.World.Self.X, client.World.Self.Z);
                botName = context.See.Name;
                Behaviours.GreetingEtiquette.RegisterBot(botName);
                if (bot.Brain is IPersonaBrain personaBrain) context.Persona = personaBrain.Persona;
                bot.Context = context;
                client.Pump();
                ready?.Invoke(context);
                context.Stats.StartMoney = context.See.Money;
                context.Stats.StartExperience = context.See.ExperienceScore();
                bot.Status = BotStatus.Running;
                Log?.Invoke($"[{bot.Name}] in scene {client.World.SceneId} at ({context.Spawn.X:F1}, {context.Spawn.Z:F1})");

                double start = GameClient.Now;
                double previous = start;
                while (!cancellationToken.IsCancellationRequested && client.IsConnected)
                {
                    client.Pump();
                    double now = GameClient.Now;
                    context.Time = now - start;
                    context.DeltaTime = now - previous;
                    previous = now;
                    context.TickCount++;
                    bot.Brain.Tick(context);
                    context.FlushChat();
                    bot.Ticks++;
                    if (context.TickCount % 10 == 0)
                    {
                        context.Stats.Money = context.See.Money;
                        context.Stats.Experience = context.See.ExperienceScore();
                        context.Stats.Kills = Math.Max(context.Stats.Kills, context.See.Kills);
                        context.Stats.GoldLooted = context.See.GoldLooted;
                        context.Stats.ScenesVisited = context.See.ScenesEntered;
                    }
                    (float x, float z) = client.World.Self.PositionAt(now);
                    float dx = x - context.Spawn.X, dz = z - context.Spawn.Z;
                    bot.MaxDistanceFromSpawn = Math.Max(bot.MaxDistanceFromSpawn, (float)Math.Sqrt(dx * dx + dz * dz));
                    await OpenVCO.Protocol.GameClock.Delay(_options.TickInterval, cancellationToken).ConfigureAwait(false);
                }
                client.Pump();
                bot.Status = cancellationToken.IsCancellationRequested ? BotStatus.Stopped : BotStatus.Failed;
                if (bot.Status == BotStatus.Failed) bot.Error = new InvalidOperationException("disconnected by the server");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                bot.Status = BotStatus.Stopped;
            }
            catch (Exception exception)
            {
                bot.Status = BotStatus.Failed;
                bot.Error = exception;
                Log?.Invoke($"[{bot.Name}] failed: {exception.Message}");
            }
            finally
            {
                if (botName.Length > 0) Behaviours.GreetingEtiquette.UnregisterBot(botName);
                client.Disconnect();
            }
        }
    }
}
