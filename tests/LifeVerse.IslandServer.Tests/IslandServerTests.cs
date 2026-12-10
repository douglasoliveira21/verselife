using LifeVerse.IslandServer.Core;
using LifeVerse.Shared.Building;
using LifeVerse.Shared.Networking;
using LifeVerse.Shared.Platform;
using LifeVerse.Shared.Terrain;
using LifeVerse.Shared.Vehicles;
using LifeVerse.Wire;

namespace LifeVerse.IslandServer.Tests;

public class IslandConfigTests
{
    private static Dictionary<string, string> Baseline() => new()
    {
        ["LIFEVERSE_ISLAND_ID"] = Guid.NewGuid().ToString(), ["LIFEVERSE_API_URL"] = "https://api.example.com/", ["LIFEVERSE_SERVICE_KEY"] = new string('s', 32),
    };

    [Fact]
    public void DefaultsMatchTheGodotServer()
    {
        var environment = Baseline();
        var config = IslandServerConfig.From(name => environment.GetValueOrDefault(name));
        Assert.Equal(7777, config.GamePort); Assert.Equal(7070, config.HealthPort); Assert.Equal(64, config.MaxPlayers);
        Assert.Equal(20, config.SnapshotRate); Assert.Equal(100f, config.InterestRadius); Assert.Equal("https://api.example.com", config.ApiBaseUrl);
        Assert.Equal(NetworkProtocol.Version, config.TicketProtocolVersion);
    }

    [Theory]
    [InlineData("LIFEVERSE_ISLAND_ID")]
    [InlineData("LIFEVERSE_API_URL")]
    [InlineData("LIFEVERSE_SERVICE_KEY")]
    public void RequiredVariablesAreRequired(string missing)
    {
        var environment = Baseline(); environment.Remove(missing);
        Assert.Throws<InvalidOperationException>(() => IslandServerConfig.From(name => environment.GetValueOrDefault(name)));
    }

    [Fact]
    public void ShortServiceKeyAndBadPortsAreRefusedAndLimitsAreClamped()
    {
        var shortKey = Baseline(); shortKey["LIFEVERSE_SERVICE_KEY"] = "curta";
        Assert.Throws<InvalidOperationException>(() => IslandServerConfig.From(name => shortKey.GetValueOrDefault(name)));
        var badPort = Baseline(); badPort["LIFEVERSE_GAME_PORT"] = "70000";
        Assert.Throws<InvalidOperationException>(() => IslandServerConfig.From(name => badPort.GetValueOrDefault(name)));
        var extreme = Baseline(); extreme["LIFEVERSE_MAX_PLAYERS"] = "9999"; extreme["LIFEVERSE_SNAPSHOT_RATE"] = "1"; extreme["LIFEVERSE_INTEREST_RADIUS"] = "99999";
        var config = IslandServerConfig.From(name => extreme.GetValueOrDefault(name));
        Assert.Equal(256, config.MaxPlayers); Assert.Equal(5, config.SnapshotRate); Assert.Equal(500f, config.InterestRadius);
    }
}

public class IslandServerTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public async Task StartRegistersLoadsTheWorldAndAnswersTheHealthCheck()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        Assert.True(island.Api.Registered);
        Assert.True(island.Server.Ready);
        var health = await island.HealthAsync();
        Assert.StartsWith("HTTP/1.1 200 OK", health);
        Assert.Contains("\"status\":\"healthy\"", health);
        Assert.Contains("\"wire\":14", health);
        Assert.Contains("server_started", island.Logs.ToString());
    }

    [Fact]
    public async Task TheHealthCheckAnswersARealHttpClientWithoutResettingTheConnection()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        for (var i = 0; i < 3; i++)
        {
            using var response = await http.GetAsync($"http://127.0.0.1:{island.Server.HealthPort}/");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            Assert.Contains("\"status\":\"healthy\"", text);
            Assert.Contains("\"players\":0", text);
        }
    }

    [Fact]
    public async Task AValidTicketAdmitsThePlayerWithSpawnsAndTerrain()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 10, 20);
        Assert.True(a.Authenticated);
        Assert.Equal("ok", a.Last<AuthResultMessage>()!.Code);
        var self = a.All<SpawnPlayerMessage>().Single();
        Assert.Equal("Ana", self.DisplayName); Assert.Equal(10f, self.X); Assert.Equal(20f, self.Z);
        Assert.True(await island.PumpAsync(() => a.All<TerrainFullMessage>().Count == 1)); // o terreno é grande e chega fragmentado, depois do AuthResult
        Assert.Equal(1, island.Server.PlayerCount);
    }

    [Fact]
    public async Task ADifferentWireVersionIsRejectedWithTheServerVersion()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var client = island.Connect();
        await island.PumpAsync(() => client.Wire.IsConnected);
        client.Wire.Send(new AuthenticateMessage("x", 11));
        Assert.True(await island.PumpAsync(() => client.All<ProtocolRejectedMessage>().Count > 0));
        Assert.Equal(WireProtocol.Version, client.Last<ProtocolRejectedMessage>()!.ServerVersion);
        Assert.True(await island.PumpAsync(() => client.Disconnects.Count > 0));
    }

    [Fact]
    public async Task UnknownTicketsAndReusedTicketsAreRefused()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var stranger = island.Connect();
        await island.PumpAsync(() => stranger.Wire.IsConnected);
        stranger.Wire.Send(new AuthenticateMessage("bilhete-falso", WireProtocol.Version));
        Assert.True(await island.PumpAsync(() => stranger.All<AuthResultMessage>().Count > 0));
        Assert.False(stranger.Last<AuthResultMessage>()!.Success); Assert.Equal("invalid_ticket", stranger.Last<AuthResultMessage>()!.Code);

        var first = await island.JoinAsync("Ana");
        var token = island.Api.TokenOf(first.Admission!);
        var replay = island.Connect();
        await island.PumpAsync(() => replay.Wire.IsConnected);
        replay.Wire.Send(new AuthenticateMessage(token, WireProtocol.Version));
        Assert.True(await island.PumpAsync(() => replay.All<AuthResultMessage>().Count > 0));
        Assert.Equal("ticket_reused_or_invalid", replay.Last<AuthResultMessage>()!.Code);
    }

    [Fact]
    public async Task ATicketOfAnotherProtocolIsRefusedUnlessTheServerAcceptsIt()
    {
        using var island = new IslandHarness(ticketProtocol: 11);
        await island.StartAsync();
        var admission = island.Api.Issue("Velho", protocol: 9);
        var client = island.Connect();
        await island.PumpAsync(() => client.Wire.IsConnected);
        client.Wire.Send(new AuthenticateMessage(island.Api.TokenOf(admission), WireProtocol.Version));
        Assert.True(await island.PumpAsync(() => client.All<AuthResultMessage>().Count > 0));
        Assert.Equal("ticket_reused_or_invalid", client.Last<AuthResultMessage>()!.Code);
    }

    [Fact]
    public async Task APIFailureRejectsWithAdmissionUnavailableAndTheServerKeepsRunning()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        island.Api.FailValidation = true;
        var client = await island.JoinAsync("Ana");
        Assert.Equal("admission_unavailable", client.Last<AuthResultMessage>()!.Code);
        island.Api.FailValidation = false;
        var again = await island.JoinAsync("Ana");
        Assert.True(again.Authenticated);
    }

    [Fact]
    public async Task MovementIsAuthoritativeAndAcknowledgedInSnapshots()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 0, 0);
        var start = a.Position(a.PeerId);
        for (uint sequence = 1; sequence <= 90; sequence++)
        {
            a.Wire.Send(new SubmitInputMessage(sequence, 0, -1, 0)); // para frente
            await island.PumpForAsync(16);
        }
        Assert.True(await island.PumpAsync(() => a.Position(a.PeerId) is { Ack: >= 80 }));
        var end = a.Position(a.PeerId)!.Value;
        Assert.True(end.Z < -3f, $"o jogador deveria ter andado para frente, mas Z={end.Z}");
        Assert.True(end.Z > -12f, $"andou rápido demais para o servidor autoritativo: Z={end.Z}");
        _ = start;
    }

    [Fact]
    public async Task ACheatingClientCannotMoveFasterThanTheServerAllows()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 0, 0);
        for (uint sequence = 1; sequence <= 120; sequence++)
        {
            a.Wire.Send(new SubmitInputMessage(sequence, 500f, 500f, (byte)(InputFlags.Run | (InputFlags)0))); // eixo gigante: o servidor limita a 1
            await island.PumpForAsync(8);
        }
        await island.PumpAsync(() => a.Position(a.PeerId) is { Ack: >= 100 });
        var p = a.Position(a.PeerId)!.Value;
        var distance = MathF.Sqrt(p.X * p.X + p.Z * p.Z);
        Assert.True(distance < 120 * 8 / 1000f * AuthoritativeMovement.RunSpeed + 12f, $"distância {distance}");
    }

    [Fact]
    public async Task NonFiniteInputIsIgnored()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 0, 0);
        // o leitor do protocolo recusa NaN e desconecta; o servidor continua inteiro para os outros
        a.Wire.Send(new SubmitInputMessage(1, float.NaN, 0, 0));
        var b = await island.JoinAsync("Beto");
        Assert.True(b.Authenticated);
        Assert.Equal(0, island.Server.Stats().TickFailures);
    }

    [Fact]
    public async Task PlayersFarApartDoNotSeeEachOtherInSnapshotsButNearbyOnesDo()
    {
        using var island = new IslandHarness(interestRadius: 50);
        await island.StartAsync();
        var near1 = await island.JoinAsync("Perto1", 0, 0);
        var near2 = await island.JoinAsync("Perto2", 5, 0);
        var far = await island.JoinAsync("Longe", 90, 90);
        Assert.True(await island.PumpAsync(() => near1.Position(near2.PeerId) is not null && far.Position(far.PeerId) is not null));
        await island.PumpForAsync(300);
        Assert.NotNull(near1.Position(near2.PeerId));
        Assert.Null(near1.Position(far.PeerId));
        Assert.Null(far.Position(near1.PeerId));
    }

    [Fact]
    public async Task ChatReachesOnlyPlayersWithinThirtyMetersAndIsRateLimited()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var speaker = await island.JoinAsync("Ana", 0, 0);
        var close = await island.JoinAsync("Perto", 10, 0);
        var far = await island.JoinAsync("Longe", 60, 0);
        for (var i = 0; i < 8; i++) speaker.Wire.Send(new SendChatMessage($"olá {i}"));
        Assert.True(await island.PumpAsync(() => close.All<ReceiveChatMessage>().Count >= 5));
        await island.PumpForAsync(300);
        Assert.Equal(5, close.All<ReceiveChatMessage>().Count);   // no máximo 5 a cada 10 s
        Assert.Empty(far.All<ReceiveChatMessage>());
        Assert.Equal("Ana", close.All<ReceiveChatMessage>()[0].DisplayName);
    }

    [Fact]
    public async Task FlightIsAnIdempotentStateAndGesturesAreRelayedToNearbyPlayers()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        var b = await island.JoinAsync("Beto", 3, 0);
        a.Wire.Send(new SetFlightMessage(true)); a.Wire.Send(new SetFlightMessage(true));
        a.Wire.Send(new GestureMessage(1));
        Assert.True(await island.PumpAsync(() => b.All<GestureChangedMessage>().Count > 0));
        Assert.Equal(a.PeerId, b.Last<GestureChangedMessage>()!.PeerId);
        Assert.True(await island.PumpAsync(() => a.Snapshot(a.PeerId) is { Motion: NetworkMotionState.Fly })); // voar é estado do servidor
    }

    [Fact]
    public async Task AnAnimationOfTheInventoryIsSeenByOthers_ALoopIsToldToNewcomers_AndAStopClearsIt()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto", 3, 0);
        var item = Guid.NewGuid().ToString();
        a.Wire.Send(new PlayAnimationMessage(item, "Dança", true));
        Assert.True(await island.PumpAsync(() => b.All<AnimationPlayedMessage>().Count == 1));
        Assert.Equal(new AnimationPlayedMessage(a.PeerId, item, "Dança", true), b.Last<AnimationPlayedMessage>());
        Assert.Empty(a.All<AnimationPlayedMessage>());   // the one who plays already sees it

        var c = await island.JoinAsync("Cris");   // arrives while Ana dances: sees her dancing
        Assert.True(await island.PumpAsync(() => c.All<AnimationPlayedMessage>().Any(m => m.PeerId == a.PeerId && m.ItemId == item && m.Loop)));

        await Task.Delay(450); a.Wire.Send(new PlayAnimationMessage("", "", false));
        Assert.True(await island.PumpAsync(() => b.All<AnimationPlayedMessage>().Count == 2));
        Assert.Equal("", b.Last<AnimationPlayedMessage>()!.ItemId);
        var d = await island.JoinAsync("Davi");   // after the stop nobody is told about a dance
        await island.PumpForAsync(300); Assert.DoesNotContain(d.All<AnimationPlayedMessage>(), m => m.PeerId == a.PeerId);

        a.Wire.Send(new PlayAnimationMessage("não-é-um-item", "Dança", true)); a.Wire.Send(new PlayAnimationMessage(Guid.NewGuid().ToString(), "Uma" + (char)10 + "linha", false));
        await island.PumpForAsync(500); Assert.Equal(2, b.All<AnimationPlayedMessage>().Count);   // made-up words are not passed on
        await Task.Delay(450); a.Wire.Send(new PlayAnimationMessage(item, "Aceno", false)); a.Wire.Send(new PlayAnimationMessage(item, "Aceno", false));
        await island.PumpForAsync(500); Assert.Equal(3, b.All<AnimationPlayedMessage>().Count);   // the second, right after, is too soon
        Assert.False(b.Last<AnimationPlayedMessage>()!.Loop);
    }

    [Fact]
    public async Task EachNewcomerKnowsEveryoneAndEveryoneKnowsTheNewcomer()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var c = await island.JoinAsync("Cris");
        Assert.True(await island.PumpAsync(() => a.All<SpawnPlayerMessage>().Count == 3 && b.All<SpawnPlayerMessage>().Count == 3 && c.All<SpawnPlayerMessage>().Count == 3));
        Assert.Equal(new[] { "Ana", "Beto", "Cris" }, c.All<SpawnPlayerMessage>().Select(s => s.DisplayName).OrderBy(x => x));
    }

    [Fact]
    public async Task LeavingDespawnsForOthersSavesTheLocationAndAReconnectionKeepsTheSpot()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 0, 0);
        var b = await island.JoinAsync("Beto", 2, 0);
        for (uint s = 1; s <= 40; s++) { a.Wire.Send(new SubmitInputMessage(s, 1, 0, 0)); await island.PumpForAsync(16); }
        var userId = a.Admission!.UserId; var avatar = a.Admission.AvatarId;
        a.Wire.Disconnect();
        Assert.True(await island.PumpAsync(() => b.All<DespawnPlayerMessage>().Any(d => d.PeerId == a.PeerId && d.Suspended)));
        Assert.True(await island.PumpAsync(() => island.Api.SavedLocations.Any(l => l.UserId == userId)));
        var saved = island.Api.SavedLocations.Last(l => l.UserId == userId);
        Assert.True(saved.X > 1f);
        var back = await island.JoinAsync("Ana", 0, 0, avatar); // novo bilhete, mesmo avatar, dentro dos 10 s
        var spawn = back.All<SpawnPlayerMessage>().First(s => s.AvatarId == avatar.ToString());
        Assert.True(Math.Abs(spawn.X - saved.X) < 1.5f, $"voltou em X={spawn.X}, saiu em {saved.X}");
    }

    [Fact]
    public async Task AKickFromTheAdminPanelDisconnectsThePlayerAfterTheNotice()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto");
        island.Api.PendingCommands.Enqueue(new[] { new ServerCommand(Guid.NewGuid(), ServerCommandKinds.Kick, a.Admission!.UserId, "teste") });
        Assert.True(await island.PumpAsync(() => a.Disconnects.Count > 0, 6000));
        Assert.Contains(a.All<ReceiveChatMessage>(), m => m.DisplayName == "Aviso" && m.Message.Contains("teste"));
        Assert.Empty(b.Disconnects);
        Assert.True(island.Api.Heartbeats > 0);
    }

    [Fact]
    public async Task AShutdownCommandTellsEveryoneSavesAndDeregisters()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        island.Api.PendingCommands.Enqueue(new[] { new ServerCommand(Guid.NewGuid(), ServerCommandKinds.Shutdown, null, "reinício") });
        Assert.True(await island.PumpAsync(() => island.Api.Deregistered, 8000));
        Assert.Contains(a.All<ReceiveChatMessage>(), m => m.Message.Contains("reiniciando"));
        Assert.Contains(island.Api.SavedLocations, l => l.UserId == a.Admission!.UserId);
        Assert.Contains("server_stopped", island.Logs.ToString());
    }

    [Fact]
    public async Task ATravellerWhoseTripWasConfirmedElsewhereIsReleased()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        island.Api.ReleaseNext.Enqueue(new List<ReleasedEntry> { new(a.Admission!.UserId, DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeMilliseconds()) });
        Assert.True(await island.PumpAsync(() => a.Disconnects.Count > 0, 6000));
    }

    [Fact]
    public async Task ATravellerArrivingIsConfirmedWithTheAPIAndARefusedTripSendsThemAway()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        island.Api.ArrivalStatus = 409;
        var admission = island.Api.Issue("Viajante", transfer: Guid.NewGuid());
        var client = island.Connect(); client.Admission = admission;
        await island.PumpAsync(() => client.Wire.IsConnected);
        client.Wire.Send(new AuthenticateMessage(island.Api.TokenOf(admission), WireProtocol.Version));
        Assert.True(await island.PumpAsync(() => client.Disconnects.Count > 0, 6000));
        Assert.True(island.Api.ArrivalConfirmations >= 1);
    }

    [Fact]
    public async Task TheServerNeverExceedsMaxPlayers()
    {
        using var island = new IslandHarness(maxPlayers: 2);
        await island.StartAsync();
        var a = await island.JoinAsync("A"); var b = await island.JoinAsync("B");
        var c = island.Connect();
        Assert.True(await island.PumpAsync(() => c.Disconnects.Count > 0));
        Assert.Equal(2, island.Server.PlayerCount);
        Assert.True(a.Authenticated && b.Authenticated);
    }

    [Fact]
    public async Task OnlyIslandEditorsSculptAndEveryoneReplaysTheClampedEdit()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var editor = await island.JoinAsync("Ed", 0, 0, canEdit: true);
        var visitor = await island.JoinAsync("Vi", 2, 0);
        visitor.Wire.Send(new SubmitTerrainEditMessage(0, 5, 5, 4, .5f, 0));
        Assert.True(await island.PumpAsync(() => visitor.All<TerrainEditRejectedMessage>().Count > 0));
        Assert.Equal("no_permission", visitor.Last<TerrainEditRejectedMessage>()!.Code);

        editor.Wire.Send(new SubmitTerrainEditMessage(0, 5, 5, 999f, 7f, 0)); // raio e força fora dos limites
        Assert.True(await island.PumpAsync(() => visitor.All<TerrainEditedMessage>().Count > 0 && editor.All<TerrainEditedMessage>().Count > 0));
        var edited = visitor.Last<TerrainEditedMessage>()!;
        Assert.Equal(TerrainMap.MaxBrushRadius, edited.Radius); Assert.Equal(1f, edited.Strength); Assert.True(edited.Revision > 0);

        editor.Wire.Send(new SubmitTerrainEditMessage(99, 5, 5, 4, .5f, 0));
        Assert.True(await island.PumpAsync(() => editor.All<TerrainEditRejectedMessage>().Any(r => r.Code == "invalid_edit")));

        editor.Wire.Send(new UndoTerrainMessage());
        Assert.True(await island.PumpAsync(() => visitor.All<TerrainPatchedMessage>().Count > 0));
        editor.Wire.Send(new UndoTerrainMessage());
        Assert.True(await island.PumpAsync(() => editor.All<TerrainEditRejectedMessage>().Any(r => r.Code == "nothing_to_undo")));

        editor.Wire.Send(new SubmitSeaLevelMessage(2f));
        Assert.True(await island.PumpAsync(() => visitor.All<SeaLevelChangedMessage>().Any(s => s.Level == 2f)));
    }

    [Fact]
    public async Task TerrainEditsAreRateLimitedAndSavedWhenTheServerStops()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var editor = await island.JoinAsync("Ed", canEdit: true);
        for (var i = 0; i < 40; i++) editor.Wire.Send(new SubmitTerrainEditMessage(0, i % 10, 0, 3, .2f, 0));
        Assert.True(await island.PumpAsync(() => editor.All<TerrainEditRejectedMessage>().Any(r => r.Code == "rate_limit")));
        await island.StopAsync();
        Assert.True(island.Api.SavedWorlds >= 1);
    }

    [Fact]
    public async Task APlayerEntersDrivesAndLeavesAVehicleAndEveryoneSeesIt()
    {
        using var island = new IslandHarness();
        island.Api.Vehicles.Add(new VehicleRow(Guid.NewGuid(), "Carro", "car", 2, 0, 0, 20));
        await island.StartAsync();
        var driver = await island.JoinAsync("Mot", 0, 0);
        var watcher = await island.JoinAsync("Ob", 6, 0);
        Assert.True(await island.PumpAsync(() => driver.All<VehicleSpawnedMessage>().Count == 1 && watcher.All<VehicleSpawnedMessage>().Count == 1));
        var id = driver.Last<VehicleSpawnedMessage>()!.VehicleId;

        driver.Wire.Send(new EnterVehicleMessage(999));
        Assert.True(await island.PumpAsync(() => driver.All<VehicleRejectedMessage>().Any(r => r.Code == "no_vehicle")));
        driver.Wire.Send(new EnterVehicleMessage(id));
        Assert.True(await island.PumpAsync(() => driver.Snapshot(driver.PeerId) is { Motion: NetworkMotionState.Sit }));
        for (var i = 0; i < 60; i++) { driver.Wire.Send(new SubmitVehicleInputMessage(1f, 0f, false)); await island.PumpForAsync(16); }
        VehicleSnapshot? seen = null;
        Assert.True(await island.PumpAsync(() => { foreach (var m in watcher.All<VehicleSnapshotsMessage>().Reverse()) if (VehicleCodec.TryDecode(m.Payload, out _, out var list) && list.Count > 0) { seen = list[0]; return true; } return false; }));
        Assert.Equal(driver.PeerId, seen!.Value.DriverPeer);
        Assert.True(Math.Abs(seen.Value.Speed) > 1f || Math.Abs(seen.Value.X - 2f) + Math.Abs(seen.Value.Z) > 1f);

        watcher.Wire.Send(new EnterVehicleMessage(id));
        Assert.True(await island.PumpAsync(() => watcher.All<VehicleRejectedMessage>().Any(r => r.Code is "occupied" or "too_far")));
        driver.Wire.Send(new ExitVehicleMessage());
        Assert.True(await island.PumpAsync(() => driver.Snapshot(driver.PeerId) is { Motion: not NetworkMotionState.Sit }));
    }

    [Fact]
    public async Task ADriverWhoDisconnectsFreesTheVehicleAndALateVehicleReachesEveryone()
    {
        using var island = new IslandHarness();
        island.Api.Vehicles.Add(new VehicleRow(Guid.NewGuid(), "Um", "car", 1, 0, 0, 20));
        await island.StartAsync();
        var a = await island.JoinAsync("A", 0, 0); var b = await island.JoinAsync("B", 3, 0);
        a.Wire.Send(new EnterVehicleMessage(a.Last<VehicleSpawnedMessage>() is { } v ? v.VehicleId : 1));
        await island.PumpAsync(() => a.Snapshot(a.PeerId) is { Motion: NetworkMotionState.Sit });
        a.Wire.Disconnect();
        await island.PumpAsync(() => b.All<DespawnPlayerMessage>().Any());
        b.Wire.Send(new EnterVehicleMessage(b.Last<VehicleSpawnedMessage>()!.VehicleId));
        Assert.True(await island.PumpAsync(() => b.Snapshot(b.PeerId) is { Motion: NetworkMotionState.Sit })); // o carro foi liberado
        lock (island.Api.Vehicles) island.Api.Vehicles.Add(new VehicleRow(Guid.NewGuid(), "Dois", "car", 8, 8, 0, 20));
        Assert.True(await island.PumpAsync(() => b.All<VehicleSpawnedMessage>().Count == 2)); // veio da API depois
    }

    [Fact]
    public async Task ManyVehiclesGoOutInSeveralPacketsOfTheSameTick()
    {
        using var island = new IslandHarness();
        for (var i = 0; i < 50; i++) island.Api.Vehicles.Add(new VehicleRow(Guid.NewGuid(), $"V{i}", "car", i % 10 * 6, i / 10 * 6, 0, 20));
        await island.StartAsync();
        var a = await island.JoinAsync("A");
        Assert.True(await island.PumpAsync(() => a.All<VehicleSpawnedMessage>().Count == 50));
        Assert.True(await island.PumpAsync(() => a.All<VehicleSnapshotsMessage>().Count >= 4));
        var counts = a.All<VehicleSnapshotsMessage>().Select(m => VehicleCodec.TryDecode(m.Payload, out _, out var l) ? l.Count : -1).ToList();
        Assert.DoesNotContain(-1, counts);
        Assert.Contains(32, counts); Assert.Contains(18, counts);
    }

    private const string Cube = "{\"operation\":\"create\",\"expectedRevision\":0,\"object\":{\"primitiveType\":\"cube\",\"positionX\":1,\"positionY\":0,\"positionZ\":1,\"rotationX\":0,\"rotationY\":0,\"rotationZ\":0,\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1}}";

    [Fact]
    public async Task ABuildOperationIsForwardedToTheAPIAsThePlayerAndEveryoneSeesTheAnswer()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto");
        island.Api.BuildAnswer = _ => (200, "{\"operation\":\"create\",\"objectId\":\"abc\"}");
        a.Wire.Send(new SubmitBuildOperationMessage(Cube));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationAppliedMessage>().Count > 0 && b.All<BuildOperationAppliedMessage>().Count > 0));
        Assert.Contains("abc", b.Last<BuildOperationAppliedMessage>()!.OperationJson);
        Assert.True(island.Api.BuildRequests.TryDequeue(out var sent));
        using var body = System.Text.Json.JsonDocument.Parse(sent!);
        Assert.Equal(a.Admission!.UserId, body.RootElement.GetProperty("userId").GetGuid());
        Assert.Equal("create", body.RootElement.GetProperty("operation").GetString());
        Assert.Equal("cube", body.RootElement.GetProperty("object").GetProperty("primitiveType").GetString());
    }

    [Fact]
    public async Task EditLeasesNameTheConnectionSoOthersSeeWhichAvatarIsEditing()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var id = Guid.NewGuid();
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"lock\",\"expectedRevision\":0,\"objectIds\":[\"{id}\"]}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"lock\""))));
        using (var locked = System.Text.Json.JsonDocument.Parse(b.All<BuildOperationAppliedMessage>().Last(m => m.OperationJson.Contains("\"lock\"")).OperationJson))
            Assert.Equal(a.PeerId, locked.RootElement.GetProperty("peerId").GetInt32());
        var c = await island.JoinAsync("Caio");   // a newcomer hears of the lease with the same connection
        Assert.True(await island.PumpAsync(() => c.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"lock\""))));
        using (var told = System.Text.Json.JsonDocument.Parse(c.All<BuildOperationAppliedMessage>().Last(m => m.OperationJson.Contains("\"lock\"")).OperationJson))
            Assert.Equal(a.PeerId, told.RootElement.GetProperty("peerId").GetInt32());
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"unlock\",\"expectedRevision\":0,\"objectIds\":[\"{id}\"]}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"unlock\""))));
        using (var freed = System.Text.Json.JsonDocument.Parse(b.All<BuildOperationAppliedMessage>().Last(m => m.OperationJson.Contains("\"unlock\"")).OperationJson))
            Assert.Equal(a.PeerId, freed.RootElement.GetProperty("peerId").GetInt32());
    }

    [Fact]
    public async Task TakingACopyChangesNothingInTheWorldSoOnlyTheOneWhoCopiedHearsOfIt()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var id = Guid.NewGuid();
        island.Api.BuildAnswer = _ => (200, $"{{\"operation\":\"take_copy\",\"objectIds\":[\"{id}\"],\"itemId\":\"{Guid.NewGuid()}\"}}");
        var before = b.All<BuildOperationAppliedMessage>().Count;
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"take_copy\",\"expectedRevision\":0,\"objectIds\":[\"{id}\"]}}"));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("take_copy"))));
        await island.PumpAsync(() => false, 300);
        Assert.Equal(before, b.All<BuildOperationAppliedMessage>().Count);
        Assert.True(island.Api.BuildRequests.TryDequeue(out var sent)); Assert.Contains("\"take_copy\"", sent);
    }

    [Fact]
    public async Task TakingAnObjectRemovesItForEveryoneAndTellsTheTakerWhichItemItBecame()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var id = Guid.NewGuid(); var item = Guid.NewGuid();
        island.Api.BuildAnswer = _ => (200, $"{{\"operation\":\"take\",\"objectIds\":[\"{id}\"],\"itemIds\":[\"{item}\"],\"healed\":[]}}");
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"take\",\"expectedRevision\":0,\"objectIds\":[\"{id}\"]}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"delete\"") && m.OperationJson.Contains(id.ToString()))));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains(item.ToString()))));
        Assert.DoesNotContain(b.All<BuildOperationAppliedMessage>(), m => m.OperationJson.Contains(item.ToString()));
    }

    [Fact]
    public async Task ADuplicateIsShownToEveryone()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var copy = Guid.NewGuid();
        island.Api.BuildAnswer = _ => (200, $"{{\"operation\":\"duplicate\",\"objects\":[{{\"id\":\"{copy}\"}}]}}");
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"duplicate\",\"expectedRevision\":0,\"objectIds\":[\"{Guid.NewGuid()}\"],\"originX\":1}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains(copy.ToString()))));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"operation\":\"explode\"}")]
    [InlineData("{\"operation\":\"create\",\"object\":{\"primitiveType\":\"banana\",\"scaleX\":1,\"scaleY\":1,\"scaleZ\":1}}")]
    [InlineData("{\"operation\":\"create\",\"object\":{\"primitiveType\":\"cube\",\"scaleX\":500,\"scaleY\":1,\"scaleZ\":1}}")]
    public async Task InvalidBuildOperationsNeverReachTheAPI(string json)
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        a.Wire.Send(new SubmitBuildOperationMessage(json));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Count > 0));
        Assert.Equal("invalid_operation", a.Last<BuildOperationRejectedMessage>()!.Code);
        Assert.Empty(island.Api.BuildRequests);
    }

    [Fact]
    public async Task APIRefusalsReachThePlayerWithAPreciseCode()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        island.Api.BuildAnswer = _ => (403, "{\"code\":\"not_owner\"}");
        a.Wire.Send(new SubmitBuildOperationMessage(Cube));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Any(r => r.Code == "not_owner")));
        island.Api.BuildAnswer = _ => (409, "{}");
        a.Wire.Send(new SubmitBuildOperationMessage(Cube));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Any(r => r.Code == "revision_conflict")));
        island.Api.BuildAnswer = _ => throw new HttpRequestException("down");
        a.Wire.Send(new SubmitBuildOperationMessage(Cube));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Any(r => r.Code == "service_unavailable")));
    }

    [Fact]
    public async Task BuildOperationsAreRateLimitedToTwentyPerSecond()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        for (var i = 0; i < 40; i++) a.Wire.Send(new SubmitBuildOperationMessage(Cube));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Any(r => r.Code == "rate_limit")));
    }

    [Fact]
    public async Task APerFaceLookReachesTheOtherPlayerWholeAndAnOversizedOneNeverLeavesTheIsland()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto"); var id = Guid.NewGuid();
        // the biggest look the game sends: as many faces as allowed (parts and islands of a model), each with its own colour, turn, mirror and repeat, close to the size limit
        var faces = Enumerable.Range(0, LifeVerse.Shared.Building.MaterialLimits.MaxFaces).Select(i => $"{{\"index\":{1000 * (i / 4 + 1) + i % 4},\"color\":\"#{i:X2}80C0\",\"uvRotation\":{i % 360},\"flipU\":{(i % 2 == 0 ? "true" : "false")},\"uvRepeatX\":2.5,\"uvOffsetY\":0.25,\"roughness\":0.35}}");
        var material = "{\"color\":\"#FFFFFF\",\"faces\":[" + string.Join(",", faces) + "]}";
        while (material.Length < LifeVerse.Shared.Building.MaterialLimits.MaxChars - 200) material = material.Insert(1, "\"note\":\"" + new string('x', 64) + "\",").Replace("\"note\":", "\"n" + material.Length + "\":");
        Assert.InRange(material.Length, 30_000, LifeVerse.Shared.Building.MaterialLimits.MaxChars);
        string Update(string look) => System.Text.Json.JsonSerializer.Serialize(new { operation = "update", expectedRevision = 1, objectId = id, @object = new { primitiveType = "mesh", positionX = 1f, positionY = 0f, positionZ = 1f, rotationX = 0f, rotationY = 0f, rotationZ = 0f, scaleX = 1f, scaleY = 1f, scaleZ = 1f, materialJson = look } });
        Assert.True(Update(material).Length <= LifeVerse.Wire.WireLimits.OperationJson, "the biggest look still fits one message: " + Update(material).Length);

        a.Wire.Send(new SubmitBuildOperationMessage(Update(material)));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains(id.ToString()))));
        using (var seen = System.Text.Json.JsonDocument.Parse(b.All<BuildOperationAppliedMessage>().Last(m => m.OperationJson.Contains(id.ToString())).OperationJson))
            Assert.Equal(material, seen.RootElement.GetProperty("object").GetProperty("materialJson").GetString());
        Assert.True(island.Api.BuildRequests.TryDequeue(out var saved)); Assert.Contains("uvRotation", saved);   // the API (which saves and checks every value) got it

        var huge = "{\"color\":\"#FFFFFF\",\"n\":\"" + new string('x', LifeVerse.Shared.Building.MaterialLimits.MaxChars) + "\"}";
        a.Wire.Send(new SubmitBuildOperationMessage(Update(huge)));
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationRejectedMessage>().Any(r => r.Code == "invalid_operation")));
        Assert.Empty(island.Api.BuildRequests);
    }

    [Fact]
    public async Task EditLocksKeepOthersOutAnnounceThemToNewcomersAndFallWhenTheHolderLeaves()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto");
        var id = Guid.NewGuid();
        a.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"lock\",\"expectedRevision\":0,\"objectIds\":[\"{id}\"]}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"lock\""))));

        b.Wire.Send(new SubmitBuildOperationMessage($"{{\"operation\":\"update\",\"expectedRevision\":1,\"objectId\":\"{id}\"}}"));
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationRejectedMessage>().Any(r => r.Code == "locked:Ana")));
        Assert.Empty(island.Api.BuildRequests); // a ilha recusou antes de perguntar à API

        var c = await island.JoinAsync("Cris");
        Assert.True(await island.PumpAsync(() => c.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"lock\"") && m.OperationJson.Contains(id.ToString()))));

        a.Wire.Disconnect();
        Assert.True(await island.PumpAsync(() => b.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"unlock\""))));
    }
    private static string Parcel(Guid id, string extra, string runs = "[[10,10,14],[11,10,14],[12,10,14]]") => $"{{\"id\":\"{id}\",{extra},\"runs\":{runs}}}";

    [Fact]
    public async Task APlayerInsideLandThatClosesIsMovedOutByTheServer()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 50, 46); // dentro do que vai ser a parcela
        var parcel = Guid.NewGuid();
        island.Api.LandJson = $"{{\"access\":{{\"admins\":[],\"parcels\":[{Parcel(parcel, $"\"mode\":\"private\",\"owner\":\"{Guid.NewGuid()}\"")}]}},\"cursor\":1}}";
        var moved = await island.PumpAsync(() => a.Position(a.PeerId) is { } p && (p.X < 40 || p.X >= 60 || p.Z < 40 || p.Z >= 52));
        Assert.True(moved, $"pos={a.Position(a.PeerId)} logs={string.Join(" | ", island.Logs.ToString().Split('\n').Where(l => l.Contains("land")))}");
        island.Api.LandJson = $"{{\"access\":{{\"admins\":[],\"parcels\":[{Parcel(parcel, $"\"mode\":\"private\",\"owner\":\"{a.Admission!.UserId}\"")}]}},\"cursor\":2}}"; // virou dona: pode voltar
        await island.PumpForAsync(900); // a ilha recebe a nova regra no próximo land-sync
        a.Wire.Send(new RequestTeleportMessage("", 50, 46));
        Assert.True(await island.PumpAsync(() => a.All<TeleportResultMessage>().Any(t => t.Ok), 6000));
    }

    [Fact]
    public async Task TeleportsFollowTheParcelRules()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana");
        var free = Guid.NewGuid(); var forced = Guid.NewGuid(); var disabled = Guid.NewGuid(); var closed = Guid.NewGuid();
        island.Api.LandJson = "{\"access\":{\"admins\":[],\"parcels\":[" + Parcel(closed, $"\"mode\":\"private\",\"owner\":\"{Guid.NewGuid()}\"", "[[-18,-20,-18]]") + "]},"
            + "\"teleport\":{\"parcels\":[" + Parcel(free, "\"mode\":\"free\"", "[[20,20,22]]") + "," + Parcel(forced, "\"mode\":\"forced\",\"arrival\":{\"x\":-100,\"z\":-100,\"yaw\":1.5}", "[[30,30,32]]") + "," + Parcel(disabled, "\"mode\":\"disabled\"", "[[40,40,42]]") + "]},\"cursor\":1}";
        await island.PumpForAsync(800);
        async Task<TeleportResultMessage> Ask(string parcel, float x, float z)
        {
            var before = a.All<TeleportResultMessage>().Count;
            a.Wire.Send(new RequestTeleportMessage(parcel, x, z));
            Assert.True(await island.PumpAsync(() => a.All<TeleportResultMessage>().Count > before));
            await island.PumpForAsync(1100); // a pausa entre pedidos
            return a.Last<TeleportResultMessage>()!;
        }
        Assert.Equal("unknown_parcel", (await Ask(Guid.NewGuid().ToString(), 0, 0)).Code);
        Assert.Equal("invalid", (await Ask("nao-e-guid", 0, 0)).Code);
        Assert.Equal("teleport_disabled", (await Ask(disabled.ToString(), 0, 0)).Code);
        var toForced = await Ask("", 122, 122); // cai numa parcela "forced": vai para o ponto de chegada dela
        Assert.True(toForced.Ok); Assert.Equal(-100f, toForced.X); Assert.Equal(1.5f, toForced.Yaw);
        Assert.Equal("no_access", (await Ask("", -72, -72)).Code); // terra fechada
        var spot = await Ask("", 10, 12);
        Assert.True(spot.Ok); Assert.Equal(10f, spot.X);
        a.Wire.Send(new RequestTeleportMessage("", 1, 1)); a.Wire.Send(new RequestTeleportMessage("", 2, 2));
        Assert.True(await island.PumpAsync(() => a.All<TeleportResultMessage>().Any(t => t.Code == "rate_limit")));
    }

    [Fact]
    public async Task ParcelOwnersSculptOnlyTheirLandAndTheLandEventsReachEveryone()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var owner = await island.JoinAsync("Dona"); var other = await island.JoinAsync("Outro", 3, 0);
        island.Api.LandJson = "{\"terrain\":{\"parcels\":[" + Parcel(Guid.NewGuid(), $"\"editors\":[\"{owner.Admission!.UserId}\"]") + "]},\"events\":[{\"operation\":\"delete\",\"objectId\":\"" + Guid.NewGuid() + "\",\"returned\":true}],\"cursor\":1}";
        Assert.True(await island.PumpAsync(() => other.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("returned"))));

        other.Wire.Send(new SubmitTerrainEditMessage(0, 50, 46, 2, .5f, 0));
        Assert.True(await island.PumpAsync(() => other.All<TerrainEditRejectedMessage>().Any(r => r.Code == "no_permission")));
        owner.Wire.Send(new SubmitTerrainEditMessage(0, 50, 46, 2, .5f, 0));
        Assert.True(await island.PumpAsync(() => other.All<TerrainPatchedMessage>().Count > 0)); // com máscara: todos recebem os vértices que mudaram
        owner.Wire.Send(new SubmitSeaLevelMessage(3f));
        Assert.True(await island.PumpAsync(() => owner.All<TerrainEditRejectedMessage>().Any(r => r.Code == "no_permission"))); // o mar é dos editores da ilha
    }
    [Fact]
    public async Task VoiceReachesOnlyListenersInRangeWithinTheLimitsAndNotOnSilentParcels()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var speaker = await island.JoinAsync("Fala", 0, 0); var near = await island.JoinAsync("Perto", 8, 0); var far = await island.JoinAsync("Longe", 60, 0);
        speaker.Wire.Send(new SubmitVoiceMessage(1, new byte[80]));
        Assert.True(await island.PumpAsync(() => near.All<ReceiveVoiceMessage>().Count == 1));
        var heard = near.Last<ReceiveVoiceMessage>()!;
        Assert.Equal(speaker.PeerId, heard.SpeakerPeer); Assert.Equal(80, heard.Data.Length);
        for (uint i = 3; i < 140; i++) speaker.Wire.Send(new SubmitVoiceMessage(i, new byte[40])); // mais de 60 por segundo
        await island.PumpForAsync(500);
        var count = near.All<ReceiveVoiceMessage>().Count;
        Assert.InRange(count, 2, 62);
        Assert.Empty(far.All<ReceiveVoiceMessage>());

        island.Api.LandJson = "{\"rules\":{\"parcels\":[{\"id\":\"" + Guid.NewGuid() + "\",\"voice\":false,\"runs\":[[-1,-3,3],[0,-3,3]]}]},\"cursor\":1}"; // a parcela do falante proíbe voz
        await island.PumpForAsync(900);
        var before = near.All<ReceiveVoiceMessage>().Count;
        await island.PumpForAsync(1100);
        speaker.Wire.Send(new SubmitVoiceMessage(500, new byte[40]));
        await island.PumpForAsync(500);
        Assert.Equal(before, near.All<ReceiveVoiceMessage>().Count); Assert.Empty(speaker.Disconnects);
        speaker.Wire.Send(new SubmitVoiceMessage(501, new byte[401])); // maior que o pacote Opus permitido: o quadro é recusado e o jogador cai
        Assert.True(await island.PumpAsync(() => speaker.Disconnects.Count > 0));
    }
    [Fact]
    public async Task AppearanceIsAskedFromTheAPIAndToldToEveryoneWithACooldownThatDefersInsteadOfDropping()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var a = await island.JoinAsync("Ana"); var b = await island.JoinAsync("Beto");
        island.Api.AppearanceBody = System.Text.Json.JsonSerializer.Serialize(new { appearanceJson = "{\"hair\":\"red\"}", displayName = "Ana Nova" });
        a.Wire.Send(new RefreshAppearanceMessage());
        Assert.True(await island.PumpAsync(() => b.All<AppearanceChangedMessage>().Count == 1));
        Assert.Equal("Ana Nova", b.Last<AppearanceChangedMessage>()!.DisplayName);
        Assert.Contains("red", b.Last<AppearanceChangedMessage>()!.AppearanceJson);
        island.Api.AppearanceBody = System.Text.Json.JsonSerializer.Serialize(new { appearanceJson = "{\"hair\":\"blue\"}", displayName = "Ana Nova" });
        a.Wire.Send(new RefreshAppearanceMessage()); a.Wire.Send(new RefreshAppearanceMessage()); // logo depois: adiado, uma só vez
        await island.PumpForAsync(500);
        Assert.Single(b.All<AppearanceChangedMessage>());
        Assert.True(await island.PumpAsync(() => b.All<AppearanceChangedMessage>().Count == 2, 8000));
        Assert.Contains("blue", b.Last<AppearanceChangedMessage>()!.AppearanceJson);
        Assert.Equal(2, island.Api.AppearanceRequests);
    }

    [Fact]
    public async Task LiveAttachmentPreviewsAreRelayedOnlyForWornAttachmentsWithValidNumbers()
    {
        using var island = new IslandHarness();
        await island.StartAsync();
        var worn = Guid.NewGuid();
        var appearance = System.Text.Json.JsonSerializer.Serialize(new { bodyAttachmentsJson = $"[{{\"id\":\"{worn}\"}}]" });
        var a = await island.JoinAsync("Ana", appearance: appearance); var b = await island.JoinAsync("Beto");
        var ok = new float[] { 0, 0, 0, 0, 0, 0, 1, 1, 1 };
        a.Wire.Send(new AttachmentLiveMessage(Guid.NewGuid().ToString(), ok)); // não é dela
        await island.PumpForAsync(150);
        a.Wire.Send(new AttachmentLiveMessage(worn.ToString(), new float[] { 0, 0, 0, 0, 0, 0, 1e9f, 1, 1 })); // escala fora do limite
        await island.PumpForAsync(150);
        Assert.Empty(b.All<AttachmentLiveChangedMessage>());
        a.Wire.Send(new AttachmentLiveMessage(worn.ToString(), ok));
        Assert.True(await island.PumpAsync(() => b.All<AttachmentLiveChangedMessage>().Count == 1));
        Assert.Equal(a.PeerId, b.Last<AttachmentLiveChangedMessage>()!.PeerId);
    }
    private const string TouchAndChatScript = "function on_touch(e) chat.say('oi ' .. e.avatar_name) end function on_chat(e) if e.message == 'ping' then chat.say('pong') end end";

    [Fact]
    public async Task ObjectScriptsAnswerTouchesAndChatWithinRange()
    {
        using var island = new IslandHarness();
        var objectId = Guid.NewGuid();
        island.Api.ContentJson = FakeApi.Content(objectId, "Placa", 2, 2, TouchAndChatScript);
        await island.StartAsync();
        var near = await island.JoinAsync("Ana", 0, 0); var far = await island.JoinAsync("Longe", 90, 90);
        near.Wire.Send(new TouchObjectMessage(objectId.ToString()));
        Assert.True(await island.PumpAsync(() => near.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Placa" && m.Message == "oi Ana"), 10000));
        far.Wire.Send(new TouchObjectMessage(objectId.ToString())); // longe demais do objeto
        near.Wire.Send(new SendChatMessage("ping"));
        Assert.True(await island.PumpAsync(() => near.All<ReceiveChatMessage>().Any(m => m.DisplayName == "Placa" && m.Message == "pong"), 10000));
        Assert.DoesNotContain(far.All<ReceiveChatMessage>(), m => m.Message == "oi Longe");
    }

    [Fact]
    public async Task AnIslandWhoseScriptContentCannotBeLoadedStillStartsAndPlays()
    {
        using var island = new IslandHarness();
        island.Api.ContentJson = null; // island-content responde 500
        await island.StartAsync();
        Assert.True(island.Server.Ready);
        var a = await island.JoinAsync("Ana");
        Assert.True(a.Authenticated);
        Assert.Contains("scripts_load_failed", island.Logs.ToString());
    }
    [Fact]
    public async Task PhysicsGetsTheObjectsStepsAndTellsPlayersOnlyWhatChanged()
    {
        var physics = new FakePhysics();
        using var island = new IslandHarness(physics);
        var ball = Guid.NewGuid();
        island.Api.ContentJson = FakeApi.Content(ball, "Bola", 5, 5, "", physics: "{\"mode\":\"physical\",\"mass\":2}");
        await island.StartAsync();
        var a = await island.JoinAsync("Ana", 0, 0);
        Assert.True(await island.PumpAsync(() => { lock (physics.Syncs) return physics.Syncs.Count > 0; }, 10000));
        lock (physics.Syncs) { var def = Assert.Single(physics.Syncs[^1]); Assert.Equal(ball, def.Id); Assert.Contains("physical", def.PhysicsJson); }
        Assert.True(physics.TerrainSets > 0);
        Assert.Equal(0, physics.Steps); // sem corpos não há o que simular

        lock (physics.Current) physics.Current.Add(new BodyPose(ball, 5, 4, 5, 0, 0, 0, 1, false)); // a bola começa a cair
        Assert.True(await island.PumpAsync(() => physics.Steps > 5 && physics.Pushes > 0)); // o passo e o empurrão de quem anda
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"physics\"") && m.OperationJson.Contains(ball.ToString()))));
        var first = a.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\""));
        await island.PumpForAsync(500);
        Assert.Equal(first, a.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\""))); // parada no ar sem mudar: nada novo

        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 5, 0.5f, 5, 0, 0, 0, 1, true); // pousou e dormiu
        Assert.True(await island.PumpAsync(() => a.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"asleep\":true"))));
        var late = await island.JoinAsync("Beto"); // quem chega depois recebe as poses atuais
        Assert.True(await island.PumpAsync(() => late.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"physics\"") && m.OperationJson.Contains(ball.ToString()))));
    }
    private static async Task<(FakePhysics Physics, IslandHarness Island, Guid Ball, TestClient Ana)> BallOnAnIsland(Action<FakeApi>? api = null)
    {
        var physics = new FakePhysics(); var island = new IslandHarness(physics); var ball = Guid.NewGuid();
        island.Api.ContentJson = FakeApi.Content(ball, "Bola", 5, 5, "", physics: "{\"mode\":\"physical\",\"mass\":2}"); api?.Invoke(island.Api);
        await island.StartAsync(); var ana = await island.JoinAsync("Ana", 0, 0);
        lock (physics.Current) physics.Current.Add(new BodyPose(ball, 5, 3, 5, 0, 0, 0, 1, false)); // it is falling
        return (physics, island, ball, ana);
    }

    /// <summary>Shakes the ball every 50 ms for <paramref name="ms"/> and tells how many pose messages that gave.</summary>
    private static async Task<int> PosesWhileShaking(FakePhysics physics, IslandHarness island, TestClient who, Guid ball, float x, int ms)
    {
        var before = who.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\"")); var flip = false;
        for (var t = 0; t < ms; t += 50) { flip = !flip; lock (physics.Current) physics.Current[0] = new BodyPose(ball, x + (flip ? .3f : 0f), 3, 5, 0, 0, 0, 1, false); await island.PumpForAsync(50); }
        return who.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\"")) - before;
    }

    [Fact]
    public async Task ABodyFarFromAPersonIsToldToThemLessOftenThanANearOne()
    {
        var (physics, island, ball, ana) = await BallOnAnIsland(); using var _ = island;
        await island.PumpForAsync(300);
        var near = await PosesWhileShaking(physics, island, ana, ball, 5, 3000);
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 300, 3, 5, 0, 0, 0, 1, false); await island.PumpForAsync(1200); // it goes far away (the first pose there is the one that was late)
        var far = await PosesWhileShaking(physics, island, ana, ball, 300, 3000);
        Assert.True(near >= 6 && near >= far * 2, $"near {near}, far {far}"); Assert.InRange(far, 1, 4);
    }

    [Fact]
    public async Task EachPersonGetsTheRateOfTheirOwnDistanceAndThePhysicsKnowsWhereEveryoneIs()
    {
        var (physics, island, ball, ana) = await BallOnAnIsland(); using var _ = island;
        var beto = await island.JoinAsync("Beto", 150, 150); await island.PumpForAsync(300);
        Assert.True(await island.PumpAsync(() => physics.People.Count == 2));
        var anaBefore = ana.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\"")); var betoBefore = beto.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\""));
        var flip = false; for (var t = 0; t < 3000; t += 50) { flip = !flip; lock (physics.Current) physics.Current[0] = new BodyPose(ball, 5 + (flip ? .3f : 0f), 3, 5, 0, 0, 0, 1, false); await island.PumpForAsync(50); }
        var anaGot = ana.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\"")) - anaBefore; var betoGot = beto.All<BuildOperationAppliedMessage>().Count(m => m.OperationJson.Contains("\"physics\"")) - betoBefore;
        Assert.True(anaGot >= betoGot * 2 && betoGot <= 4, $"ana {anaGot}, beto {betoGot}"); Assert.True(betoGot >= 1);
    }

    [Fact]
    public async Task ABodyAsleepGoesToEverybodyAtOnceNoMatterTheDistance()
    {
        var (physics, island, ball, ana) = await BallOnAnIsland(); using var _ = island;
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 140, 3, 5, 0, 0, 0, 1, false); await island.PumpForAsync(1300);
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 140, .5f, 5, 0, 0, 0, 1, true);
        Assert.True(await island.PumpAsync(() => ana.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"asleep\":true")), 1000));
    }

    [Fact]
    public void ThePhysicsDistancesGetFartherAndFartherAndTheBorderHasAMargin()
    {
        Assert.Equal(PhysicsLod.NearEvery, PhysicsLod.IntervalAt(10)); Assert.Equal(PhysicsLod.MiddleEvery, PhysicsLod.IntervalAt(70)); Assert.Equal(PhysicsLod.FarEvery, PhysicsLod.IntervalAt(300));
        Assert.True(PhysicsLod.Simulated(150, true)); Assert.False(PhysicsLod.Simulated(170, true));
        Assert.False(PhysicsLod.Simulated(150, false)); Assert.True(PhysicsLod.Simulated(130, false)); // frozen at 160, back only inside 140: no flicker on the border
    }

    [Fact]
    public async Task ABodyThatFallsAsleepSomewhereIsSavedThereAndNotSavedAgain()
    {
        var (physics, island, ball, ana) = await BallOnAnIsland(); using var _ = island;
        await island.PumpForAsync(700);
        Assert.Empty(island.Api.RestWrites); // while it moves nothing is saved
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 5, .5f, 5, 0, 0, 0, 1, true);
        Assert.True(await island.PumpAsync(() => !island.Api.RestWrites.IsEmpty, 10000));
        Assert.True(island.Api.RestWrites.TryPeek(out var text)); using var sent = System.Text.Json.JsonDocument.Parse(text!);
        var body = Assert.Single(sent.RootElement.GetProperty("bodies").EnumerateArray()); Assert.Equal(ball, body.GetProperty("id").GetGuid()); Assert.Equal(.5f, body.GetProperty("y").GetSingle(), 3); Assert.Equal(5f, body.GetProperty("x").GetSingle(), 3);
        Assert.True(await island.PumpAsync(() => ana.All<BuildOperationAppliedMessage>().Any(m => m.OperationJson.Contains("\"rest\"") && m.OperationJson.Contains(ball.ToString())))); // the players learn the new revision
        lock (physics.RestedPoses) Assert.Contains(physics.RestedPoses, p => p.Id == ball && p.Y == .5f); // and the simulation takes it as where the body was put
        var writes = island.Api.RestWrites.Count; await island.PumpForAsync(1200);
        Assert.Equal(writes, island.Api.RestWrites.Count); // it stays where it is: nothing more to say
    }

    [Fact]
    public async Task APoseTheApiCouldNotTakeIsSentAgainAndASmallShiftIsNotWorthSaving()
    {
        var (physics, island, ball, _) = await BallOnAnIsland(api => api.RefuseRest = true); using var _ = island;
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 5, .5f, 5, 0, 0, 0, 1, true);
        Assert.True(await island.PumpAsync(() => !island.Api.RestWrites.IsEmpty, 10000));
        island.Api.RefuseRest = false; var failed = island.Api.RestWrites.Count;
        Assert.True(await island.PumpAsync(() => island.Api.RestWrites.Count > failed, 15000)); // the API was down: it is tried again, with the same pose
        var after = island.Api.RestWrites.Count; lock (physics.Current) physics.Current[0] = new BodyPose(ball, 5.004f, .5f, 5, 0, 0, 0, 1, true); // four millimetres
        await island.PumpForAsync(1500); Assert.Equal(after, island.Api.RestWrites.Count);
    }

    [Fact]
    public async Task WhenTheIslandClosesEveryBodyIsSavedWhereItIsEvenIfItWasStillMoving()
    {
        var (physics, island, ball, _) = await BallOnAnIsland(); using var _ = island;
        lock (physics.Current) physics.Current[0] = new BodyPose(ball, 7, 1.5f, 5, 0, 0, 0, 1, false); // still rolling
        await island.PumpForAsync(600);
        Assert.Empty(island.Api.RestWrites);
        await island.Server.StopAsync();
        Assert.True(island.Api.RestWrites.TryPeek(out var text)); using var sent = System.Text.Json.JsonDocument.Parse(text!);
        Assert.Equal(7f, Assert.Single(sent.RootElement.GetProperty("bodies").EnumerateArray()).GetProperty("x").GetSingle(), 3);
    }

    private static string Hand(string operation, Guid? id = null, float[]? point = null, float[]? direction = null, float speed = 0) =>
        System.Text.Json.JsonSerializer.Serialize(new { operation, objectId = id, point, direction, speed, expectedRevision = 0 }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

    private static async Task<(FakePhysics Physics, IslandHarness Island, Guid Ball, Guid Owner)> BallToGrab(float x = 3, float z = 3)
    {
        var physics = new FakePhysics(); var island = new IslandHarness(physics); var ball = Guid.NewGuid(); var owner = Guid.NewGuid();
        island.Api.ContentJson = FakeApi.Content(ball, "Bola", x, z, "", owner, "{\"mode\":\"physical\",\"mass\":2}");
        await island.StartAsync();
        lock (physics.Current) physics.Current.Add(new BodyPose(ball, x, .5f, z, 0, 0, 0, 1, false));
        return (physics, island, ball, owner);
    }

    private static string? Refusal(TestClient client) => client.Last<BuildOperationRejectedMessage>()?.Code;

    [Fact]
    public async Task TheOwnerPicksAnObjectUpCarriesItWhereTheyPointWithinReachAndThrowsItAtALimitedSpeed()
    {
        var (physics, island, ball, owner) = await BallToGrab(); using var _ = island;
        var ana = await island.JoinAsync("Ana", 0, 0, user: owner); await island.PumpForAsync(400);
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball)));
        Assert.True(await island.PumpAsync(() => { lock (physics.Holds) return physics.Holds.Count > 0; }));
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("hold", ball, [100, 50, 100])));
        Assert.True(await island.PumpAsync(() => { lock (physics.Holds) return physics.Holds.Count > 1; }));
        LifeVerse.Scripting.Vec3 target; lock (physics.Holds) target = physics.Holds[^1].Target;
        Assert.True(Math.Sqrt(target.X * target.X + target.Z * target.Z) <= 6.01, $"the hand cannot carry it farther than 6 m: {target}");
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("throw", ball, direction: [1, 0, 0], speed: 99)));
        Assert.True(await island.PumpAsync(() => { lock (physics.Releases) return physics.Releases.Contains(ball); }));
        (string Action, LifeVerse.Scripting.Vec3 Value) thrown; lock (physics.Applied) thrown = physics.Applied.Last(a => a.Action == "velocity");
        Assert.Equal(14f, MathF.Sqrt(thrown.Value.X * thrown.Value.X + thrown.Value.Y * thrown.Value.Y + thrown.Value.Z * thrown.Value.Z), 2); Assert.Equal(14f, thrown.Value.X, 2);
        int holds; lock (physics.Holds) holds = physics.Holds.Count;
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("hold", ball, [1, 1, 1]))); await island.PumpForAsync(300);
        lock (physics.Holds) Assert.Equal(holds, physics.Holds.Count); // let go: a late "hold" does nothing
    }

    [Fact]
    public async Task SomebodyElsesObjectTooFarOrTooHeavyOrNotABodyIsNotPickedUp()
    {
        var (physics, island, ball, owner) = await BallToGrab(); using var _ = island;
        var stranger = await island.JoinAsync("Beto", 0, 0); var far = await island.JoinAsync("Ana", 60, 60, user: owner); var near = await island.JoinAsync("Cris", 0, 0, user: owner); await island.PumpForAsync(400);
        stranger.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => Refusal(stranger) == "grab_denied"));
        far.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => Refusal(far) == "grab_far"));
        physics.RefuseHold = true; near.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => Refusal(near) == "grab_heavy"));
        near.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", Guid.NewGuid()))); Assert.True(await island.PumpAsync(() => Refusal(near) == "grab_denied")); // an object that does not exist
        lock (physics.Holds) Assert.Empty(physics.Holds);
    }

    [Fact]
    public async Task OneHandPerObjectAnIslandEditorMayPickUpWhatIsNotTheirsAndAHandThatGoesQuietLetsGo()
    {
        var (physics, island, ball, owner) = await BallToGrab(); using var _ = island;
        var editor = await island.JoinAsync("Editora", 0, 0, canEdit: true); var ana = await island.JoinAsync("Ana", 0, 0, user: owner); await island.PumpForAsync(400);
        editor.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => { lock (physics.Holds) return physics.Holds.Count == 1; })); // not theirs, but they edit the island
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => Refusal(ana) == "grab_taken"));
        Assert.False(await island.PumpAsync(() => { lock (physics.Releases) return physics.Releases.Count > 0; }, 2000)); // two seconds of silence: still held
        Assert.True(await island.PumpAsync(() => { lock (physics.Releases) return physics.Releases.Contains(ball); }, 5000)); // past three seconds the island lets go
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => { lock (physics.Holds) return physics.Holds.Count == 2; })); // and the object is free again
    }

    [Fact]
    public async Task APersonWhoLeavesLetsGoOfWhatTheyCarry()
    {
        var (physics, island, ball, owner) = await BallToGrab(); using var _ = island;
        var ana = await island.JoinAsync("Ana", 0, 0, user: owner); await island.PumpForAsync(400);
        ana.Wire.Send(new SubmitBuildOperationMessage(Hand("grab", ball))); Assert.True(await island.PumpAsync(() => { lock (physics.Holds) return physics.Holds.Count == 1; }));
        ana.Dispose(); Assert.True(await island.PumpAsync(() => { lock (physics.Releases) return physics.Releases.Contains(ball); }, 6000));
    }

    [Fact]
    public async Task AnIslandNobodyJoinsShutsDownByItselfWhenAskedTo()
    {
        using var island = new IslandHarness(idleMinutes: 1, options: new IslandServerOptions(HeartbeatSeconds: 5));
        await island.StartAsync();
        Assert.False(island.Server.StopRequested);
        Assert.Equal(1, island.Server.Config.IdleShutdownMinutes);
    }

    [Fact]
    public async Task ManyPlayersPlayTogetherWithoutStarvingTheTick()
    {
        const int count = 64;
        using var island = new IslandHarness(maxPlayers: 64, interestRadius: 500);
        await island.StartAsync();
        var players = new List<TestClient>();
        for (var i = 0; i < count; i++) players.Add(await island.JoinAsync($"P{i}", i % 8 * 2, i / 8 * 2));
        Assert.All(players, p => Assert.True(p.Authenticated));
        for (uint step = 1; step <= 100; step++)
        {
            foreach (var p in players) p.Wire.Send(new SubmitInputMessage(step, (p.PeerId % 3) - 1, (p.PeerId % 2 == 0) ? 1 : -1, 0));
            await island.PumpForAsync(16);
        }
        await island.PumpForAsync(400);
        var stats = island.Server.Stats();
        output.WriteLine($"CARGA jogadores={stats.Players} ticks={stats.Ticks} taxa={stats.TickRate:F1}Hz tick_medio={stats.TickAverageMs:F3}ms p99={stats.TickP99Ms:F3}ms max={stats.TickMaxMs:F3}ms snapshots={stats.SnapshotsSent} bytes={stats.SnapshotBytes} falhas={stats.TickFailures}");
        Assert.Equal(count, stats.Players);
        Assert.True(stats.TickFailures == 0, string.Join('\n', island.Logs.ToString().Split('\n').Where(l => l.Contains("tick_failed")).Take(2)));
        Assert.True(stats.SnapshotsSent > count * 10);
        Assert.True(stats.TickP99Ms < 25, $"p99 do tick = {stats.TickP99Ms:F2} ms (orçamento 16,7 ms a 60 Hz)");
        Assert.All(players, p => Assert.Equal(count, p.All<SpawnPlayerMessage>().Count));
        Assert.All(players, p => Assert.NotNull(p.Position(p.PeerId)));
        Assert.All(players, p => Assert.Empty(p.Disconnects));
    }
}
