using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PermissionApp.Application.Common.Outbox;
using PermissionApp.Domain.Entities;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.Tests.Support;

namespace PermissionApp.Tests.Outbox;

/// <summary>
/// The generic outbox: work queued in the same transaction as the change that needs it, then
/// done by a worker with retries. Nothing here knows about users or email.
/// </summary>
public sealed class OutboxProcessorTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _db;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero));
    private readonly RecordingHandler _handler = new("test.kind");
    private readonly OutboxSettings _settings = new() { MaxAttempts = 3, BackoffSeconds = [60, 300], LeaseSeconds = 120 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public OutboxProcessorTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _db = NewContext();
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    /// <summary>A fresh context per pass, like the worker's scope</summary>
    private async Task<int> RunOnceAsync(params IOutboxHandler[] handlers)
    {
        await using var db = NewContext();
        var processor = new OutboxProcessor(new EfOutbox(db, _clock), handlers.Length > 0 ? handlers : [_handler], _clock,
            Options.Create(_settings), NullLogger<OutboxProcessor>.Instance);
        return await processor.RunOnceAsync(Ct);
    }

    private async Task<Guid> EnqueueAsync(string kind = "test.kind")
    {
        var subject = Guid.NewGuid();
        await new EfOutbox(_db, _clock).EnqueueAsync(kind, subject, Ct);
        return subject;
    }

    private async Task<OutboxMessage> OnlyMessageAsync()
    {
        await using var db = NewContext();
        return await db.OutboxMessages.SingleAsync(Ct);
    }

    [Fact]
    public async Task Queued_work_is_handed_to_the_handler_for_its_kind_once()
    {
        var subject = await EnqueueAsync();

        Assert.Equal(1, await RunOnceAsync());
        Assert.Equal(0, await RunOnceAsync());

        Assert.Equal([subject], _handler.Handled);
        var message = await OnlyMessageAsync();
        Assert.Equal(OutboxStatus.Done, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Null(message.LeaseUntil);
    }

    [Fact]
    public async Task Work_queued_in_a_transaction_that_rolls_back_is_never_done()
    {
        var runner = new EfTransactionRunner(_db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync<bool>(async () =>
        {
            await new EfOutbox(_db, _clock).EnqueueAsync("test.kind", Guid.NewGuid(), Ct);
            throw new InvalidOperationException("the change failed");
        }, Ct));

        Assert.Equal(0, await RunOnceAsync());
        Assert.Empty(_handler.Handled);
    }

    [Fact]
    public async Task A_failure_is_retried_after_the_backoff()
    {
        await EnqueueAsync();
        _handler.FailNext(1, "SMTP 421");

        await RunOnceAsync();
        var failed = await OnlyMessageAsync();
        Assert.Equal(OutboxStatus.Pending, failed.Status);
        Assert.Equal(1, failed.Attempts);
        Assert.Equal(Now.AddSeconds(60), failed.NextAttemptAt);
        Assert.Equal("SMTP 421", failed.LastError);

        // Not due yet
        _clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(0, await RunOnceAsync());

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await RunOnceAsync());
        var done = await OnlyMessageAsync();
        Assert.Equal(OutboxStatus.Done, done.Status);
        Assert.Equal(2, done.Attempts);
        Assert.Null(done.LastError);
    }

    [Fact]
    public async Task Backoff_grows_then_stays_at_the_last_step()
    {
        _settings.MaxAttempts = 5;
        _settings.BackoffSeconds = [60, 300];
        await EnqueueAsync();
        _handler.FailNext(3, "down");

        var waits = new List<TimeSpan>();
        for (var i = 0; i < 3; i++)
        {
            var before = Now;
            await RunOnceAsync();
            var message = await OnlyMessageAsync();
            waits.Add(message.NextAttemptAt - before);
            _clock.Advance(message.NextAttemptAt - before);
        }

        Assert.Equal([TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(300), TimeSpan.FromSeconds(300)], waits);
    }

    [Fact]
    public async Task After_the_last_attempt_it_gives_up_and_tells_the_handler()
    {
        var subject = await EnqueueAsync();
        _handler.FailNext(3, "down");

        for (var i = 0; i < 3; i++)
        {
            await RunOnceAsync();
            _clock.Advance(TimeSpan.FromHours(1));
        }

        var message = await OnlyMessageAsync();
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Equal(3, message.Attempts);
        Assert.Equal([subject], _handler.GaveUp);
        // Given up: never tried again
        Assert.Equal(0, await RunOnceAsync());
        Assert.Equal(3, _handler.Attempts);
    }

    [Fact]
    public async Task Only_a_safe_reason_is_kept_never_an_exception_message()
    {
        await EnqueueAsync();
        _handler.ThrowNext(new InvalidOperationException("secret-looking detail p4ssw0rd"));

        await RunOnceAsync();

        Assert.Equal("InvalidOperationException", (await OnlyMessageAsync()).LastError);
    }

    [Fact]
    public async Task A_message_another_worker_holds_is_left_alone_until_its_lease_ends()
    {
        await EnqueueAsync();
        var message = await _db.OutboxMessages.SingleAsync(Ct);
        // Another worker claimed it a moment ago
        Assert.True(await new EfOutbox(_db, _clock).TryClaimAsync(message.Id, Now, Now.AddSeconds(120), Ct));

        Assert.Equal(0, await RunOnceAsync());
        Assert.Empty(_handler.Handled);

        // That worker died: the lease runs out and the work is picked up
        _clock.Advance(TimeSpan.FromSeconds(121));
        Assert.Equal(1, await RunOnceAsync());
        Assert.Single(_handler.Handled);
    }

    [Fact]
    public async Task A_claim_succeeds_only_once()
    {
        await EnqueueAsync();
        var id = (await _db.OutboxMessages.SingleAsync(Ct)).Id;
        var outbox = new EfOutbox(_db, _clock);

        Assert.True(await outbox.TryClaimAsync(id, Now, Now.AddSeconds(120), Ct));
        Assert.False(await outbox.TryClaimAsync(id, Now, Now.AddSeconds(120), Ct));
    }

    [Fact]
    public async Task Work_of_an_unknown_kind_fails_without_retrying()
    {
        await EnqueueAsync("nobody.handles.this");

        await RunOnceAsync();

        var message = await OnlyMessageAsync();
        Assert.Equal(OutboxStatus.Failed, message.Status);
        Assert.Equal("No handler for this kind", message.LastError);
    }

    /// <summary>Records what it was given, and fails when told to</summary>
    private sealed class RecordingHandler(string kind) : IOutboxHandler
    {
        private readonly Queue<Exception> _failures = new();

        public string Kind => kind;
        public List<Guid> Handled { get; } = [];
        public List<Guid> GaveUp { get; } = [];
        public int Attempts { get; private set; }

        public void FailNext(int times, string reason)
        {
            for (var i = 0; i < times; i++) _failures.Enqueue(new OutboxRetryException(reason));
        }

        public void ThrowNext(Exception exception) => _failures.Enqueue(exception);

        public Task HandleAsync(Guid subjectId, CancellationToken cancellationToken)
        {
            Attempts++;
            if (_failures.TryDequeue(out var failure)) throw failure;
            Handled.Add(subjectId);
            return Task.CompletedTask;
        }

        public Task OnGaveUpAsync(Guid subjectId, CancellationToken cancellationToken)
        {
            GaveUp.Add(subjectId);
            return Task.CompletedTask;
        }
    }
}
