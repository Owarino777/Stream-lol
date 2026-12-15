using System.Collections.Concurrent;
using System.Net.Http.Json;
using LoLWatch.Agent.Application;
using LoLWatch.Agent.Infrastructure;
using LoLWatch.Agent.Presentation;
using LoLWatch.Core.Application;
using LoLWatch.Web.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace LoLWatch.Agent.Tests;

public sealed partial class WebTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdminObservationUsesOneGameCameraWithOrWithoutTheConsole(bool watch)
    {
        using var factory = new TestFactory();
        using var agent = factory.AgentClient();
        using var viewer = factory.CreateClient();
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new("Bearer", TestFactory.AdminToken);
        var store = factory.Services.GetRequiredService<SessionStore>();
        var camera = new ObservationCamera();
        var obs = new WorkerTests.FakeObs();
        var worker = new AgentWorker(agent, new WorkerTests.FakeLeague(), obs, () => camera);
        using var output = new StringWriter();
        var keys = new ConcurrentQueue<ConsoleKeyInfo>();
        var console = new WatchConsole(agent, () => keys.TryDequeue(out var key) ? key : null,
            new ConsoleUi(output, new(true, false, false, true, 80)));
        using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = shutdown.Token;
        // Start at an empty prompt. Only the admin creates an observation.
        var prompt = watch ? console.PromptAsync(worker, viewer, ct) : Task.CompletedTask;
        var missions = worker.RunAsync(ct, watch);
        try
        {
            await UntilAsync(() => store.ListAgents().Count == 1, ct);
            var workstation = Assert.Single(store.ListAgents());
            Assert.False(workstation.Busy);
            Assert.True(workstation.ObsReady);
            var id = await ReadSessionId(await admin.PostAsJsonAsync("/api/admin/sessions",
                new { requestId = Guid.NewGuid(), agentId = workstation.Id, player = "Joueur#EUW" }, ct));
            await UntilAsync(() => store.Get(id)?.Camera?.Result is not null, ct);
            var status = store.Get(id)!.Camera!.Result!;
            Assert.True(status.Available);
            Assert.Equal("Ahri", status.Players![0]);
            Assert.Equal(id, worker.CurrentSession);
            var path = $"/api/public/sessions/{id}/camera";
            (await viewer.PostAsJsonAsync(path, new CameraRequest("mode"), ct)).EnsureSuccessStatusCode();
            await camera.SiteStarted.Task.WaitAsync(ct);
            if (watch)
            {
                keys.Enqueue(new('t', ConsoleKey.T, false, false, false));
                await UntilAsync(() => keys.IsEmpty, ct);
            }
            camera.ReleaseSite.SetResult(CameraResult.Success("Caméra : focus"));
            await UntilAsync(() => store.Get(id)?.Camera?.Result?.Message == "Caméra : focus", ct);
            Assert.Equal(CameraAction.NextMode, Assert.Single(camera.Commands));
            if (watch)
            {
                keys.Enqueue(new('i', ConsoleKey.I, false, false, false));
                await camera.KeyboardStarted.Task.WaitAsync(ct);
                keys.Enqueue(new('S', ConsoleKey.S, false, false, false));
                await camera.Cancelled.Task.WaitAsync(ct);
                Assert.Equal([CameraAction.NextMode, CameraAction.ToggleInterface], camera.Commands.ToArray());
            }
            else
                (await admin.PostAsync($"/api/admin/sessions/{id}/stop", null, ct)).EnsureSuccessStatusCode();
            await UntilAsync(() => store.Get(id)?.State == SessionState.Completed, ct);
            Assert.Equal(1, obs.StopCount);
            Assert.Null(store.Get(id)!.Camera);
        }
        finally
        {
            await shutdown.CancelAsync();
            try { await Task.WhenAll(missions, prompt); }
            catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        }
        if (watch) Assert.Contains("Session lancée depuis le site", output.ToString());
    }

    private static async Task UntilAsync(Func<bool> ready, CancellationToken ct)
    {
        while (!ready()) await Task.Delay(20, ct);
    }

    private sealed class ObservationCamera : IGameCamera
    {
        public string[] Champions => ["Ahri"];
        public ConcurrentQueue<CameraAction> Commands { get; } = new();
        public TaskCompletionSource SiteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<CameraResult> ReleaseSite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource KeyboardStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<bool> DetectAsync(CancellationToken ct) => Task.FromResult(true);

        public async Task<CameraResult> ExecuteAsync(CameraCommand command, CancellationToken ct)
        {
            Commands.Enqueue(command.Action);
            if (SiteStarted.TrySetResult()) return await ReleaseSite.Task.WaitAsync(ct);
            Assert.True(ReleaseSite.Task.IsCompletedSuccessfully);
            KeyboardStarted.SetResult();
            try { await Task.Delay(Timeout.Infinite, ct); }
            finally { if (ct.IsCancellationRequested) Cancelled.TrySetResult(); }
            return CameraResult.Unsupported;
        }
    }
}
