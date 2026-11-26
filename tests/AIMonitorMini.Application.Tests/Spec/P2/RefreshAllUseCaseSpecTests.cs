using System.Reflection;
using AIMonitorMini.Application.Providers;
using AIMonitorMini.Domain;

namespace AIMonitorMini.Application.Tests.Spec.P2;

/// <summary>
/// SPEC_MINI V5 + K9 + K11 + K25 (+ V4 ids). Client order given to the use case is claude, openai, agy.
/// Per K27(1) the use case takes ProviderRegistration(Id, Name, Client) and keys results by Id.
/// </summary>
public sealed class RefreshAllUseCaseSpecTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static readonly DateTimeOffset Now = new(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);

    private static RefreshAllUseCase Create(
        P2FakeClient claude, P2FakeClient openai, P2FakeClient agy, TimeSpan? timeout = null) =>
        new(Registrations(claude, openai, agy), new P2FakeClock(Now), timeout ?? ShortTimeout);

    // SPEC K27(1): registrations carry the id (key) and display name.
    private static ProviderRegistration[] Registrations(P2FakeClient claude, P2FakeClient openai, P2FakeClient agy) =>
    [
        new("claude", "Claude", claude),
        new("openai", "Codex", openai),
        new("agy", "Antigravity", agy),
    ];

    private static async Task<IReadOnlyDictionary<string, ProviderSnapshot>> Run(RefreshAllUseCase useCase)
    {
        using var cts = new CancellationTokenSource(Guard);
        // WaitAsync: a use case that never returns (hung client awaited forever) must fail the test, not hang it.
        return await useCase.RefreshAsync(ProviderSnapshotRequest.Default, cts.Token).WaitAsync(Guard);
    }

    [Fact]
    public async Task All_ok_returns_three_snapshots_keyed_by_provider_id()
    {
        var useCase = Create(P2FakeClient.Ok("claude", 11), P2FakeClient.Ok("openai", 22), P2FakeClient.Ok("agy", 33));

        var result = await Run(useCase);

        // SPEC V4 + V5: ids are claude / openai / agy; result is a dictionary keyed by provider id.
        Assert.Equal(["agy", "claude", "openai"], result.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(11, result["claude"].Meters[0].Percent);
        Assert.Equal(22, result["openai"].Meters[0].Percent);
        Assert.Equal(33, result["agy"].Meters[0].Percent);
    }

    [Fact]
    public async Task All_three_clients_are_called_concurrently()
    {
        // SPEC V5: "เรียก 3 client พร้อมกัน" - every client must have started before any may finish.
        var gate = new TaskCompletionSource<ProviderSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        P2FakeClient Make(string id) => new(async (_, _) =>
        {
            await gate.Task;
            return P2FakeClient.OkSnapshot(id);
        });
        var claude = Make("claude");
        var openai = Make("openai");
        var agy = Make("agy");
        var useCase = Create(claude, openai, agy, TimeSpan.FromSeconds(30));

        var run = Run(useCase);
        await Task.WhenAll(claude.Started.Task, openai.Started.Task, agy.Started.Task).WaitAsync(Guard);
        Assert.False(run.IsCompleted);

        gate.SetResult(P2FakeClient.OkSnapshot("x"));
        var result = await run;
        Assert.Equal(3, result.Count);
        Assert.Equal(1, claude.Calls);
        Assert.Equal(1, openai.Calls);
        Assert.Equal(1, agy.Calls);
    }

    [Fact]
    public async Task Client_that_throws_gets_error_snapshot_and_others_are_unaffected()
    {
        var claude = P2FakeClient.Ok("claude", 11);
        var openai = P2FakeClient.Throws(new InvalidOperationException("boom secret-token-123"));
        var agy = P2FakeClient.Ok("agy", 33);

        var result = await Run(Create(claude, openai, agy));

        // SPEC V5 / K1(2): thrown -> Error = "Refresh failed" on that provider only.
        Assert.Equal(3, result.Count);
        var failed = result["openai"];
        Assert.Equal("openai", failed.ProviderId);
        Assert.Equal("Refresh failed", failed.Error);
        Assert.False(failed.Ok);
        // SPEC G6 (no secrets leaked): the exception message is not echoed.
        Assert.DoesNotContain("secret-token-123", failed.Error);
        Assert.Equal(11, result["claude"].Meters[0].Percent);
        Assert.Equal(33, result["agy"].Meters[0].Percent);
        Assert.True(result["claude"].Ok);
        Assert.True(result["agy"].Ok);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Failure_of_any_single_position_maps_to_that_provider_id(int failingIndex)
    {
        string[] ids = ["claude", "openai", "agy"];
        var clients = ids.Select((id, i) => i == failingIndex
            ? P2FakeClient.Throws(new IOException("x"))
            : P2FakeClient.Ok(id)).ToArray();

        var result = await Run(Create(clients[0], clients[1], clients[2]));

        // SPEC V5 + V4: the error snapshot is stored under the failing provider's own id.
        Assert.Equal("Refresh failed", result[ids[failingIndex]].Error);
        Assert.Equal(ids[failingIndex], result[ids[failingIndex]].ProviderId);
        foreach (var id in ids.Where((_, i) => i != failingIndex))
        {
            Assert.True(result[id].Ok);
        }
    }

    [Fact]
    public async Task Client_that_hangs_past_timeout_gets_Timed_out_and_its_token_is_cancelled()
    {
        var claude = P2FakeClient.Ok("claude", 11);
        var openai = P2FakeClient.HangsUntilCancelled();
        var agy = P2FakeClient.Ok("agy", 33);

        var result = await Run(Create(claude, openai, agy));

        // SPEC K11: timeout cancels that client's token and records "Timed out" (not "Refresh failed", even though a
        // cooperative client reacts to the cancel by throwing OperationCanceledException).
        Assert.Equal("Timed out", result["openai"].Error);
        Assert.Equal("openai", result["openai"].ProviderId);
        Assert.True(openai.ReceivedToken.IsCancellationRequested);
        Assert.True(result["claude"].Ok);
        Assert.True(result["agy"].Ok);
        Assert.False(claude.ReceivedToken.IsCancellationRequested);
        Assert.False(agy.ReceivedToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Uncooperative_client_is_not_awaited_and_its_late_result_is_discarded()
    {
        var gate = new TaskCompletionSource<ProviderSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var agy = P2FakeClient.Gated(gate);

        var result = await Run(Create(P2FakeClient.Ok("claude"), P2FakeClient.Ok("openai"), agy));

        // SPEC K11: "ไม่รอ client ต่อ (ผลที่มาช้าทิ้ง)" - RefreshAsync returned although the client never finished.
        Assert.False(gate.Task.IsCompleted);
        Assert.Equal("Timed out", result["agy"].Error);
        Assert.True(agy.ReceivedToken.IsCancellationRequested);

        gate.SetResult(P2FakeClient.OkSnapshot("agy", 99));
        await Task.Delay(100);

        Assert.Equal("Timed out", result["agy"].Error);
        Assert.Empty(result["agy"].Meters);
        Assert.True(result["claude"].Ok);
        Assert.True(result["openai"].Ok);
    }

    [Fact]
    public async Task Timeout_is_per_client_so_a_slow_client_inside_its_budget_is_kept()
    {
        // SPEC V5/K11: each client has its own budget.
        var slow = new P2FakeClient(async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), token);
            return P2FakeClient.OkSnapshot("agy", 44);
        });

        var result = await Run(Create(P2FakeClient.Ok("claude"), P2FakeClient.Ok("openai"), slow, TimeSpan.FromSeconds(5)));

        Assert.True(result["agy"].Ok);
        Assert.Equal(44, result["agy"].Meters[0].Percent);
    }

    [Fact]
    public async Task Caller_cancellation_throws_OperationCanceled_with_no_partial_result()
    {
        var claude = P2FakeClient.Ok("claude");
        var openai = P2FakeClient.HangsUntilCancelled();
        var agy = P2FakeClient.HangsUntilCancelled();
        var useCase = Create(claude, openai, agy, TimeSpan.FromSeconds(30));
        using var cts = new CancellationTokenSource();

        var run = useCase.RefreshAsync(ProviderSnapshotRequest.Default, cts.Token);
        await Task.WhenAll(openai.Started.Task, agy.Started.Task).WaitAsync(Guard);
        await cts.CancelAsync();

        // SPEC K11: caller cancel -> OperationCanceledException (not a dictionary, not "Refresh failed").
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Guard));
        Assert.True(openai.ReceivedToken.IsCancellationRequested);
        Assert.True(agy.ReceivedToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Caller_cancellation_with_an_uncooperative_client_still_throws_OperationCanceled()
    {
        var gate = new TaskCompletionSource<ProviderSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stuck = P2FakeClient.Gated(gate);
        var useCase = Create(P2FakeClient.Ok("claude"), P2FakeClient.Ok("openai"), stuck, TimeSpan.FromSeconds(30));
        using var cts = new CancellationTokenSource();

        var run = useCase.RefreshAsync(ProviderSnapshotRequest.Default, cts.Token);
        await stuck.Started.Task.WaitAsync(Guard);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Guard));
    }

    [Fact]
    public async Task Already_cancelled_token_throws_OperationCanceled()
    {
        var useCase = Create(P2FakeClient.Ok("claude"), P2FakeClient.Ok("openai"), P2FakeClient.Ok("agy"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => useCase.RefreshAsync(ProviderSnapshotRequest.Default, cts.Token));
    }

    [Fact]
    public async Task One_throw_and_one_timeout_are_reported_independently_of_the_success()
    {
        var gate = new TaskCompletionSource<ProviderSnapshot>();
        var result = await Run(Create(
            P2FakeClient.Throws(new InvalidOperationException()),
            P2FakeClient.Gated(gate),
            P2FakeClient.Ok("agy", 5)));

        Assert.Equal("Refresh failed", result["claude"].Error);
        Assert.Equal("Timed out", result["openai"].Error);
        Assert.True(result["agy"].Ok);
    }

    [Fact]
    public async Task Each_call_runs_a_fresh_round_against_all_clients()
    {
        // SPEC K9: one round per RefreshAsync; no state leaks between rounds.
        var claude = P2FakeClient.Ok("claude");
        var useCase = Create(claude, P2FakeClient.Ok("openai"), P2FakeClient.Ok("agy"));

        await Run(useCase);
        var second = await Run(useCase);

        Assert.Equal(2, claude.Calls);
        Assert.Equal(3, second.Count);
    }

    [Fact]
    public async Task Request_is_passed_to_every_client_unchanged()
    {
        var claude = P2FakeClient.Ok("claude");
        var openai = P2FakeClient.Ok("openai");
        var agy = P2FakeClient.Ok("agy");
        var request = new ProviderSnapshotRequest();
        var useCase = Create(claude, openai, agy);

        await useCase.RefreshAsync(request, CancellationToken.None);

        // SPEC K27(7)
        Assert.Same(request, claude.ReceivedRequest);
        Assert.Same(request, openai.ReceivedRequest);
        Assert.Same(request, agy.ReceivedRequest);
    }

    [Fact]
    public async Task Client_throwing_OperationCanceled_without_caller_cancel_or_timeout_is_Refresh_failed()
    {
        var openai = P2FakeClient.Throws(new OperationCanceledException());

        var result = await Run(Create(P2FakeClient.Ok("claude"), openai, P2FakeClient.Ok("agy"), TimeSpan.FromSeconds(30)));

        // SPEC K27(6)
        Assert.Equal("Refresh failed", result["openai"].Error);
        Assert.True(result["claude"].Ok);
        Assert.True(result["agy"].Ok);
    }

    [Fact]
    public async Task Result_key_comes_from_registration_id_not_from_snapshot_or_position()
    {
        // SPEC K27(1): "ผลลัพธ์ key ด้วย Id".
        var useCase = new RefreshAllUseCase(
            [new ProviderRegistration("agy", "Antigravity", P2FakeClient.Throws(new IOException()))],
            new P2FakeClock(Now),
            ShortTimeout);

        var result = await Run(useCase);

        Assert.Equal(["agy"], result.Keys);
        Assert.Equal("agy", result["agy"].ProviderId);
    }

    [Fact]
    public async Task Clients_excluded_by_the_request_are_absent_and_not_called()
    {
        var claude = P2FakeClient.Ok("claude");
        var openai = P2FakeClient.Ok("openai");
        var agy = P2FakeClient.Ok("agy");
        var useCase = Create(claude, openai, agy);

        var disabled = await useCase.RefreshAsync(new ProviderSnapshotRequest(["openai"]), CancellationToken.None);
        var only = await useCase.RefreshAsync(new ProviderSnapshotRequest(onlyProviderId: "agy"), CancellationToken.None);

        // SPEC K32.2: excluded clients are skipped and absent from the result.
        Assert.Equal(["agy", "claude"], disabled.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.Equal(["agy"], only.Keys);
        Assert.Equal(0, openai.Calls);
    }

    [Fact]
    public async Task Token_is_already_cancelled_when_Timed_out_is_returned_for_an_uncooperative_client()
    {
        // SPEC K39.1: a single timer; the client's token is cancelled BEFORE "Timed out" is returned.
        var agy = new P2FakeClient((_, _) => new TaskCompletionSource<ProviderSnapshot>().Task);

        var result = await Run(Create(P2FakeClient.Ok("claude"), P2FakeClient.Ok("openai"), agy));

        // Checked synchronously right after RefreshAsync returned: no waiting, no polling.
        Assert.Equal("Timed out", result["agy"].Error);
        Assert.True(agy.ReceivedToken.IsCancellationRequested);
    }

    [Fact]
    public async Task Stress_every_timed_out_round_has_the_client_token_cancelled_when_it_returns()
    {
        const int rounds = 200;
        var cancelled = 0;
        var timedOut = 0;

        // SPEC K39.1: 200 rounds x 30 ms, run concurrently to add scheduling jitter.
        await Task.WhenAll(Enumerable.Range(0, rounds).Select(async _ =>
        {
            var never = new P2FakeClient((_, _) => new TaskCompletionSource<ProviderSnapshot>().Task);
            var useCase = new RefreshAllUseCase(
                [new ProviderRegistration("agy", "Antigravity", never)],
                new P2FakeClock(Now),
                TimeSpan.FromMilliseconds(30));

            var result = await useCase.RefreshAsync(ProviderSnapshotRequest.Default, CancellationToken.None).WaitAsync(Guard);

            if (result["agy"].Error == "Timed out")
            {
                Interlocked.Increment(ref timedOut);
            }

            if (never.ReceivedToken.IsCancellationRequested)
            {
                Interlocked.Increment(ref cancelled);
            }
        }));

        Assert.Equal(rounds, timedOut);
        Assert.Equal(rounds, cancelled);
    }

    [Fact]
    public async Task Stress_cooperative_hang_is_Timed_out_never_Refresh_failed()
    {
        const int rounds = 200;
        var wrong = 0;

        await Task.WhenAll(Enumerable.Range(0, rounds).Select(async _ =>
        {
            var useCase = new RefreshAllUseCase(
                [new ProviderRegistration("openai", "Codex", P2FakeClient.HangsUntilCancelled())],
                new P2FakeClock(Now),
                TimeSpan.FromMilliseconds(30));

            var result = await useCase.RefreshAsync(ProviderSnapshotRequest.Default, CancellationToken.None).WaitAsync(Guard);

            if (result["openai"].Error != "Timed out")
            {
                Interlocked.Increment(ref wrong);
            }
        }));

        Assert.Equal(0, wrong); // SPEC K39.1 / K11: one timer, so no race that yields "Refresh failed".
    }

    [Fact]
    public void Default_per_client_timeout_is_sixty_seconds()
    {
        var useCase = new RefreshAllUseCase([], new P2FakeClock(Now));

        // SPEC V5/K25/K27: default 60 s. White-box on purpose (no 60 s real wait): the use case must hold exactly
        // one TimeSpan of 60 s (field or property). K25 says the default is a ctor default, so also accept that.
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var held = typeof(RefreshAllUseCase).GetFields(all).Where(f => f.FieldType == typeof(TimeSpan)).Select(f => (TimeSpan)f.GetValue(useCase)!)
            .Concat(typeof(RefreshAllUseCase).GetProperties(all).Where(p => p.PropertyType == typeof(TimeSpan) && p.GetIndexParameters().Length == 0)
                .Select(p => (TimeSpan)p.GetValue(useCase)!))
            .ToList();

        Assert.Contains(TimeSpan.FromSeconds(60), held);
        Assert.DoesNotContain(TimeSpan.FromSeconds(30), held);
    }
}
