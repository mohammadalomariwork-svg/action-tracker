namespace ActionTracker.Application.Common.Interfaces;

/// <summary>
/// Whether the code runs outside any HTTP request — a background job (Hangfire), a startup seeder, a
/// console host. Paths that must never be reachable from a request (the weekly snapshot, WO-2026-12 F-7)
/// refuse when <see cref="IsBackground"/> is false, whoever is signed in.
/// </summary>
public interface IBackgroundContext
{
    bool IsBackground { get; }
}
