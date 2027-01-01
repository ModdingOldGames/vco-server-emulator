using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions.Handlers;

public sealed class LoginHandler : IMessageHandler
{
    /// <param name="id">&lt;see cref="ClientMsg.Login"/&gt;, or &lt;see cref="ClientMsg.BboLogin"/&gt; for the Bounty Bay Online 1.9 client.</param>
    public LoginHandler(ClientMsg id = ClientMsg.Login) => Id = id;

    public ClientMsg Id { get; }

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (Id == ClientMsg.BboLogin && !session.Context.Settings.AcceptBbo19)
        {
            Log.Warn(session.Tag, "Bounty Bay Online 1.9 login ignored (AcceptBbo19 is off)");
            return;
        }
        // Keyed by the decoded account name: the identity field carries stack bytes after the name (docs/protocol.md section 4).
        session.Account = AccountIdentity.KeyFromIdentityField(reader.Seek(2).ReadBytes(BetaCredentials.FieldSize));
        if (Id == ClientMsg.BboLogin)
            session.ClientVersion = ProtocolVersion.Bbo19;
        else if (!session.HandshakeReplied && session.Port == session.Context.Settings.GamePort)
            session.ClientVersion = ProtocolVersion.V070;
        List<CharacterRecord> characters = session.Context.Accounts.Characters(session.Account);
        session.IsBot = IsBotAccount(session, reader.Data);
        session.DrawsItemModels = ClientPackets.DrawsItemModels(reader.Data);
        session.OpensRooms = session.ShowsCamps = ClientPackets.OpensRooms(reader.Data);
        // the OpenVCO client names its language in the login tail (docs/i18n.md); the original clients send it empty
        session.Language = ClientPackets.LoginLanguage(reader.Data);
        ProvisionBot(session, reader.Data, characters);
        if (session.IsBot && characters.Count(character => BotLooks.Settle(character, session.Context.Data, session.Context.Settings.CharacterModels)) > 0) session.Context.Accounts.Save();
        // rig and base body follow the head's sex (CharacterSex); characters made with older creation tables are corrected
        if (characters.Count(character => CharacterSex.Repair(character, session.Context.Data.Creation)) > 0) session.Context.Accounts.Save();
        Log.Info(session.Tag, $"Login ({session.ClientVersion}), account key {session.Account}, {characters.Count} character(s)");
        session.Send(LoginPackets.CharacterList(characters, session.ClientVersion), "(login ok, character list)");
    }

    /// <summary>An account named with Bots.AccountPrefix (the playerbots' accounts).</summary>
    private static bool IsBotAccount(ClientSession session, byte[] message)
    {
        string prefix = session.Context.Settings.Bots.AccountPrefix;
        if (prefix.Length == 0 || message.Length < 2 + BetaCredentials.FieldSize) return false;
        return BetaCredentials.DecodeIdentity(message.AsSpan(2, BetaCredentials.FieldSize)).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Bots.AutoProvision: an account named with Bots.AccountPrefix (e.g. "ovbot01") that has no character yet gets one,
    /// named after the account (or Bots.CharacterNames[account]), so headless bots can enter the world without registration or character creation.
    /// </summary>
    private static void ProvisionBot(ClientSession session, byte[] message, List<CharacterRecord> characters)
    {
        BotSettings bots = session.Context.Settings.Bots;
        if (!bots.AutoProvision || bots.AccountPrefix.Length == 0 || characters.Count > 0 || message.Length < 2 + BetaCredentials.FieldSize) return;
        string account = BetaCredentials.DecodeIdentity(message.AsSpan(2, BetaCredentials.FieldSize));
        if (!account.StartsWith(bots.AccountPrefix, StringComparison.OrdinalIgnoreCase)) return;

        string wanted = bots.CharacterNames.TryGetValue(account, out string? named) && !string.IsNullOrWhiteSpace(named) ? named : account;
        string name = new(wanted.Where(letter => letter == '_' || char.IsAsciiLetterOrDigit(letter)).Take(ProtocolConstants.CharacterNameLength).ToArray());
        if (!CreateCharacterHandler.ValidName(name) || session.Context.Accounts.FindCharacter(name) != null)
        {
            Log.Warn(session.Tag, $"Bot account '{account}' not provisioned: character name '{name}' is invalid or taken");
            return;
        }
        CreationData creation = session.Context.Data.Creation;
        // a stable mix of men and women in both skin groups, picked by the account name (string hashes vary per process)
        int pick = account.ToLowerInvariant().Aggregate(17, (hash, letter) => unchecked(hash * 31 + letter)) & int.MaxValue;
        var settings = session.Context.Settings;
        int slot = int.TryParse(account.AsSpan(bots.AccountPrefix.Length), out int number) && number >= settings.PlayerBots.FirstIndex
            ? number - settings.PlayerBots.FirstIndex : pick % 10000;
        var look = CharacterModels.BalancedLook(settings.CharacterModels, creation, CharacterModels.PopulationSlots(settings) + slot, pick);
        CreationChoice role = look?.Role ?? creation.Roles[pick % creation.Roles.Count];
        List<CreationChoice> faces = creation.Faces.Where(face => face.Matches(role)).ToList();
        var bot = new CharacterRecord
        {
            Name = name,
            Role = role.Id,
            Face = (faces.Count > 0 ? faces[pick / creation.Roles.Count % faces.Count] : creation.FaceFor(role)).Id,
            Body = creation.BodyFor(role).Id,
            City = creation.Cities.Count > 0 ? creation.Cities[0] : 0,
        };
        // a stable pack pick too (same account, same model)
        bot.CharModel = look?.Model ?? CharacterModels.ForBot(session.Context.Settings.CharacterModels, CharacterSex.IsFemale(bot), new Random(pick));
        characters.Add(bot);
        session.Context.Accounts.Save();
        Log.Info(session.Tag, $"Provisioned bot account '{account}' with character '{name}'");
    }
}

public sealed class CreateInfoHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.RequestCreateInfo;

    public void Handle(ClientSession session, PacketReader reader)
        => session.Send(LoginPackets.CreateInfo(session.Context.Data.Creation), "(character creation tables)");
}

public sealed class CreateCharacterHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.CreateCharacter;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (session.Account.Length == 0 || session.InWorld) return;
        CreationData creation = session.Context.Data.Creation;

        string name = reader.Seek(2).ReadFixedString(32);
        byte[] choices = reader.ReadBytes(6);
        int skillCount = reader.ReadByte();
        var skills = new List<SkillEntry>();
        for (int i = 0; i < skillCount; i++)
            skills.Add(new SkillEntry { Id = reader.ReadByte(), Level = reader.ReadByte() });

        CreationChoice role = Pick(creation.Roles, choices[1]);
        CreationChoice face = Pick(creation.Faces, choices[2]);
        if (!face.Matches(role)) face = creation.FaceFor(role);
        CreationChoice body = creation.BodyFor(role);
        int city = creation.CityAt(choices[5]);

        List<CharacterRecord> characters = session.Context.Accounts.Characters(session.Account);
        LoginResult refusal = characters.Count >= ProtocolConstants.CharacterSlots ? LoginResult.CharacterDataError
            : !ValidName(name) ? LoginResult.IllegalName
            : session.Context.Accounts.FindCharacter(name) != null || session.Context.World.FindPlayer(name) != null ? LoginResult.NameInUse
            : LoginResult.None;
        if (refusal != LoginResult.None)
        {
            Log.Info(session.Tag, $"Refused to create character '{name}': {refusal}");
            session.Send(LoginPackets.Result((byte)refusal), $"(create refused: {refusal})");
            return;
        }
        var created = new CharacterRecord
        {
            Name = name,
            Role = role.Id,
            Face = face.Id,
            Body = body.Id,
            Hair = choices[3],
            HairColor = choices[4],
            City = city,
            Skills = skills,
            WeaponsAway = true, // a new captain does not run about with a drawn sword (docs/design/sheathing.md)
        };
        CharacterSex.Repair(created, creation);
        Nations.EnsureStart(created, session.Context.Data.Rules.Nobility);
        characters.Add(created);
        session.Context.Accounts.Save();
        Log.Info(session.Tag, $"Created character '{name}' (role {role.Id}, face {face.Id}, city {city})");
        session.Send(LoginPackets.CharacterList(characters, session.ClientVersion), "(character list after create)");
    }

    public static bool ValidName(string name)
        => name.Length is >= 1 and <= ProtocolConstants.CharacterNameLength
            && name.All(letter => letter == '_' || char.IsAsciiLetterOrDigit(letter));

    private static CreationChoice Pick(List<CreationChoice> table, int index) => index < table.Count ? table[index] : table[0];
}

public sealed class DeleteCharacterHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.DeleteCharacter;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (session.Account.Length == 0 || session.InWorld) return;
        string name = reader.Seek(2).ReadFixedString(32);
        List<CharacterRecord> characters = session.Context.Accounts.Characters(session.Account);
        LoginResult refusal = !characters.Any(character => character.Name == name) ? LoginResult.CharacterDataError
            : session.Context.World.FindPlayer(name) != null ? LoginResult.DeleteProtected
            : LoginResult.None;
        if (refusal != LoginResult.None)
        {
            Log.Info(session.Tag, $"Refused to delete character '{name}': {refusal}");
            session.Send(LoginPackets.Result((byte)refusal), $"(delete refused: {refusal})");
            return;
        }
        characters.RemoveAll(character => character.Name == name);
        session.Context.Accounts.Save();
        Log.Info(session.Tag, $"Deleted character '{name}'");
        session.Send(LoginPackets.CharacterList(characters, session.ClientVersion), "(character list after delete)");
    }
}

public sealed class LeaveCharacterScreenHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.LeaveCharacterScreen;

    public void Handle(ClientSession session, PacketReader reader)
        => Log.Info(session.Tag, "Left the character screen");
}

public sealed class EnterWorldHandler : IMessageHandler
{
    public const string BotPrefix = "bot";

    public ClientMsg Id => ClientMsg.EnterWorld;

    public void Handle(ClientSession session, PacketReader reader)
    {
        if (session.InWorld) return;
        string account = reader.Seek(0x12).ReadFixedString(32);
        int slot = reader.Seek(0x32).ReadByte();
        CreationData creation = session.Context.Data.Creation;

        // the hosted bots enter without a login; whoever logged in is a player, whatever the account is called ("bottest" was taken for
        // a bot: nothing saved, and its team did not dissolve when it left)
        if (session.Account.Length == 0 && account.StartsWith(BotPrefix, StringComparison.Ordinal))
        {
            session.IsBot = true;
            var settings = session.Context.Settings;
            (CreationChoice Role, string Model)? look = null;
            if (settings.CharacterModels.BalancedFemalePercent != null)
            {
                var names = session.Context.Data.Bots.Names;
                string name = account[BotPrefix.Length..];
                int index = names.IndexOf(name);
                if (index < 0 && !int.TryParse(name.AsSpan(name.TrimEnd("0123456789".ToCharArray()).Length), out index)) index = 0;
                look = CharacterModels.BalancedLook(settings.CharacterModels, creation, CharacterModels.DirectorStart(settings) + index, index);
            }
            session.BeginWorld(BotLooks.Hosted(account, session.Context.Data, settings.CharacterModels, look), persistent: false);
            return;
        }

        List<CharacterRecord> characters = session.Account.Length > 0 ? session.Context.Accounts.Characters(session.Account) : [];
        if (slot < characters.Count)
        {
            session.BeginWorld(characters[slot], persistent: true);
        }
        else
        {
            Log.Warn(session.Tag, $"Enter world with empty slot {slot} (account '{account}'), using a temporary character");
            session.BeginWorld(new CharacterRecord { Face = creation.Faces[0].Id, Body = creation.Bodies[0].Id }, persistent: false);
        }
    }
}
