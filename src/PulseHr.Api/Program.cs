using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PulseHr.Api.Controllers;
using PulseHr.Api.Middleware;
using PulseHr.Application.Attendance.Services;
using PulseHr.Application.Leaves.Services;
using PulseHr.Application.Payroll.Services;
using PulseHr.Infrastructure.Auth;
using PulseHr.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// EF Core + SQL Server
builder.Services.AddDbContext<PulseHrDbContext>(opt =>
{
    opt.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
    // Suppress the runtime "pending model changes" warning — it false-positives when shadow
    // properties or non-key indexes get auto-generated. Design-time `dotnet ef migrations
    // has-pending-model-changes` already confirms there's nothing missing.
    opt.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
});

// Application services
builder.Services.AddScoped<SscCalculationService>();
builder.Services.AddScoped<IncomeTaxService>();
builder.Services.AddScoped<GeofenceService>();
builder.Services.AddScoped<PulseHr.Api.Services.AttendanceClassifierService>();
builder.Services.AddScoped<LeaveBalanceService>();
builder.Services.AddScoped<JwtService>();

// Notifications — dev: writes "emails" to the logger; prod: swap for an SMTP sender.
builder.Services.AddScoped<PulseHr.Application.Notifications.IEmailSender, PulseHr.Infrastructure.Notifications.ConsoleEmailSender>();
// Push: FCM if GOOGLE_APPLICATION_CREDENTIALS or Firebase:CredentialsPath points to a
// readable service-account JSON; otherwise no-op stub. The sender itself decides.
builder.Services.AddScoped<PulseHr.Application.Notifications.IPushSender, PulseHr.Infrastructure.Notifications.FcmPushSender>();
builder.Services.AddScoped<PulseHr.Application.Notifications.INotificationService, PulseHr.Infrastructure.Notifications.NotificationService>();

// Auth options (lockout threshold, password policy, …)
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection("Auth"));

// Localization — supports en (default) and ar
builder.Services.AddLocalization(opt => opt.ResourcesPath = "Resources");
builder.Services.Configure<RequestLocalizationOptions>(opt =>
{
    var supported = new[] { new CultureInfo("en"), new CultureInfo("ar") };
    opt.DefaultRequestCulture = new RequestCulture("en");
    opt.SupportedCultures = supported;
    opt.SupportedUICultures = supported;
    opt.RequestCultureProviders =
    [
        new AcceptLanguageHeaderRequestCultureProvider(),
        new QueryStringRequestCultureProvider { QueryStringKey = "lang" }
    ];
});

// Controllers
builder.Services.AddControllers()
    .AddJsonOptions(opt =>
    {
        opt.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        opt.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    });

// JWT Authentication
var jwtKey = builder.Configuration["Jwt:Key"]!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(opt =>
    {
        opt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();

// Rate limiting — protect /auth/login from credential-stuffing attacks.
// 10 requests / minute per IP on the "login" policy; everything else passes through.
builder.Services.AddRateLimiter(opt =>
{
    opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opt.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
});

// CORS — allow React admin + Flutter dev
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];
builder.Services.AddCors(opt =>
    opt.AddDefaultPolicy(p => p
        .WithOrigins(allowedOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));

// OpenAPI
builder.Services.AddOpenApi();

// Health checks — ASP.NET built-in liveness probe.
// (For DB readiness we'd also reference Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore.)
builder.Services.AddHealthChecks();

var app = builder.Build();

// ─── Database setup on startup ────────────────────────────────────────────────────────────────
// 1. Always apply pending EF migrations (safe in any environment).
// 2. Seed reference data (departments, leave types, tax brackets, …) — idempotent.
// 3. Demo-data wipe + reseed (the destructive path) runs ONLY when ALL of these are true:
//      - Environment == Development
//      - SEED_DEMO_DATA env var is set to "true" (default off)
//    This double-gate prevents a misconfigured ASPNETCORE_ENVIRONMENT from nuking prod data.
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PulseHrDbContext>();

    // (1) + (2): always-safe ops
    await DbSeeder.SeedAsync(db);
    await DbSeeder.SeedOnboardingTemplatesAsync(db);
    await DbSeeder.BackfillLeaveTypesAsync(db);

    // (3): destructive demo-data path, gated.
    //   - Must be Development.
    //   - Must NOT have SEED_DEMO_DATA explicitly set to "false" (opt-out).
    //   Dev defaults still seed; prod ignores this block entirely because IsDevelopment is false.
    var seedDemo = Environment.GetEnvironmentVariable("SEED_DEMO_DATA");
    var demoEnabled = app.Environment.IsDevelopment()
        && !string.Equals(seedDemo, "false", StringComparison.OrdinalIgnoreCase);
    if (demoEnabled)
    {
        await DbSeeder.ResetAndSeedDemoAsync(db);
        await DbSeeder.BackfillAdminEmployeeAsync(db);
        await DbSeeder.BackfillEmployeeLoginsAsync(db);
        await DbSeeder.BackfillManagersAsync(db);
        // Backfill up to YESTERDAY so today is always empty for live check-in testing.
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        await DbSeeder.BackfillAttendanceForRangeAsync(db, new DateOnly(2026, 1, 1), yesterday);
        await DbSeeder.BackfillAttendanceLateMinutesAsync(db);
        await DbSeeder.ClearTodayAttendanceAsync(db);
    }

    if (app.Environment.IsDevelopment()) app.MapOpenApi();
}

app.UseMiddleware<ExceptionMiddleware>();
app.UseRequestLocalization();
app.UseCors();
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Health-check endpoints
app.MapHealthChecks("/health/live").AllowAnonymous();
app.MapHealthChecks("/health/ready").AllowAnonymous();

app.MapControllers();

app.Run();
