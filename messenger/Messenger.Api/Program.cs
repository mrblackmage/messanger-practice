using Hangfire;
using Hangfire.PostgreSql;
using Messenger.Api;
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
builder.Services.AddProblemDetails();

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
        var hasBearer = context.Request.Headers["Authorization"]
            .ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
        return hasBearer || path.StartsWithSegments("/api") || path.StartsWithSegments("/chatHub")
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
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/chatHub"))
                context.Token = token;
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddSignalR();
builder.Services.AddMemoryCache();

var parserSettings = new LogParserSettings();
builder.Configuration.GetSection("LogParser").Bind(parserSettings);
if (!Path.IsPathRooted(parserSettings.LogsDirectory))
    parserSettings.LogsDirectory = Path.GetFullPath(parserSettings.LogsDirectory, builder.Environment.ContentRootPath);
builder.Services.AddSingleton(parserSettings);
builder.Services.AddScoped<ILogParserService, LogParserService>();
builder.Services.AddScoped<IUserSyncService, UserSyncService>();
builder.Services.AddScoped<IJwtService, JwtService>();

builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(
        builder.Configuration.GetConnectionString("DefaultConnection")!)));
builder.Services.AddHangfireServer();
builder.Services.AddControllersWithViews();

var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddPolicy("WebClient", policy =>
{
    if (origins.Length > 0)
        policy.WithOrigins(origins).AllowCredentials().AllowAnyHeader().AllowAnyMethod();
    else
        policy.SetIsOriginAllowed(_ => false);
}));

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler();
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
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapHub<ChatHub>("/chatHub");
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new AdminDashboardAuthorizationFilter()]
});

RecurringJob.AddOrUpdate<ILogParserService>(
    "parse-logs", service => service.ParseAllLogsAsync(), parserSettings.CronSchedule);

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<IdentityUser>>();
    var db = services.GetRequiredService<MessengerDbContext>();

    foreach (var roleName in new[] { "Admin", "User" })
    {
        if (!await roleManager.RoleExistsAsync(roleName))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(roleName));
            if (!result.Succeeded)
                throw new InvalidOperationException($"Failed to create Identity role {roleName}: " +
                    string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    var adminEmail = builder.Configuration["InitialAdmin:Email"] ?? "admin@messenger.com";
    var adminPassword = builder.Configuration["InitialAdmin:Password"];
    var admin = await userManager.FindByEmailAsync(adminEmail);

    if (admin == null && !string.IsNullOrWhiteSpace(adminPassword))
    {
        admin = new IdentityUser { UserName = adminEmail, Email = adminEmail, EmailConfirmed = true };
        var created = await userManager.CreateAsync(admin, adminPassword);
        if (!created.Succeeded)
            throw new InvalidOperationException("Failed to create administrator: " +
                string.Join(", ", created.Errors.Select(e => e.Description)));
    }

    if (admin != null)
    {
        if (!await userManager.IsInRoleAsync(admin, "Admin"))
        {
            var added = await userManager.AddToRoleAsync(admin, "Admin");
            if (!added.Succeeded)
                throw new InvalidOperationException("Failed to assign Admin role: " +
                    string.Join(", ", added.Errors.Select(e => e.Description)));
        }

        var adminRole = await db.Roles.FirstOrDefaultAsync(r => r.Name == "Admin");
        if (adminRole == null)
        {
            adminRole = new Role { Id = Guid.NewGuid(), Name = "Admin" };
            db.Roles.Add(adminRole);
        }

        var appAdmin = await db.Users.FirstOrDefaultAsync(u => u.Email == adminEmail);
        if (appAdmin == null)
        {
            appAdmin = new User
            {
                Id = Guid.NewGuid(), Name = "Administrator", Email = adminEmail,
                Provider = "Local", Role = adminRole, IdentityUserId = admin.Id
            };
            db.Users.Add(appAdmin);
        }
        else
        {
            appAdmin.IdentityUserId = admin.Id;
            appAdmin.RoleId = adminRole.Id;
        }
        await db.SaveChangesAsync();
    }
}

app.Run();

public partial class Program { }
