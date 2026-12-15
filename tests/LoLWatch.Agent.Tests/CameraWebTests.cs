using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LoLWatch.Core.Application;

namespace LoLWatch.Agent.Tests;

public sealed partial class WebTests
{
    private static async Task<Guid> StartCameraSession(HttpClient owner)
    {
        var id = await ReadSessionId(await CreateGuestSession(owner));
        using var claim = await owner.PostAsync("/api/agent/claim", null);
        Assert.Equal(id, (await claim.Content.ReadFromJsonAsync<AgentMission>())!.SessionId);
        using var started = await owner.PostAsJsonAsync($"/api/agent/sessions/{id}/result", new MissionResult("start", true, null));
        Assert.Equal(HttpStatusCode.NoContent, started.StatusCode);
        return id;
    }

    [Fact]
    public async Task CameraCommandsRejectUnknownOrAmbiguousFieldsAndEnforceTheBodyLimitWhileReading()
    {
        using var factory = new TestFactory();
        using var owner = factory.AgentClient();
        using var viewer = factory.CreateClient();
        var id = await StartCameraSession(owner);
        var path = $"/api/public/sessions/{id}/camera";
        string[] invalid =
        [
            "", "null", "[]", "{}", "{", """{"action":null}""", """{"action":1}""",
            """{"action":"stop"}""", """{"Action":"mode"}""", """{"action":"MODE"}""",
            """{"action":"mode","text":"libre"}""", """{"action":"mode","action":"fog"}""",
            """{"action":"mode",}""", """{"action":"mode","act\u0069on":"fog"}""",
            """{"action":"mode","player":1}""", """{"action":"mode","player":null}""",
            """{"action":"follow"}""", """{"action":"follow","player":null}""",
            """{"action":"follow","player":0}""", """{"action":"follow","player":11}""",
            """{"action":"follow","player":"1"}""", """{"action":"follow","player":1.5}""",
            """{"action":"follow","player":2147483648}""", """{"action":"follow","player":true}""",
            """{"action":"follow","player":1,"player":2}""", """{"action":"mode"}{}"""
        ];
        foreach (var json in invalid)
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            Assert.Equal(HttpStatusCode.BadRequest, (await viewer.PostAsync(path, content)).StatusCode);
        }

        foreach (var (length, chunked) in new[] { (1024, false), (1024, true), (1025, false), (1025, true) })
        {
            var json = """{"action":"mode"}""".PadRight(length);
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            if (chunked)
            {
                request.Headers.TransferEncodingChunked = true;
                request.Content.Headers.ContentLength = null;
            }
            Assert.Equal(length == 1024 ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest,
                (await viewer.SendAsync(request)).StatusCode);
        }
    }

    [Fact]
    public async Task PublicCameraAcceptsOnlyTheKeyboardActionsAndDeliversEachOnceToTheOwningGuest()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock { Now = Deadline.AddMinutes(-1) };
        using var site = WithGuest(factory, clock);
        using var owner = GuestClient(site);
        using var viewer = site.CreateClient();
        var id = await StartCameraSession(owner);
        var path = $"/api/public/sessions/{id}/camera";
        var next = $"/api/agent/sessions/{id}/camera/next";
        foreach (var action in new[] { "mode", "attach", "pause", "back", "forward", "faster", "slower",
            "interface", "scoreboard", "minimap", "healthbars", "fog" })
        {
            clock.Now = clock.Now.AddSeconds(1);
            Assert.Equal(HttpStatusCode.Accepted, (await viewer.PostAsJsonAsync(path, new { action })).StatusCode);
            using var response = await owner.PostAsync(next, null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var command = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(action, command.GetProperty("action").GetString());
            Assert.Single(command.EnumerateObject());
        }
        foreach (var player in new[] { 1, 10 })
        {
            Assert.Equal(HttpStatusCode.Accepted, (await viewer.PostAsJsonAsync(path, new { action = "follow", player })).StatusCode);
            using var response = await owner.PostAsync(next, null);
            var command = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("follow", command.GetProperty("action").GetString());
            Assert.Equal(player, command.GetProperty("player").GetInt32());
        }
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(next, null)).StatusCode);
    }

    [Fact]
    public async Task PublicCameraRequiresAnExistingStreamingSession()
    {
        using var factory = new TestFactory();
        using var owner = factory.AgentClient();
        using var viewer = factory.CreateClient();
        async Task AssertConflict(Guid session)
        {
            using var response = await viewer.PostAsJsonAsync($"/api/public/sessions/{session}/camera", new { action = "mode" });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        }

        await AssertConflict(Guid.NewGuid());
        var id = await ReadSessionId(await CreateGuestSession(owner));
        await AssertConflict(id);
        (await owner.PostAsync("/api/agent/claim", null)).EnsureSuccessStatusCode();
        await AssertConflict(id);
        var path = $"/api/agent/sessions/{id}";
        (await owner.PostAsJsonAsync(path + "/result", new MissionResult("start", true, null))).EnsureSuccessStatusCode();
        (await owner.PostAsync(path + "/stop", null)).EnsureSuccessStatusCode();
        await AssertConflict(id);
        (await owner.PostAsJsonAsync(path + "/result", new MissionResult("stop", true, null))).EnsureSuccessStatusCode();
        await AssertConflict(id);
    }

    [Fact]
    public async Task PublicCameraNeverIncludesTheQueueOrLateResultsAfterStop()
    {
        using var factory = new TestFactory();
        using var owner = factory.AgentClient();
        using var viewer = factory.CreateClient();
        var id = await StartCameraSession(owner);
        var read = $"/api/public/sessions/{id}";
        var agent = $"/api/agent/sessions/{id}";
        var status = new CameraStatus(true, "Caméra disponible.", null);
        (await owner.PostAsJsonAsync(agent + "/camera/result", status)).EnsureSuccessStatusCode();
        (await viewer.PostAsJsonAsync(read + "/camera", new { action = "fog" })).EnsureSuccessStatusCode();
        var session = await viewer.GetFromJsonAsync<JsonElement>(read);
        var camera = session.GetProperty("camera");
        Assert.Equal(new[] { "available", "message", "players" },
            camera.EnumerateObject().Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.Null, camera.GetProperty("players").ValueKind);
        Assert.DoesNotContain("fog", session.GetRawText());
        (await owner.PostAsync(agent + "/stop", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync(agent + "/camera/next", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(agent + "/camera/result", status)).StatusCode);
        var stopped = await viewer.GetFromJsonAsync<JsonElement>(read);
        Assert.False(stopped.TryGetProperty("camera", out var cleared) && cleared.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task CameraRateLimitIsPerSessionAcrossViewersAndSurvivesDelivery()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock { Now = Deadline.AddMinutes(-1) };
        using var site = WithGuest(factory, clock);
        using var a = GuestClient(site);
        using var b = GuestClient(site);
        using var viewer = site.CreateClient();
        using var other = site.CreateClient();
        var first = await StartCameraSession(a);
        var second = await StartCameraSession(b);
        var path = $"/api/public/sessions/{first}/camera";
        var command = new { action = "mode" };
        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await viewer.PostAsJsonAsync(path, command)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsync($"/api/agent/sessions/{first}/camera/next", null)).StatusCode);
        clock.Now = clock.Now.AddMilliseconds(999);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await other.PostAsJsonAsync(path, command)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await other.PostAsJsonAsync($"/api/public/sessions/{second}/camera", command)).StatusCode);
        clock.Now = clock.Now.AddMilliseconds(1);
        Assert.Equal(HttpStatusCode.Accepted, (await viewer.PostAsJsonAsync(path, command)).StatusCode);
    }

    [Fact]
    public async Task CameraRightsEndAtGuestExpiryAndOnlyFilteredResultsReachViewers()
    {
        using var factory = new TestFactory();
        var clock = new GuestClock();
        using var site = WithGuest(factory, clock);
        using var owner = GuestClient(site);
        using var other = GuestClient(site);
        using var viewer = site.CreateClient();
        var id = await StartCameraSession(owner);
        var path = $"/api/public/sessions/{id}";
        var camera = $"/api/agent/sessions/{id}/camera";
        var status = new
        {
            available = true,
            message = "Caméra\r\n\t\0\u001b" + new string('x', 90),
            players = new[] { "Ahri", "Pseudo#TAG", "Ashe\n", new string('a', 55), "Vi", "Lux", "Jinx", "Vex", "Senna", "Sion", "Extra" }
        };
        (await viewer.PostAsJsonAsync(path + "/camera", new { action = "mode" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await viewer.PostAsync(camera + "/next", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await viewer.PostAsJsonAsync(camera + "/result", status)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync(camera + "/next", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(camera + "/result", status)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(camera + "/next", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(camera + "/result", status)).StatusCode);

        var result = (await viewer.GetFromJsonAsync<JsonElement>(path)).GetProperty("camera");
        Assert.True(result.GetProperty("available").GetBoolean());
        Assert.Equal("Caméra" + new string('x', 74), result.GetProperty("message").GetString());
        var names = result.GetProperty("players").EnumerateArray().Select(p => p.GetString()!).ToArray();
        Assert.Equal(10, names.Length);
        Assert.Equal("Ahri", names[0]);
        Assert.Empty(names[1]);
        Assert.Equal("Lux", names[5]);
        Assert.Equal("Sion", names[9]);
        Assert.All(names, name =>
        {
            Assert.InRange(name.Length, 0, 48);
            Assert.DoesNotContain(name, char.IsControl);
        });

        var unavailable = new { available = false, message = "Indisponible", players = (string[]?)null };
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync(camera + "/result", unavailable)).StatusCode);
        var latest = (await viewer.GetFromJsonAsync<JsonElement>(path)).GetProperty("camera");
        Assert.False(latest.GetProperty("available").GetBoolean());
        Assert.Equal(JsonValueKind.Null, latest.GetProperty("players").ValueKind);
        clock.Now = Deadline;
        await AssertExpired(await owner.PostAsync(camera + "/next", null));
        await AssertExpired(await owner.PostAsJsonAsync(camera + "/result", status));
    }
}
