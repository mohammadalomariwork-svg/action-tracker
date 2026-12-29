using System.Text;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.KpiActuals.Interfaces;
using ActionTracker.Application.Features.StrategicPlans.Drafts;
using ActionTracker.Application.Features.StrategicPlans.Workflow;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.ActionItemSubItems.Interfaces;
using ActionTracker.Application.Features.ActionItemSubItems.Services;
using ActionTracker.Application.Features.ActionItemUpdates.Interfaces;
using ActionTracker.Application.Features.ActionItemUpdates.Services;
using ActionTracker.Application.Features.Tags.Interfaces;
using ActionTracker.Application.Features.Tags.Services;
using ActionTracker.Application.Features.ProjectClassifications.Interfaces;
using ActionTracker.Application.Features.ProjectClassifications.Services;
using ActionTracker.Application.Features.EmailTemplates;
using ActionTracker.Application.Features.MailServerConfig;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Auth.Interfaces;
using ActionTracker.Application.Features.Auth.Services;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Comments.Interfaces;
using ActionTracker.Application.Features.Comments.Services;
using ActionTracker.Application.Features.Documents.Interfaces;
using ActionTracker.Application.Features.Documents.Services;
using ActionTracker.Application.Features.ProjectRisks.Interfaces;
using ActionTracker.Application.Features.Milestones.Interfaces;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Projects.Interfaces;
using ActionTracker.Application.Features.Projects.Services;
using ActionTracker.Application.Features.Reports.Interfaces;
using ActionTracker.Application.Features.Reports.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Application.Features.Kpis.Interfaces;
using ActionTracker.Application.Features.OrgChart.Interfaces;
using ActionTracker.Application.Features.StrategicObjectives.Interfaces;
using ActionTracker.Application.Features.StrategicPlans.Interfaces;
using ActionTracker.Application.Features.UserManagement.Interfaces;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Application.RoleManagement.Services;
using ActionTracker.Application.Features.Workspaces.Services;
using InfraOrgUnitScopeResolver = ActionTracker.Infrastructure.Services.OrgUnitScopeResolver;
using InfraWorkspaceAccessResolver = ActionTracker.Infrastructure.Services.WorkspaceAccessResolver;
using InfraRoleManagementService = ActionTracker.Infrastructure.RoleManagement.RoleManagementService;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Helpers;
using ActionTracker.Infrastructure.Services;
using ActionTracker.API.Middleware;



// Aliases to distinguish the two IAuthService definitions that currently coexist:
// the original (Interfaces.IAuthService) and the new contract (Features.Auth.IAuthService).
using INewAuthService = ActionTracker.Application.Features.Auth.IAuthService;
using NewAuthService  = ActionTracker.Infrastructure.Features.Auth.AuthService;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

namespace ActionTracker.API.Extensions;

public static class ServiceCollectionExtensions
{
    // -------------------------------------------------------------------------
    // 1. JWT Authentication
    // -------------------------------------------------------------------------

    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services, IConfiguration config)
    {
        var secretKey = config["JwtSettings:SecretKey"]!;
        var issuer    = config["JwtSettings:Issuer"];
        var audience  = config["JwtSettings:Audience"];

        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme    = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey         = new SymmetricSecurityKey(
                                                  Encoding.UTF8.GetBytes(secretKey)),
                    ValidateIssuer   = true,
                    ValidIssuer      = issuer,
                    ValidateAudience = true,
                    ValidAudience    = audience,
                    ValidateLifetime = true,
                    ClockSkew        = TimeSpan.Zero,
                };
            });

        return services;
    }

    // -------------------------------------------------------------------------
    // 2. Application services (all Scoped)
    // -------------------------------------------------------------------------

    public static IServiceCollection AddApplicationServices(
        this IServiceCollection services)
    {
        // Current request user — read by AppDbContext's private-workspace filters
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        // Map IAppDbContext → AppDbContext (registered by AddDbContext)
        services.AddScoped<IAppDbContext>(sp =>
            sp.GetRequiredService<AppDbContext>());

        // Feature services — legacy contract (Interfaces.IAuthService)
        services.AddScoped<IAuthService,       AuthService>();
        services.AddScoped<IActionItemService, ActionItemService>();
        // WO-2026-12 F-5: the office scope of the createdByOfficeOf filter (AM-1 / AM-2).
        services.AddScoped<ActionTracker.Application.Features.Dashboard.Interfaces.IOfficeScopeService,
            ActionTracker.Application.Features.Dashboard.Services.OfficeScopeService>();
        // WO-2026-12 F-6: a workspace's RAG thresholds (AM-3) and office staff list
        services.AddScoped<ActionTracker.Application.Features.WorkspaceOffice.Interfaces.IWorkspaceOfficeSettingsService,
            ActionTracker.Application.Features.WorkspaceOffice.Services.WorkspaceOfficeSettingsService>();
        // WO-2026-12 F-6: the portfolio row set of the executive widgets (read through IWidgetSources.PortfolioDataAsync).
        // The concrete type too (WO-2026-12 F-7): the weekly snapshot job calls its internal entry point.
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioSource>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Portfolio.IPortfolioSource>(sp =>
            sp.GetRequiredService<ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioSource>());
        // WO-2026-12 F-7: weekly snapshots — the read side (through the caller's visibility), the write lock and
        // the background check of the job's entry point (the job itself is registered with the Data Sync jobs).
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Snapshots.IProjectSnapshotReader,
            ActionTracker.Application.Features.Dashboards.Snapshots.ProjectSnapshotReader>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Snapshots.IProjectSnapshotWriteLock,
            ActionTracker.Infrastructure.Services.ProjectSnapshotWriteLock>();
        services.AddScoped<ActionTracker.Application.Common.Interfaces.IBackgroundContext,
            ActionTracker.Infrastructure.Services.HttpBackgroundContext>();
        services.AddScoped<IActionItemSubItemService, ActionItemSubItemService>();   // WO-2026-11 A-2
        services.AddScoped<IActionItemUpdateService,  ActionItemUpdateService>();    // WO-2026-11 A-3
        // Tags (WO-2026-11 A-5) — the schema check is process-wide, the service per request
        services.AddSingleton<ITagSchemaState,        TagSchemaState>();
        services.AddScoped<IActionItemTagService,     ActionItemTagService>();
        services.AddScoped<IDashboardService,  DashboardService>();
        services.AddScoped<IDashboardAnalyticsService, DashboardAnalyticsService>();
        // Dashboard definitions, assignments and user groups (WO-2026-11 D-1)
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Interfaces.IDashboardViewerService, ActionTracker.Application.Features.Dashboards.Services.DashboardViewerService>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Interfaces.IDashboardAdminService,  ActionTracker.Application.Features.Dashboards.Services.DashboardAdminService>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Interfaces.IUserGroupService,       ActionTracker.Application.Features.Dashboards.Services.UserGroupService>();
        // The builder (WO-2026-11 D-4): the save's version check (a conditional update in the save's transaction) and the preview
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Interfaces.IDashboardVersionLock,   ActionTracker.Infrastructure.Services.DashboardVersionLock>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Interfaces.IDashboardPreviewService, ActionTracker.Application.Features.Dashboards.Services.DashboardPreviewService>();
        // Widget data (WO-2026-11 D-2): every IWidgetDataProvider of the Application assembly, one per catalogue key
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Widgets.IWidgetSourceFactory, ActionTracker.Application.Features.Dashboards.Widgets.WidgetSourceFactory>();
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Widgets.IWidgetDataService,   ActionTracker.Application.Features.Dashboards.Widgets.WidgetDataService>();
        // WO-2026-11 D-5: the deeper drill-down levels (a project's milestones, a KPI's targets and actuals)
        services.AddScoped<ActionTracker.Application.Features.Dashboards.Widgets.IWidgetDrillService,  ActionTracker.Application.Features.Dashboards.Widgets.WidgetDrillService>();
        foreach (var provider in typeof(ActionTracker.Application.Features.Dashboards.Widgets.IWidgetDataProvider).Assembly.GetTypes()
                     .Where(t => t is { IsClass: true, IsAbstract: false }
                         && typeof(ActionTracker.Application.Features.Dashboards.Widgets.IWidgetDataProvider).IsAssignableFrom(t)))
            services.AddScoped(typeof(ActionTracker.Application.Features.Dashboards.Widgets.IWidgetDataProvider), provider);
        services.AddScoped<IReportService,     ReportService>();
        services.AddScoped<IDocumentService,    DocumentService>();
        services.AddScoped<ICommentService,     CommentService>();
        services.AddScoped<IProjectService,     ProjectService>();
        services.AddScoped<IProjectClassificationService, ProjectClassificationService>();   // WO-2026-11 P-1
        services.AddScoped<ActionTracker.Application.Features.ProjectPeople.Interfaces.IProjectAccessService, ActionTracker.Application.Features.ProjectPeople.Services.ProjectAccessService>();   // WO-2026-11 P-2
        services.AddScoped<ActionTracker.Application.Features.ProjectPeople.Interfaces.IProjectPeopleService, ActionTracker.Application.Features.ProjectPeople.Services.ProjectPeopleService>();   // WO-2026-11 P-2
        services.AddScoped<IMilestoneService,   MilestoneService>();
        services.AddScoped<IProjectRiskService, ProjectRiskService>();
        // WO-2026-12 F-2: project status updates; the request's 24-hour check is one conditional insert
        services.AddScoped<ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces.IProjectStatusUpdateService, ActionTracker.Application.Features.ProjectStatusUpdates.Services.ProjectStatusUpdateService>();
        services.AddScoped<ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces.IStatusUpdateRequestRecorder, ActionTracker.Infrastructure.Services.StatusUpdateRequestRecorder>();
        // WO-2026-12 F-3: project decisions
        services.AddScoped<ActionTracker.Application.Features.ProjectDecisions.Interfaces.IProjectDecisionService, ActionTracker.Application.Features.ProjectDecisions.Services.ProjectDecisionService>();
        // WO-2026-12 F-4: dependencies (display only; creations serialised by an application lock) and planning periods
        services.AddScoped<ActionTracker.Application.Features.ProjectDependencies.Interfaces.IProjectDependencyService, ActionTracker.Application.Features.ProjectDependencies.Services.ProjectDependencyService>();
        services.AddScoped<ActionTracker.Application.Features.ProjectDependencies.Interfaces.IProjectDependencyWriteLock, ActionTracker.Infrastructure.Services.ProjectDependencyWriteLock>();
        services.AddScoped<ActionTracker.Application.Features.PlanningPeriods.Interfaces.IPlanningPeriodService, ActionTracker.Application.Features.PlanningPeriods.Services.PlanningPeriodService>();
        // WO-2026-13 O-1: where the caller may create (shared with WO-2026-15 CM-1) and the Outlook add-in's reads
        services.AddScoped<ActionTracker.Application.Features.CreateTargets.Interfaces.ICreateTargetsService, ActionTracker.Application.Features.CreateTargets.Services.CreateTargetsService>();
        services.AddScoped<ActionTracker.Application.Features.OutlookAddin.Interfaces.IOutlookAddinService, ActionTracker.Application.Features.OutlookAddin.Services.OutlookAddinService>();
        // WO-2026-13 O-2: convert an e-mail (the web create services, the link, then the files)
        services.AddScoped<ActionTracker.Application.Features.OutlookAddin.Interfaces.IEmailConversionService, ActionTracker.Application.Features.OutlookAddin.Services.EmailConversionService>();
        // WO-2026-15 CM-1: the committee inbox (reads the committees system's table; the writer is its only UPDATE path)
        services.AddScoped<ActionTracker.Application.Features.CommitteeInbox.Interfaces.ICommitteeInboxService, ActionTracker.Application.Features.CommitteeInbox.Services.CommitteeInboxService>();
        services.AddScoped<ActionTracker.Application.Features.CommitteeInbox.Interfaces.ICommitteeInboxWriter, ActionTracker.Infrastructure.Services.CommitteeInboxWriter>();
        services.AddSingleton<ActionTracker.Application.Features.CommitteeInbox.Interfaces.ICommitteeInboxSchemaState, ActionTracker.Infrastructure.Services.CommitteeInboxSchemaState>();

        // Work calendars — the cache is process-wide, the service per request
        services.AddSingleton<WorkCalendarCache>();
        services.AddScoped<IWorkCalendarService, WorkCalendarService>();

        // Workflow
        services.AddScoped<IActionItemWorkflowService, ActionItemWorkflowService>();
        services.AddScoped<IWorkflowNotificationHelper, WorkflowNotificationHelper>();
        services.AddScoped<IProjectWorkflowService, ProjectWorkflowService>();
        services.AddScoped<IApprovalAuthorityResolver, ApprovalAuthorityResolver>();
        services.AddScoped<IStrategicPlanWorkflowService, StrategicPlanWorkflowService>();
        services.AddScoped<IStrategicPlanApproverService, StrategicPlanApproverService>();
        services.AddScoped<IStrategicPlanLockGuard, StrategicPlanLockGuard>();
        services.AddScoped<IStrategicPlanDraftService, StrategicPlanDraftService>();

        // KPI Actuals (CR-001-F)
        services.AddScoped<KpiActualService>();
        services.AddScoped<IKpiActualService>(sp => sp.GetRequiredService<KpiActualService>());
        services.AddScoped<IKpiActualWorkflowService, KpiActualWorkflowService>();

        // Permissions Management
        services.AddScoped<IRolePermissionService,          RolePermissionService>();
        services.AddScoped<IUserPermissionOverrideService,  UserPermissionOverrideService>();
        services.AddScoped<IEffectivePermissionService,     EffectivePermissionService>();
        services.AddScoped<IPermissionCatalogService,       PermissionCatalogService>();
        services.AddScoped<IOrgUnitScopeResolver,           InfraOrgUnitScopeResolver>();
        services.AddScoped<IWorkspaceAccessResolver,        InfraWorkspaceAccessResolver>();
        services.AddScoped<IStrategicScopeService,          StrategicScopeService>();

        // Role Management
        services.AddScoped<IRoleManagementService,          InfraRoleManagementService>();

        // New auth contract (Application.Features.Auth.IAuthService)
        services.AddScoped<INewAuthService, NewAuthService>();

        // Helpers
        services.AddScoped<JwtHelper>();
        services.AddScoped<JwtTokenHelper>();
        services.AddScoped<CsvExportHelper>();

        // Middleware (IMiddleware implementations require explicit DI registration)
        services.AddTransient<ExceptionMiddleware>();
        services.AddTransient<RequestLoggingMiddleware>();

        return services;
    }

    // -------------------------------------------------------------------------
    // 3. Swagger with Bearer JWT security
    // -------------------------------------------------------------------------

    public static IServiceCollection AddSwaggerWithJwt(
        this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title   = "Action Tracker API",
                Version = "v1",
            });

            var securityScheme = new OpenApiSecurityScheme
            {
                Name         = "Authorization",
                Description  = "Enter: Bearer {token}",
                Type         = SecuritySchemeType.Http,
                Scheme       = "bearer",
                BearerFormat = "JWT",
                In           = ParameterLocation.Header,
                Reference    = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id   = "Bearer",
                },
            };

            options.AddSecurityDefinition("Bearer", securityScheme);

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                { securityScheme, Array.Empty<string>() },
            });

            // Prevent schema ID collisions when two features share a DTO name
            // (e.g. Features.StrategicObjectives.DTOs.StrategicObjectiveDto vs
            //       Features.Projects.DTOs.StrategicObjectiveDto).
            options.CustomSchemaIds(type => type.FullName?.Replace("+", "."));
        });

        return services;
    }

    // -------------------------------------------------------------------------
    // 4. CORS policy
    // -------------------------------------------------------------------------

    public static IServiceCollection AddCorsPolicy(
        this IServiceCollection services, IConfiguration config)
    {
        var allowedOrigins = config
            .GetSection("AllowedOrigins")
            .Get<string[]>() ?? Array.Empty<string>();

        services.AddCors(options =>
            options.AddPolicy("ActionTrackerCors", policy =>
                policy
                    .WithOrigins(allowedOrigins)
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .AllowCredentials()));

        return services;
    }

    // -------------------------------------------------------------------------
    // 6. User Management feature
    // -------------------------------------------------------------------------

    public static IServiceCollection AddUserManagement(this IServiceCollection services)
    {
        services.AddScoped<IUserManagementService, UserManagementService>();
        return services;
    }

    // -------------------------------------------------------------------------
    // 5. ASP.NET Core Identity
    // -------------------------------------------------------------------------

    public static IServiceCollection AddIdentityConfiguration(
        this IServiceCollection services, IConfiguration config)
    {
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength        = 8;
                options.Password.RequireDigit          = true;
                options.Password.RequireUppercase      = true;
                options.Password.RequireLowercase      = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }

    // -------------------------------------------------------------------------
    // 7. Admin panel services (OrgUnit, StrategicObjective, Kpi)
    // -------------------------------------------------------------------------

    public static IServiceCollection AddAdminPanelServices(this IServiceCollection services)
    {
        services.AddScoped<IUserLookupService,         UserLookupService>();
        services.AddScoped<IUserRoleService,           UserRoleService>();     // WO-2026-11 A-4
        services.AddScoped<IOrgUnitService,            OrgUnitService>();
        services.AddScoped<IStrategicObjectiveService, StrategicObjectiveService>();
        services.AddScoped<IStrategicPlanService,      StrategicPlanService>();
        services.AddScoped<IKpiService,                KpiService>();
        services.AddScoped<IWorkspaceService,          WorkspaceService>();
        // WO-2026-16 SW-1: one workspace write at a time where the parent-link rules look
        services.AddScoped<ActionTracker.Application.Features.Workspaces.Interfaces.IWorkspaceHierarchyWriteLock, ActionTracker.Infrastructure.Services.WorkspaceHierarchyWriteLock>();
        return services;
    }

    // -------------------------------------------------------------------------
    // 8. Projects feature services (B-P11)
    //    Grouped separately to avoid confusion with the admin-panel
    //    IStrategicObjectiveService (Guid PK) registered above.
    // -------------------------------------------------------------------------

    /// <summary>
    /// Registers all Projects-feature application services (B-P07 – B-P09).
    /// Type aliases at the top of this file resolve the name collision between
    /// the admin-panel <c>IStrategicObjectiveService</c> (Guid PK) and the
    /// workspace-scoped one (int PK) used by the Projects feature.
    /// </summary>

    // -------------------------------------------------------------------------
    // 9. Email services (B-EN-02)
    // -------------------------------------------------------------------------

    public static IServiceCollection AddEmailServices(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SmtpSettings>(configuration.GetSection("Smtp"));
        services.Configure<AppSettings>(configuration.GetSection("App"));
        // WO-2026-11 D-5: the first day whose actual end dates the staff widgets judge (default 2026-11-24)
        services.Configure<ActionTracker.Application.Features.Dashboards.Widgets.StaffPerformanceOptions>(
            configuration.GetSection(ActionTracker.Application.Features.Dashboards.Widgets.StaffPerformanceOptions.Section));
        // WO-2026-12 F-2: the stale rule's day count (Portfolio:StaleAfterDays, default 14)
        services.Configure<ActionTracker.Application.Features.Dashboards.Widgets.PortfolioOptions>(
            configuration.GetSection(ActionTracker.Application.Features.Dashboards.Widgets.PortfolioOptions.Section));
        services.AddSingleton<ISecretProtector, ActionTracker.Infrastructure.Security.DataProtectionSecretProtector>();
        services.AddScoped<IMailServerConfigService, MailServerConfigService>();
        services.AddScoped<IEmailTemplateService, EmailTemplateService>();
        services.AddScoped<IEmailSender, EmailSender>();
        services.AddScoped<INotificationService, NotificationService>();
        return services;
    }
}
