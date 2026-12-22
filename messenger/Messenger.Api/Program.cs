using Hangfire;
using Hangfire.PostgreSql;
using Messenger.Api.Hubs;
using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Messenger.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// 1. DbContext
builder.Services.AddDbContext<MessengerDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// 2. Identity
builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<MessengerDbContext>()
.AddDefaultTokenProviders();

// 3. Cookie
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
});

// 4. Authentication: Google + JWT
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme =
        JwtBearerDefaults.AuthenticationScheme;

    options.DefaultChallengeScheme =
        JwtBearerDefaults.AuthenticationScheme;
})
.AddGoogle(googleOptions =>
{
    googleOptions.SignInScheme = IdentityConstants.ExternalScheme;

    // Получаем email_verified из Google UserInfo.
    googleOptions.ClaimActions.MapJsonKey(
        "email_verified",
        "email_verified");

    googleOptions.ClientId =
        builder.Configuration["Authentication:Google:ClientId"] ?? "";

    googleOptions.ClientSecret =
        builder.Configuration["Authentication:Google:ClientSecret"] ?? "";
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,

        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],

        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(
                builder.Configuration["Jwt:Key"]!)),

        NameClaimType = JwtRegisteredClaimNames.Sub,
        RoleClaimType = ClaimTypes.Role
    };

    // SignalR получает JWT через query string.
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;

            if (!string.IsNullOrEmpty(accessToken) &&
                path.StartsWithSegments("/chatHub"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        }
    };
});

// 5. SignalR
builder.Services.AddSignalR();

// 6. Log parser settings
var logParserSettings = new LogParserSettings();

builder.Configuration
    .GetSection("LogParser")
    .Bind(logParserSettings);

builder.Services.AddSingleton(logParserSettings);

// 7. Log parser service
builder.Services.AddScoped<ILogParserService, LogParserService>();

// 8. Hangfire
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(
        builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHangfireServer();

// 9. Application services
builder.Services.AddScoped<IUserSyncService, UserSyncService>();
builder.Services.AddScoped<IJwtService, JwtService>();

// 10. Controllers
builder.Services.AddControllers();

// 11. CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

// Middleware
app.UseCors("AllowAll");

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapHub<ChatHub>("/chatHub");

// 12. Hangfire Dashboard
app.UseHangfireDashboard("/hangfire");

// 13. Recurring log parsing job
RecurringJob.AddOrUpdate<ILogParserService>(
    "parse-logs",
    service => service.ParseAllLogsAsync(),
    logParserSettings.CronSchedule);

Console.WriteLine(
    $"[Hangfire] Log parsing scheduled: {logParserSettings.CronSchedule}");

// 14. Identity and application administrator initialization
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var roleManager =
        services.GetRequiredService<RoleManager<IdentityRole>>();

    var userManager =
        services.GetRequiredService<UserManager<IdentityUser>>();

    var dbContext =
        services.GetRequiredService<MessengerDbContext>();

    // Ensure Identity Admin role exists.
    if (!await roleManager.RoleExistsAsync("Admin"))
    {
        var roleResult = await roleManager.CreateAsync(
            new IdentityRole("Admin"));

        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Failed to create Admin role: " +
                string.Join(", ",
                    roleResult.Errors.Select(e => e.Description)));
        }

        Console.WriteLine("[Init] Identity Admin role created.");
    }

    var adminEmail =
        builder.Configuration["InitialAdmin:Email"]
        ?? "admin@messenger.com";

    var adminPassword =
        builder.Configuration["InitialAdmin:Password"];

    var adminUser =
        await userManager.FindByEmailAsync(adminEmail);

    // Create administrator only when a password is configured.
    if (adminUser == null)
    {
        if (string.IsNullOrWhiteSpace(adminPassword))
        {
            Console.WriteLine(
                "[Init] Admin creation skipped: InitialAdmin:Password is not configured.");
        }
        else
        {
            adminUser = new IdentityUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                EmailConfirmed = true
            };

            var createResult =
                await userManager.CreateAsync(adminUser, adminPassword);

            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Failed to create administrator: " +
                    string.Join(", ",
                        createResult.Errors.Select(e => e.Description)));
            }

            Console.WriteLine("[Init] Administrator created.");
        }
    }

    if (adminUser != null)
    {
        // Ensure administrator has the Admin Identity role.
        if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
        {
            var roleResult =
                await userManager.AddToRoleAsync(adminUser, "Admin");

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Failed to assign Admin role: " +
                    string.Join(", ",
                        roleResult.Errors.Select(e => e.Description)));
            }
        }

        // Find or create application Admin role.
        var adminRole = await dbContext.Roles
            .FirstOrDefaultAsync(r => r.Name == "Admin");

        if (adminRole == null)
        {
            adminRole = new Messenger.Core.Models.Role
            {
                Id = Guid.NewGuid(),
                Name = "Admin"
            };

            dbContext.Roles.Add(adminRole);
            await dbContext.SaveChangesAsync();
        }

        // Synchronize Identity administrator with application Users.
        var appAdmin = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Email == adminEmail);

        if (appAdmin == null)
        {
            appAdmin = new Messenger.Core.Models.User
            {
                Id = Guid.NewGuid(),
                Name = "Administrator",
                Email = adminEmail,
                Provider = "Local",
                RoleId = adminRole.Id,
                IdentityUserId = adminUser.Id
            };

            dbContext.Users.Add(appAdmin);
        }
        else
        {
            appAdmin.IdentityUserId = adminUser.Id;
            appAdmin.RoleId = adminRole.Id;
        }

        await dbContext.SaveChangesAsync();

        Console.WriteLine(
            "[Init] Administrator synchronized with Identity and Users.");
    }
}

app.Run();