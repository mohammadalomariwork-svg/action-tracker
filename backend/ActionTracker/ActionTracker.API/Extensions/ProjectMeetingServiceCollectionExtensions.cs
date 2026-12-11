using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings.Services;
using ActionTracker.Infrastructure.ProjectMeetings;

namespace ActionTracker.API.Extensions;

/// <summary>
/// WO-2026-14 MM-2: the meetings of a project and the import of their minutes. The extraction runs
/// on the Hangfire server of <see cref="DataSyncServiceCollectionExtensions"/> (queue "default"); in
/// the Testing environment the steps are recorded and run by the tests.
/// </summary>
public static class ProjectMeetingServiceCollectionExtensions
{
    public static IServiceCollection AddProjectMeetingServices(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddScoped<IProjectMeetingService, ProjectMeetingService>();
        services.AddScoped<IProjectMeetingReviewService, ProjectMeetingReviewService>();   // MM-3
        services.AddScoped<IMeetingExtractionJob, MeetingExtractionJob>();
        services.AddScoped<IProjectMeetingImportLock, ProjectMeetingImportLock>();
        services.AddScoped<MeetingExtractionHangfireJob>();

        if (environment.IsEnvironment(DataSyncServiceCollectionExtensions.TestingEnvironment))
            services.AddSingleton<IMeetingExtractionQueue, RecordingMeetingExtractionQueue>();
        else
            services.AddSingleton<IMeetingExtractionQueue, HangfireMeetingExtractionQueue>();
        return services;
    }
}
