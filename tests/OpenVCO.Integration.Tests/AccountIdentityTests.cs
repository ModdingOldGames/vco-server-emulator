using System.Text;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Accounts are keyed by the decoded account name (docs/protocol.md section 4 "Account identity"): the 0.70 client's
/// identity field changed with the server label of its account box, so a relog under another label opened a new, empty
/// account. The same name must reach the same characters from 0.70, 1.21 and the headless client of either version.
/// </summary>
[Collection("server")]
public sealed class AccountIdentityTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public AccountIdentityTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameClient NewClient(string account, ProtocolVersion version, string? label) => new(new GameClientOptions
    {
        Host = "127.0.0.1",
        ListPort = _fixture.Server!.ListPort,
        Account = account,
        Password = "secret",
        ClientVersion = version,
        IdentityTail = label == null ? null : Encoding.ASCII.GetBytes(label),
    });

    private async Task<List<string>> CharactersOf(string account, ProtocolVersion version, string? label)
    {
        using GameClient client = NewClient(account, version, label);
        await client.ConnectAsync();
        CharacterListMessage list = await client.LoginAsync();
        return list.Slots.Where(slot => slot != null).Select(slot => slot!.Name).ToList();
    }

    [ClientInstallFact]
    public async Task The_same_name_reaches_the_same_characters_from_every_client_and_server_label()
    {
        // 0.70 under one server label: create a character, enter the world, quit.
        using (GameClient first = NewClient("IdKeeper", ProtocolVersion.V070, "Telecommunication > NA_HH"))
        {
            await first.ConnectAsync();
            Assert.Equal(0, (await first.LoginAsync()).Count);
            await first.RequestCreateInfoAsync();
            await first.CreateCharacterAsync(new CharacterCreation { Name = "IdKeeperOne" });
            await first.EnterWorldAsync(0);
            Assert.True(await first.PumpUntilAsync(() => first.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not placed");
        }
        await Task.Delay(500);

        var seen = new List<(string How, List<string> Names)>
        {
            ("0.70, label Localhost", await CharactersOf("IdKeeper", ProtocolVersion.V070, "Localhost")),
            ("0.70, label NA_HH again, upper case", await CharactersOf("IDKEEPER", ProtocolVersion.V070, "Telecommunication > NA_HH")),
            ("1.21 with stack bytes", await CharactersOf("idkeeper", ProtocolVersion.Beta121, "\u0094\u00d3\u001a")),
            ("headless V070", await CharactersOf("IdKeeper", ProtocolVersion.V070, null)),
            ("headless Beta121", await CharactersOf("IdKeeper", ProtocolVersion.Beta121, null)),
        };
        foreach ((string how, List<string> names) in seen)
        {
            _output.WriteLine($"{how}: {string.Join(", ", names)}");
            Assert.Equal(new[] { "IdKeeperOne" }, names);
        }
        Assert.Single(_fixture.Server!.Context.Accounts.Characters("idkeeper"));
    }

    [Fact]
    public void Split_legacy_accounts_are_merged_by_name_and_the_file_is_backed_up()
    {
        static string Noisy(string name, params byte[] tail) => Convert.ToHexString(BetaCredentials.EncodeIdentity(name, tail), 0, 16).ToLowerInvariant();
        static AccountRecord With(params string[] names) => new() { Characters = names.Select(n => new CharacterRecord { Name = n }).ToList() };
        var stored = new Dictionary<string, AccountRecord>
        {
            // The live 0.70 case: one account opened under three server labels (Finor, an empty one, Finox).
            [Noisy("finala1", 1, 2, 3)] = With("Finor"),
            [Noisy("finala1", 9, 9)] = With(),
            [Noisy("FinalA1", 7)] = With("Finox"),
            // Three filled records cannot share two slots: the biggest takes the name, the rest keep their old keys.
            [Noisy("crowded", 1)] = With("CrowdA", "CrowdB"),
            [Noisy("crowded", 2)] = With("CrowdC"),
            // A zero-padded headless key of a long name moves at its next login.
            [AccountIdentity.LegacyKey("averylongaccount1")] = With("LongName"),
            ["alreadynamed"] = With("Named"),
        };
        var backend = new MemoryBackend(stored);
        var repository = new AccountRepository(backend);

        Assert.Equal(1, backend.Backups);
        Assert.Equal(new[] { "Finor", "Finox" }, repository.Characters("finala1").Select(c => c.Name).OrderBy(n => n));
        Assert.Equal(new[] { "CrowdA", "CrowdB" }, repository.Characters("crowded").Select(c => c.Name));
        Assert.True(backend.Saved!.ContainsKey(Noisy("crowded", 2)), "ambiguous record was not kept under its old key");
        Assert.Equal("Named", repository.Characters("alreadynamed")[0].Name);
        Assert.Equal("LongName", repository.Characters("averylongaccount1")[0].Name);
        Assert.False(backend.Saved!.ContainsKey(AccountIdentity.LegacyKey("averylongaccount1")));
        Assert.Equal(7, repository.AllCharacters().Count);

        // A second start finds nothing to migrate and makes no new backup.
        _ = new AccountRepository(new MemoryBackend(backend.Saved!));
        var again = new MemoryBackend(backend.Saved!);
        _ = new AccountRepository(again);
        Assert.Equal(0, again.Backups);
    }

    private sealed class MemoryBackend : IAccountBackend
    {
        private readonly Dictionary<string, AccountRecord> _initial;

        public MemoryBackend(Dictionary<string, AccountRecord> initial) => _initial = initial;

        public int Backups { get; private set; }

        public Dictionary<string, AccountRecord>? Saved { get; private set; }

        public Dictionary<string, AccountRecord> Load() => new(_initial);

        public void Save(Dictionary<string, AccountRecord> accounts) => Saved = new Dictionary<string, AccountRecord>(accounts);

        public void Backup(string tag) => Backups++;
    }
}
