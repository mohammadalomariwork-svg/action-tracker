using Microsoft.Data.SqlClient;

namespace ActionTracker.Tools.DemoData;

public sealed partial class DemoLoader
{
    private static readonly (string Name, string Sql)[] CountQueries =
    [
        ("Org units", "SELECT COUNT(*) FROM OrgUnits"),
        ("Workspaces", "SELECT COUNT(*) FROM Workspaces"),
        ("Projects", "SELECT COUNT(*) FROM Projects"),
        ("Milestones", "SELECT COUNT(*) FROM Milestones"),
        ("Action items", "SELECT COUNT(*) FROM ActionItems"),
        ("  of which office actions", "SELECT COUNT(*) FROM ActionItems WHERE ProjectId IS NULL"),
        ("Sub-items", "SELECT COUNT(*) FROM ActionItemSubItems"),
        ("Action updates", "SELECT COUNT(*) FROM ActionItemComments"),
        ("Workflow requests", "SELECT COUNT(*) FROM ActionItemWorkflowRequests"),
        ("Risks and issues", "SELECT COUNT(*) FROM ProjectRisks"),
        ("Decisions", "SELECT COUNT(*) FROM ProjectDecisions"),
        ("Status updates", "SELECT COUNT(*) FROM ProjectStatusUpdates"),
        ("Dependencies", "SELECT COUNT(*) FROM ProjectDependencies"),
        ("Planning periods", "SELECT COUNT(*) FROM PlanningPeriods"),
        ("Snapshots", "SELECT COUNT(*) FROM ProjectSnapshots"),
        ("Strategic objectives", "SELECT COUNT(*) FROM StrategicObjectives"),
        ("KPIs", "SELECT COUNT(*) FROM Kpis"),
        ("KPI actuals", "SELECT COUNT(*) FROM KpiActuals"),
        ("Meetings", "SELECT COUNT(*) FROM ProjectMeetings"),
        ("E-mail links", "SELECT COUNT(*) FROM EmailLinks"),
        ("Committee inbox rows", "SELECT COUNT(*) FROM dbo.CMT_ActionsInbox"),
        ("E-mails logged as not sent", "SELECT COUNT(*) FROM EmailLogs"),
        ("In-app notifications", "SELECT COUNT(*) FROM AppNotifications"),
    ];

    public async Task<DemoManifest> ManifestAsync(DemoSettings settings)
    {
        var manifest = new DemoManifest
        {
            Database = settings.DatabaseName,
            Server = settings.DataSource,
            LoadedAtUtc = DateTime.UtcNow,
            LoadDay = _clock.Today,
            OfficeWorkspaceId = Office.WorkspaceId,
            CheckDepartmentId = Dept("FE").UnitId,
            CheckProjectId = _projects.Single(p => p.Spec.No == 1).Id,
            MeetingProjectId = _projects.Single(p => p.Spec.No == 8).Id,
            Users = Everyone.Select(u => new DemoManifest.ManifestUser
            {
                Key = u.Key, Id = u.Id, Name = u.FullName, Email = u.Email, Role = u.Role,
            }).ToList(),
        };
        await using var connection = await DemoDatabase.OpenDemoAsync(settings);
        foreach (var (name, sql) in CountQueries)
        {
            await using var command = new SqlCommand(sql, connection);
            manifest.Counts[name] = (int)(await command.ExecuteScalarAsync())!;
        }
        return manifest;
    }
}
