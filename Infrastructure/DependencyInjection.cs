using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Common.Email.Interfaces;
using MicroERP.Application.Common.Files.Interfaces;
using MicroERP.Application.Common.Interfaces;
using MicroERP.Application.Features.Audit.Interfaces;
using MicroERP.Application.Features.Authorization.Auth.Interfaces;
using MicroERP.Application.Features.Authorization.Roles.Interfaces;
using MicroERP.Application.Features.Authorization.Permissions.Interfaces;
using MicroERP.Application.Features.Authorization.UserPermissions.Interfaces;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.BackgroundJobs;
using MicroERP.Infrastructure.Security;
using MicroERP.Infrastructure.Services;
using MicroERP.Infrastructure.Services.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;


namespace MicroERP.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {

        services.AddMemoryCache();

        services.AddHttpContextAccessor();


        // Current User

        services.AddScoped<ICurrentUserService, CurrentUserService>();



        // Authentication

        services.AddScoped<IJwtService, JwtService>();

        services.AddScoped<Application.Features.Authorization.Auth.Interfaces.IdentityService, Infrastructure.Services.IdentityService>();

        services.AddScoped<ICredentialGenerator, CredentialsGenerator>();



        // Authorization

        services.AddScoped<IAuthorizationManager, AuthorizationManager>();



        // Roles & Permissions

        services.AddScoped<IUserRoleService, UserRoleService>();

        services.AddScoped<IRoleService, RoleService>();

        services.AddScoped<IUserPermissionAssignmentService,
            UserPermissionAssignmentService>();

        services.AddScoped<IPermissionService, PermissionService>();



        // Audit

        services.AddScoped<IAuditService, AuditService>();



        // Files

        services.AddScoped<IFileStorageService, FileStorageService>();



        // Email

        services.AddScoped<IEmailService, EmailService>();




        // Leave Background Jobs

        services.AddHostedService<YearlyLeaveBalanceJob>();

        // Workforce History Background Job

        services.AddHostedService<WorkforceHistoryMonthlyJob>();

        // Evaluation Period Auto-Close Background Job

        services.AddHostedService<EvaluationPeriodAutoCloseJob>();

        // Recruitment Expiration Background Job

        services.AddHostedService<RecruitmentExpirationJob>();

        // Public Tracking Challenge Retention Cleanup Background Job

        services.AddHostedService<TrackingChallengeCleanupJob>();

        // Overtime Approval Selection Retention Cleanup Background Job

        services.AddHostedService<OvertimeApprovalSelectionCleanupJob>();


        return services;
    }
}