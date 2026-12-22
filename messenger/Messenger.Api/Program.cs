using Hangfire;
using Hangfire.PostgreSql;
using Messenger.Api.Hubs;
using Messenger.Core.Models;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Messenger.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<MessengerDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<MessengerDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "Messenger.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = "Smart";
    options.DefaultAuthenticateScheme = "Smart";
    options.DefaultChallengeScheme = "Smart";
})
.AddPolicyScheme("Smart", "JWT or Identity cookie", options =>
{
    options.ForwardDefaultSelector = context =>
    {
        var path = context.Request.Path;
        var hasBearer = context.Request.Headers.Authorization
            .ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

        return hasBearer || path.StartsWithSegments("/api") ||
               path.StartsWithSegments("/chatHub")
            ? JwtBearerDefaults.AuthenticationScheme
            : IdentityConstants.ApplicationScheme;
    };
})
.AddGoogle(googleOptions =>
{
    googleOptions.SignInScheme = IdentityConstants.ExternalScheme;
    googleOptions.ClaimActions.MapJsonKey("email_verified", "email_verified");
    googleOptions.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? "";
    googleOptions.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? "";
})
.AddJwtBearer(options =>
{
    var jwtKey = builder.Configuration["Jwt:Key"];
    if (string.IsNullOrWhiteSpace(jwtKey))
        throw new InvalidOperationException("Configuration value Jwt:Key is required.");

    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        NameClaimType = JwtRegisteredClaimNames.Sub,
        RoleClaimType = ClaimTypes.Role,
        ClockSkew = TimeSpan.FromSeconds(30)
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(accessToken) &&
                context.HttpContext.Request.Path.StartsWithSegments("/chatHub"))
                context.Token = accessToken;

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddSignalR();
builder.Services.AddMemoryCache();

var logParserSettings = new LogParserSettings();
builder.Configuration.GetSection("LogParser").Bind(logParserSettings);
builder.Services.AddSingleton(logParserSettings);
builder.Services.AddScoped<ILogParserService, LogParserService>();
builder.Services.AddScoped<IUserSyncService, UserSyncService>();
builder.Services.AddScoped<IJwtService, JwtService>();

builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddHangfireServer();

builder.Services.AddControllersWithViews();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
    {
        if (allowedOrigins.Length > 0)
            policy.WithOrigins(allowedOrigins).AllowCredentials()
                  .AllowAnyHeader().AllowAnyMethod();
        else
            policy.SetIsOriginAllowed(_ => false);
    });
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("WebClient");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<ChatHub>("/chatHub");

app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new AdminDashboardAuthorizationFilter()]
});

RecurringJob.AddOrUpdate<ILogParserService>(
    "parse-logs",
    service => service.ParseAllLogsAsync(),
    logParserSettings.CronSchedule);

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
    var dbContext = services.GetRequiredService<MessengerDbContext>();

    foreach (var roleName in new[] { "Admin", "User" })
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
                throw new InvalidOperationException(
                    $"Failed to create Identity role {roleName}: " +
                    string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    var adminEmail = builder.Configuration["InitialAdmin:Email"] ?? "admin@messenger.com";
    var adminPassword = builder.Configuration["InitialAdmin:Password"];
    var adminUser = await userManager.FindByEmailAsync(adminEmail);

    if (adminUser == null && !string.IsNullOrWhiteSpace(adminPassword))
    {
        adminUser = new IdentityUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            EmailConfirmed = true
        };

        var createResult = await userManager.CreateAsync(adminUser, adminPassword);
        if (!createResult.Succeeded)
            throw new InvalidOperationException(
                "Failed to create administrator: " +
                string.Join(", ", createResult.Errors.Select(e => e.Description)));
    }

    if (adminUser != null)
    {
        if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
        {
            var addRole = await userManager.AddToRoleAsync(adminUser, "Admin");
            if (!addRole.Succeeded)
                throw new InvalidOperationException(
                    "Failed to assign Admin role: " +
                    string.Join(", ", addRole.Errors.Select(e => e.Description)));
        }

        var adminRole = await dbContext.Roles.FirstOrDefaultAsync(r => r.Name == "Admin");
        if (adminRole == null)
        {
            adminRole = new Role { Id = Guid.NewGuid(), Name = "Admin" };
            dbContext.Roles.Add(adminRole);
        }

        var appAdmin = await dbContext.Users.FirstOrDefaultAsync(u => u.Email == adminEmail);
        if (appAdmin == null)
        {
            appAdmin = new User
            {
                Id = Guid.NewGuid(),
                Name = "Administrator",
                Email = adminEmail,
                Provider = "Local",
                Role = adminRole,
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
    }
}

app.Run();

public partial class Program { }
