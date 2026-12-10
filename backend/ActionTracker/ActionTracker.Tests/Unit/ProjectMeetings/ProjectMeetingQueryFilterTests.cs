using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-2: the query filters of meetings and their proposed actions follow the project —
/// a removed meeting, a meeting of a deleted project and a meeting of a private workspace the
/// reader is not part of are not found (the Admin role included); a project role in the private
/// workspace is enough. The routes check the project first, so this is the layer under them.
/// </summary>
public class ProjectMeetingQueryFilterTests
{
    private const string PrivLead = "mf-privlead", PrivAdmin = "mf-privadmin", PrivMember = "mf-privmember",
        PrivViewer = "mf-privviewer", Outsider = "mf-outsider", AdminUser = "mf-admin";

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly Guid _public = Guid.NewGuid(), _private = Guid.NewGuid(), _removed = Guid.NewGuid(), _ofDeletedProject = Guid.NewGuid();

    public ProjectMeetingQueryFilterTests()
    {
        using var db = Context(null);
        foreach (var id in new[] { PrivLead, PrivAdmin, PrivMember, PrivViewer, Outsider, AdminUser })
            db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@test.invalid", IsActive = true, CreatedAt = DateTime.UtcNow });
        TestRoles.Grant(db, AdminUser, AppRoles.Admin);

        var pub = new Workspace { Id = Guid.NewGuid(), Title = "Public", OrganizationUnit = "x", CreatedAt = DateTime.UtcNow };
        var priv = new Workspace { Id = Guid.NewGuid(), Title = "Private", OrganizationUnit = "x", IsPrivate = true, CreatedAt = DateTime.UtcNow };
        priv.Admins.Add(new WorkspaceAdmin { WorkspaceId = priv.Id, AdminUserId = PrivAdmin, AdminUserName = PrivAdmin });
        priv.Members.Add(new WorkspaceMember { WorkspaceId = priv.Id, UserId = PrivMember, UserName = PrivMember });
        db.Workspaces.AddRange(pub, priv);

        var pubProject = Project(pub.Id, Outsider);
        var deletedProject = Project(pub.Id, Outsider);
        deletedProject.IsDeleted = true;
        var privProject = Project(priv.Id, PrivLead);
        privProject.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = privProject.Id, UserId = PrivViewer, Role = ProjectMemberRole.Viewer });
        db.Projects.AddRange(pubProject, deletedProject, privProject);

        db.ProjectMeetings.AddRange(
            Meeting(_public, pubProject.Id, Outsider),
            Meeting(_private, privProject.Id, PrivLead),
            Meeting(_removed, pubProject.Id, Outsider, removed: true),
            Meeting(_ofDeletedProject, deletedProject.Id, Outsider));
        db.SaveChanges();
    }

    private AppDbContext Context(string? userId)
    {
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(c => c.UserId).Returns(userId);
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options, user.Object);
    }

    private static Project Project(Guid workspaceId, string lead) => new()
    {
        Id = Guid.NewGuid(), ProjectCode = "PRJ-MF-" + Guid.NewGuid().ToString("N")[..6], Name = "P", WorkspaceId = workspaceId,
        ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
        ProjectManagerUserId = lead, PlannedStartDate = new DateTime(2026, 6, 1), PlannedEndDate = new DateTime(2027, 6, 30),
        CreatedAt = DateTime.UtcNow,
    };

    private static ProjectMeeting Meeting(Guid id, Guid projectId, string uploader, bool removed = false)
    {
        var meeting = new ProjectMeeting
        {
            Id = id, ProjectId = projectId, Title = "Minutes", FileSha256 = new string('a', 64), UploadedByUserId = uploader,
            Status = ProjectMeetingStatus.ReadyForReview, CreatedAt = DateTime.UtcNow, IsDeleted = removed,
        };
        meeting.Actions.Add(new ProjectMeetingAction { Id = Guid.NewGuid(), MeetingId = id, SortOrder = 1, Title = "Action" });
        return meeting;
    }

    public static TheoryData<string?, bool> Readers => new()
    {
        { null, true },          // the system context (the job): every live meeting
        { PrivLead, true }, { PrivViewer, true }, { PrivAdmin, true }, { PrivMember, true },
        { Outsider, false }, { AdminUser, false },
    };

    [Theory]
    [MemberData(nameof(Readers))]
    public void Meetings_and_their_actions_follow_the_project(string? reader, bool seesPrivate)
    {
        using var db = Context(reader);
        var expected = seesPrivate ? new[] { _public, _private } : new[] { _public };

        db.ProjectMeetings.Select(m => m.Id).ToList().Should().BeEquivalentTo(expected);
        db.ProjectMeetingActions.Select(a => a.MeetingId).ToList().Should().BeEquivalentTo(expected);
        db.ProjectMeetings.IgnoreQueryFilters().Count().Should().Be(4, "nothing is deleted from the table");
    }
}
