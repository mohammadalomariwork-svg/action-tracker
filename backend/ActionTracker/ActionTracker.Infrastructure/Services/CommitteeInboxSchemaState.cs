using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Configurations;
using ActionTracker.Infrastructure.Data.Startup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// <see cref="ICommitteeInboxSchemaState"/> (WO-2026-15 CM-1): asks INFORMATION_SCHEMA whether
/// <c>dbo.CMT_ActionsInbox</c> and every column <see cref="CommitteeInboxRow"/> maps exist. Singleton.
/// The table belongs to the committees system, so — unlike the tag tables — a found table can go
/// away: the answer is kept for <see cref="RecheckInterval"/> either way. The EF InMemory provider
/// (integration test host) always has it.
/// </summary>
public sealed class CommitteeInboxSchemaState : ICommitteeInboxSchemaState
{
    public static readonly TimeSpan RecheckInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CommitteeInboxSchemaState> _logger;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile bool _available;
    private long _checkedAtUtcTicks;   // 0 = never; read without the gate, so Interlocked

    public CommitteeInboxSchemaState(
        IServiceScopeFactory scopes, ILogger<CommitteeInboxSchemaState> logger, TimeProvider? clock = null)
    {
        _scopes = scopes;
        _logger = logger;
        _clock  = clock ?? TimeProvider.System;
    }

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        if (Fresh()) return _available;

        await _gate.WaitAsync(ct);
        try
        {
            if (Fresh()) return _available;

            var missing = await FindMissingAsync(ct);
            var available = missing.Count == 0;
            if (available != _available || Interlocked.Read(ref _checkedAtUtcTicks) == 0)
            {
                if (available)
                    _logger.LogInformation("The committee inbox table {Table} can be read.", CommitteeInboxRowConfiguration.Table);
                else
                    _logger.LogWarning(
                        "The committee inbox is off: the committees system's table is missing or changed (missing: {Missing}). " +
                        "The inbox lists nothing; convert and dismiss answer 503.", string.Join(", ", missing));
            }
            _available = available;
            Interlocked.Exchange(ref _checkedAtUtcTicks, _clock.GetUtcNow().UtcTicks);
            return _available;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _available = false;
            Interlocked.Exchange(ref _checkedAtUtcTicks, _clock.GetUtcNow().UtcTicks);
            _logger.LogWarning(ex, "Could not check whether the committee inbox table exists; the inbox stays off for now.");
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool Fresh()
    {
        var at = Interlocked.Read(ref _checkedAtUtcTicks);
        return at != 0 && _clock.GetUtcNow().UtcTicks - at < RecheckInterval.Ticks;
    }

    private async Task<IReadOnlyList<string>> FindMissingAsync(CancellationToken ct)
    {
        using var scope = _scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.Database.IsRelational())
            return [];

        var rows = await db.Database
            .SqlQueryRaw<EfDatabaseSchemaOperations.SchemaColumnRow>(
                "SELECT TABLE_SCHEMA AS [Schema], TABLE_NAME AS [Table], COLUMN_NAME AS [Column] " +
                "FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '" + CommitteeInboxRowConfiguration.Table + "'")
            .ToListAsync(ct);

        return EfDatabaseSchemaOperations.FindMissing(
            db.Model, [typeof(CommitteeInboxRow)], rows.Select(r => (r.Schema, r.Table, r.Column)));
    }
}
