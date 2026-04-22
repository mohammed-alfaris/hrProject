using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PulseHr.Api.Middleware;
using PulseHr.Application.Attendance.Services;
using PulseHr.Application.Leaves.Services;
using PulseHr.Application.Payroll.Services;
using PulseHr.Infrastructure.Auth;
using PulseHr.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// EF Core + SQL Server
builder.Services.AddDbContext<PulseHrDbContext>(opt =>
    opt.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Application services
builder.Services.AddScoped<SscCalculationService>();
builder.Services.AddScoped<IncomeTaxService>();
builder.Services.AddScoped<GeofenceService>();
builder.Services.AddScoped<LeaveBalanceService>();
builder.Services.AddScoped<JwtService>();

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

var app = builder.Build();

// Seed database on startup (dev only)
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PulseHrDbContext>();
    await DbSeeder.SeedAsync(db);
    await DbSeeder.SeedHasanAsync(db);
    await DbSeeder.SeedAttendanceApril2026Async(db);
    app.MapOpenApi();
}

app.UseMiddleware<ExceptionMiddleware>();
app.UseRequestLocalization();
app.UseCors();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
