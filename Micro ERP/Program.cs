using MicroERP.API.Middlewares;
using MicroERP.Application;
using MicroERP.Application.Authorization.Interfaces;
using MicroERP.Application.Authorization.Providers;
using MicroERP.Application.Authorization.Requirements;
using MicroERP.Application.Features.Authorization.SuperAdminPromotion.Interfaces;
using MicroERP.Application.Common.Attendance;
using MicroERP.Application.Common.Files;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Interfaces;
using MicroERP.Application.Features.EmployeeAttendance.Attendance.Services;
using MicroERP.Application.Features.EmployeeEvaluations.Interfaces;
using MicroERP.Domain.Identity;
using MicroERP.Domin.Identity;
using MicroERP.Infrastructure;
using MicroERP.Infrastructure.Authorization;
using MicroERP.Infrastructure.BackgroundJobs;
using MicroERP.Infrastructure.Identity;
using MicroERP.Infrastructure.Services;
using MicroERP.Infrastructure.Services.Files;
using MicroERP.Infrastructure.Settings;
using MicroERP.Persistence;
using MicroERP.Persistence.Authorization;
using MicroERP.Persistence.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using QuestPDF.Infrastructure;
using System.Text;
using System.Text.Json.Serialization;


var builder = WebApplication.CreateBuilder(args);



#region Database

builder.Services.AddPersistence(builder.Configuration);

// Deployment guard: the committed connection string points at SQL Server
// LocalDB, which only exists on developer machines. Fail fast at startup
// when the production connection string has not been supplied (typically
// via the "ConnectionStrings__DefaultConnection" environment variable on
// the hosting control panel).
var defaultConnectionString =
    builder.Configuration.GetConnectionString("DefaultConnection");

if (string.IsNullOrWhiteSpace(defaultConnectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not configured.");
}

if (!builder.Environment.IsDevelopment() &&
    defaultConnectionString.Contains(
        "(localdb)", StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection still points at SQL Server " +
        "LocalDB, which is not available in this environment. Set the " +
        "production connection string via the " +
        "ConnectionStrings__DefaultConnection environment variable.");
}

builder.Services.AddApplication();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.Configure<FileValidationSettings>(
    builder.Configuration.GetSection("FileValidation"));

// Bind FileStorage so the storage root can be relocated per environment
// (e.g. FileStorage__RootPath) without redeploying.
builder.Services.Configure<FileStorageOptions>(
    builder.Configuration.GetSection("FileStorage"));

builder.Services.Configure<MicroERP.Infrastructure.Settings.EmailSettings>(
    builder.Configuration.GetSection("Email"));

// Public tracking-challenge HMAC key: fail closed at startup when the
// key is missing, malformed, or shorter than 32 bytes. Supply it via
// user secrets (development) or the "TrackingSecurity__HmacKey"
// environment variable (deployment). Never commit the key itself.
builder.Services
    .AddOptions<MicroERP.Application.Common.Security.TrackingSecurityOptions>()
    .Bind(builder.Configuration.GetSection(
        MicroERP.Application.Common.Security.TrackingSecurityOptions
            .SectionName))
    .Validate(
        options =>
            MicroERP.Application.Common.Security.TrackingSecurityOptions
                .TryDecodeKey(options.HmacKey, out _),
        "TrackingSecurity:HmacKey must be a base64-encoded secret of " +
        "at least 32 bytes. Supply it via user secrets or the " +
        "TrackingSecurity__HmacKey environment variable.")
    .ValidateOnStart();

// Fail-closed switch for the runtime attendance-seeder endpoint. Binding at
// startup means a malformed section fails fast; RuntimeEnabled defaults to
// false, so the endpoint is refused unless explicitly enabled.
builder.Services
    .AddOptions<AttendanceSeederOptions>()
    .Bind(builder.Configuration.GetSection(
        AttendanceSeederOptions.SectionName))
    .ValidateOnStart();

#endregion









#region Identity + Authentication

builder.Services
    .AddIdentity<ApplicationUser, ApplicationRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();



builder.Services.Configure<IdentityOptions>(options =>
{
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 3;

    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(10);
});



builder.Services.Configure<JwtSettings>(
    builder.Configuration
        .GetSection("JwtSettings"));

// Deployment guard: fail fast at startup when required JWT settings are
// missing, instead of failing on the first authenticated request. The
// signing key is supplied via user secrets (development) or the
// "JwtSettings__Key" environment variable (deployment). Never commit it.
builder.Services
    .AddOptions<JwtSettings>()
    .Bind(builder.Configuration.GetSection("JwtSettings"))
    .Validate(
        settings =>
            !string.IsNullOrWhiteSpace(settings.Issuer) &&
            !string.IsNullOrWhiteSpace(settings.Audience),
        "JwtSettings:Issuer and JwtSettings:Audience must be configured.")
    .Validate(
        settings =>
            !string.IsNullOrWhiteSpace(settings.Key) &&
            settings.Key.Length >= 32,
        "JwtSettings:Key must be a secret of at least 32 characters. " +
        "Supply it via user secrets or the JwtSettings__Key environment variable.")
    .Validate(
        settings => settings.DurationInMinutes > 0,
        "JwtSettings:DurationInMinutes must be greater than zero.")
    .ValidateOnStart();



var jwtSettings =
    builder.Configuration
        .GetSection("JwtSettings")
        .Get<JwtSettings>();



builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = jwtSettings!.Issuer,
                ValidAudience = jwtSettings.Audience,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtSettings.Key))
            };
    });

#endregion

#region CORS

// Configuration-driven CORS. The "Frontend" policy allows only the exact
// origins listed under the Cors:AllowedOrigins configuration section —
// e.g. the deployed SPA origin, supplied via the
// "Cors__AllowedOrigins__0" environment variable. An empty list (the
// committed default outside Development) allows no cross-origin browser
// access. Wildcards and AllowAnyOrigin are never used.
var corsAllowedOrigins =
    builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>()
    ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy
            .AllowAnyHeader()
            .AllowAnyMethod();

        if (corsAllowedOrigins.Length > 0)
        {
            policy.WithOrigins(corsAllowedOrigins);
        }
    });
});

#endregion

#region Public Endpoint Rate Limiting

builder.Services.AddRateLimiter(
    MicroERP.API.RateLimiting.PublicRateLimiting.Configure);

#endregion


#region Authorization

builder.Services.AddAuthorization(
    options => options.AddPolicy(
        SystemPolicies.SuperAdminPortalAccess,
        policy => policy
            .RequireAuthenticatedUser()
            .AddRequirements(
                new SuperAdminAccessRequirement())));


builder.Services.AddSingleton<
    IAuthorizationPolicyProvider,
    PermissionPolicyProvider>();


builder.Services.AddScoped<
    IAuthorizationHandler,
    PermissionAuthorizationHandler>();


builder.Services.AddScoped<
    IAuthorizationHandler,
    SuperAdminAccessAuthorizationHandler>();


// Shared SuperAdmin eligibility rules (portal policy + ordinary services).
builder.Services.AddScoped<
    ISuperAdminResolver,
    SuperAdminResolver>();

#endregion


#region SuperAdmin Portal

builder.Services.AddScoped<
    ISuperAdminPromotionService,
    SuperAdminPromotionService>();

#endregion




#region MVC + Swagger

builder.Services.AddControllers();

builder.Services.AddEndpointsApiExplorer();


builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header
        });


    c.AddSecurityRequirement(
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference =
                    new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = "Bearer"
                    }
                },
                Array.Empty<string>()
            }
        });
});

#endregion




#region Permission Providers

builder.Services.AddScoped<
    IMultiPermissionDefinitionProvider,
    HRDefinitionProvider>();


builder.Services.AddScoped<
    IMultiPermissionDefinitionProvider,
    RolePermissionDefinitionProvider>();


builder.Services.AddScoped<
    IMultiPermissionDefinitionProvider,
    IdentityDefinitionProvider>();


builder.Services.AddScoped<
    IPermissionDefinitionProvider,
    EmployeeDefinitionProvider>();


builder.Services.AddScoped<
    IPermissionDefinitionProvider,
    AuditDefinitionProvider>();


builder.Services.AddScoped<
    IPermissionDefinitionProvider,
    EmployeeDocumentsProvider>();


builder.Services.AddScoped<
    IMultiPermissionDefinitionProvider,
    RecruitmentDefinitionProvider>();


// Protected SuperAdmin capability permissions + their carrier groups.
builder.Services.AddScoped<
    IMultiPermissionDefinitionProvider,
    SuperAdminDefinitionProvider>();

#endregion




#region Seeders

builder.Services.AddScoped<PermissionSeeder>();

#endregion

//QuestPDF.Settings.License = LicenseType.Evaluation;

QuestPDF.Settings.License = LicenseType.Community;
//builder.Services.AddHostedService<AttendanceDailyJob>();
//builder.Services.AddHostedService<AttendanceRecalculateJob>();
builder.Services.AddScoped<IAttendanceAbsentService, AttendanceAbsentService>();
builder.Services.AddHostedService<AttendancePerformanceMonthlyJob>();
builder.Services.AddMemoryCache();
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

var app = builder.Build();


using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider
        .GetRequiredService<ApplicationDbContext>();

    //await context.Database.ExecuteSqlRawAsync(@"
    //        DELETE FROM Payrolls;
    //        DBCC CHECKIDENT ('Payrolls', RESEED, 0);
    //    ");

    //await context.Database.ExecuteSqlRawAsync(@"
    //        DELETE FROM PayrollItems;
    //        DBCC CHECKIDENT ('PayrollItems', RESEED, 0);
    //    ");

    //await context.Database.ExecuteSqlRawAsync(@"
    //    DELETE FROM AttendanceRecords;
    //    DBCC CHECKIDENT ('AttendanceRecords', RESEED, 0);
    //");


    //await context.Database.ExecuteSqlRawAsync(@"
    //    DELETE FROM AttendanceTransactions;
    //    DBCC CHECKIDENT ('AttendanceTransactions', RESEED, 0);
    //");
    //await context.Database.ExecuteSqlRawAsync(@"
    //    DELETE FROM AttendanceLogs;
    //    DBCC CHECKIDENT ('AttendanceLogs', RESEED, 0);
    //");

    //await context.Database.ExecuteSqlRawAsync(@"
    //        DELETE FROM PayrollAdjustments;
    //        DBCC CHECKIDENT ('PayrollAdjustments', RESEED, 0);
    //    ");

    //await context.Database.ExecuteSqlRawAsync(@"
    //    DELETE FROM EmployeeOvertimes;
    //    DBCC CHECKIDENT ('EmployeeOvertimes', RESEED, 0);
    //");

    //await context.Database.ExecuteSqlRawAsync(@"
    //   DELETE FROM AttendancePerformances;
    //    DBCC CHECKIDENT ('AttendancePerformances', RESEED, 0);
    //");

}







#region Database Seed

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;


    var userManager =
        services.GetRequiredService<UserManager<ApplicationUser>>();


    var roleManager =
        services.GetRequiredService<RoleManager<ApplicationRole>>();


    // The default administrator (with its hardcoded bootstrap password)
    // is created only in Development. Production must provision its own
    // administrator explicitly after the first deploy.
    await IdentitySeeder.SeedAsync(
        userManager,
        roleManager,
        seedDefaultAdmin: app.Environment.IsDevelopment());
    var seeder =
        scope.ServiceProvider
            .GetRequiredService<PermissionSeeder>();


    var providers =
        scope.ServiceProvider
            .GetServices<IPermissionDefinitionProvider>();
    var Multi =
        scope.ServiceProvider
            .GetServices<IMultiPermissionDefinitionProvider>();


    await seeder.SeedAsync(providers, Multi);
}



using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var context = services.GetRequiredService<ApplicationDbContext>();

    // await AttendancePolicySeeder.SeedAsync(context);

    var evaluationCalculationService =
        services.GetRequiredService<IEvaluationCalculationService>();

    await EmployeeEvaluationSeeder.SeedAsync(
        context,
        evaluationCalculationService);

    // Overtime policy bootstrap: non-destructive — seeds the default
    // row only when the table is empty, so the overtime calculators
    // (AttendanceOvertimeService, EmployeeOvertimeService,
    // OvertimeCalculationService) never fail on a missing IsDefault row.
    await OvertimePolicySeeder.SeedAsync(context);

    // Payroll policy bootstrap: required in every environment because no
    // API or UI can create a PayrollPolicy. In Development the seeder
    // keeps its historical behaviour (wipe + reseed on every start). In
    // production it runs non-destructively: a default policy is inserted
    // only when none exists, and configured policies are never reset.
    await PayrollPolicySeeder.Seed(
        context,
        resetExisting: app.Environment.IsDevelopment());

    if (app.Environment.IsDevelopment())
    {
        // Demo/test seed data — Development only. These seeders fabricate
        // historical workforce statistics and synthetic attendance logs;
        // they must never run against production data.
        await WorkforceHistorySeeder.SeedAsync(context);
        // Disabled 2026-11-07 (B1): startup seeding is off; the SuperAdmin
        // endpoint POST /api/admin/attendance-seeder/run remains the only
        // invocation path (AttendanceSeederController).
        // await AttendanceLogSeeder.SeedAsync(context, app.Services);
        await JobVacancySeeder.SeedAsync(context);
    }

    // await SalaryComponentSeeder.SeedAsync(context);
    // await EmployeeSalaryComponentSeeder.SeedAsync(context);
    // await PayrollAdjustmentSeeder.SeedAsync(context);
    // await EmployeeBankAccountSeeder.Seed(context);
}



#endregion




#region Middleware

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


app.UseHttpsRedirection();

app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();

app.UseAuthorization();


app.UseMiddleware<ExceptionMiddleware>();


app.MapControllers();

#endregion


app.Run();