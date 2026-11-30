using ActionTracker.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Milestones;

/// <summary>
/// The next milestone code (MS-YYYY-NNN), globally unique for the current year.
/// Shared by <c>MilestoneService.CreateAsync</c> and the General milestone
/// (WO-2026-11 P-4) — moved here unchanged from <c>MilestoneService</c>.
/// </summary>
public static class MilestoneCodes
{
    public static async Task<string> NextAsync(IAppDbContext db, CancellationToken ct)
    {
        // Look at ALL milestones (across every project, deleted ones included) that
        // share the "MS-YYYY-" prefix, find the highest sequence already used, and
        // increment it — this prevents collisions when multiple projects each
        // receive their first milestone in the same year.
        var year   = DateTime.UtcNow.Year;
        var prefix = $"MS-{year}-";
        var existingSequences = await db.Milestones
            .IgnoreQueryFilters()
            .Where(m => m.MilestoneCode.StartsWith(prefix))
            .Select(m => m.MilestoneCode)
            .ToListAsync(ct);

        var nextSeq = existingSequences
            .Select(code => int.TryParse(code[prefix.Length..], out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max() + 1;

        return $"{prefix}{nextSeq:D3}";
    }
}
