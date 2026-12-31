using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Protocol;

namespace OpenVCO.Client.World
{
    /// <summary>An item container ("view"): bags, equipment, shop, cargo, trade windows...</summary>
    public sealed class ItemView
    {
        internal ItemView(int id) => Id = id;

        public int Id { get; }
        public int Capacity { get; internal set; }
        public Dictionary<int, Dictionary<string, object>> Items { get; } = new Dictionary<int, Dictionary<string, object>>();
        public Dictionary<string, object> Properties { get; } = new Dictionary<string, object>();
    }

    /// <summary>A client table (skills, shortcuts, friends, quests, mail...) announced by 0x22 and filled by 0x23/0x25.</summary>
    public sealed class ClientTable
    {
        internal ClientTable(TableDefinition definition) => Definition = definition;

        public TableDefinition Definition { get; }
        public string Name => Definition.Name;
        public List<object[]> Rows { get; } = new List<object[]>();

        public int ColumnIndex(string column) => Array.FindIndex(Definition.Columns, c => c.Name == column);
    }

    public enum ChatKind
    {
        Say,
        Channel,
        Whisper,
        Service,
    }

    public sealed record ChatLine(ChatKind Kind, int Channel, int SpeakerId, string Speaker, string Title, string Text);

    /// <summary>
    /// Client-side model of the world, updated only from <see cref="GameClient.Pump"/> (single-threaded; read it from the same
    /// thread that pumps).
    /// </summary>
    public sealed class WorldState
    {
        private readonly Dictionary<int, Entity> _entities = new Dictionary<int, Entity>();

        public int SceneId { get; internal set; }

        /// <summary>Scene properties from 0x0c (Hour, WeatherType, WindLevel, Year, Month, Day, CityName...).</summary>
        public Dictionary<string, object> SceneProperties { get; } = new Dictionary<string, object>();

        /// <summary>The city's weather spells (scene property CityWeather), times relative to <see cref="WeatherReadAt"/>; null
        /// where a scene has none (the world map, islands, instances, a server without it).</summary>
        public IReadOnlyList<WeatherSpell>? Weather { get; private set; }

        /// <summary>GameClock.Seconds when <see cref="Weather"/> arrived.</summary>
        public double WeatherReadAt { get; private set; }

        /// <summary>The city's weather now (fair where there is none).</summary>
        public WeatherNow WeatherNow => Weather == null ? new WeatherNow { RainIn = -1f } : WeatherSpells.At(Weather, GameClock.Seconds - WeatherReadAt);

        internal void ReadWeather()
        {
            Weather = WeatherSpells.Read(SceneText("CityWeather"));
            WeatherReadAt = GameClock.Seconds;
        }

        /// <summary>The player (object id 1). Exists from the first own-properties message, kept across scenes.</summary>
        public Entity Self { get; } = new Entity(ProtocolConstants.SelfObjectId);

        public IReadOnlyDictionary<int, Entity> Entities => _entities;

        public Dictionary<int, ItemView> Views { get; } = new Dictionary<int, ItemView>();

        public Dictionary<int, ClientTable> Tables { get; } = new Dictionary<int, ClientTable>();

        /// <summary>wn_3dwnd text tables (ut/dt/ct script verbs), per owner object; table 10 = buffs.</summary>
        public TextTables TextTables { get; } = new TextTables();

        /// <summary>Recent chat (newest last, bounded by <see cref="ChatHistoryLimit"/>).</summary>
        public List<ChatLine> Chat { get; } = new List<ChatLine>();

        public int ChatHistoryLimit { get; set; } = 200;

        public NpcDialogueMessage? Dialogue { get; internal set; }

        public bool InScene => SceneId != 0;

        public IEnumerable<Entity> Players => Where(EntityCategory.Player);

        public IEnumerable<Entity> Npcs => Where(EntityCategory.Npc);

        /// <summary>Those with a creature's model; for everybody one may fight see <see cref="Foes"/>.</summary>
        public IEnumerable<Entity> Monsters => Where(EntityCategory.Monster);

        /// <summary>Every monster to fight, whatever it looks like (<see cref="Entity.IsFoe"/>).</summary>
        public IEnumerable<Entity> Foes
        {
            get
            {
                foreach (Entity entity in _entities.Values)
                    if (entity.IsFoe) yield return entity;
            }
        }

        public ClientTable? Table(string name)
        {
            foreach (ClientTable table in Tables.Values) if (table.Name == name) return table;
            return null;
        }

        public ItemView? View(int id) => Views.TryGetValue(id, out ItemView? view) ? view : null;

        public Entity? Find(int id)
        {
            if (id == ProtocolConstants.SelfObjectId) return Self;
            return _entities.TryGetValue(id, out Entity? entity) ? entity : null;
        }

        public Entity? FindByName(string name)
        {
            foreach (Entity entity in _entities.Values)
                if (string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase)) return entity;
            return null;
        }

        /// <summary>Nearest entity of a category to the player's current position.</summary>
        public Entity? Nearest(EntityCategory category, double now)
        {
            (float x, float z) = Self.PositionAt(now);
            Entity? best = null;
            float bestDistance = float.MaxValue;
            foreach (Entity entity in Where(category))
            {
                (float ex, float ez) = entity.PositionAt(now);
                float d = (ex - x) * (ex - x) + (ez - z) * (ez - z);
                if (d < bestDistance)
                {
                    best = entity;
                    bestDistance = d;
                }
            }
            return best;
        }

        public string SceneText(string name)
            => SceneProperties.TryGetValue(name, out object? value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";

        private IEnumerable<Entity> Where(EntityCategory category)
        {
            foreach (Entity entity in _entities.Values)
                if (entity.Category == category) yield return entity;
        }

        internal Entity GetOrAdd(int id, out bool added)
        {
            added = false;
            if (id == ProtocolConstants.SelfObjectId) return Self;
            if (!_entities.TryGetValue(id, out Entity? entity))
            {
                entity = new Entity(id);
                _entities[id] = entity;
                added = true;
            }
            return entity;
        }

        internal bool Remove(int id, out Entity? entity) => _entities.Remove(id, out entity);

        internal void ClearScene()
        {
            _entities.Clear();
            TextTables.ClearOthers();
            Dialogue = null;
        }

        internal void AddChat(ChatLine line)
        {
            Chat.Add(line);
            if (Chat.Count > ChatHistoryLimit) Chat.RemoveRange(0, Chat.Count - ChatHistoryLimit);
        }
    }
}
