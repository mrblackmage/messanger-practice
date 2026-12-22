using Hangfire;
using Hangfire.PostgreSql;
using Messenger.Core.Services;
using Messenger.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Messenger.Api.Hubs;
using Messenger.Core.Services;
using Messenger.Infrastructure.Data;
using Messenger.Infrastructure.Services;
using Messenger.Core.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. DbContext
builder.Services.AddDbContext<MessengerDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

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

// 4. Аутентификация: Google + JWT
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddGoogle(googleOptions =>
{
    googleOptions.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? "";
    googleOptions.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? "";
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
            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),


        NameClaimType = JwtRegisteredClaimNames.Sub,
        RoleClaimType = ClaimTypes.Role
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/chatHub"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

// 5. SignalR
builder.Services.AddSignalR();

// 6. Настройки парсера логов
var logParserSettings = new LogParserSettings();
builder.Configuration.GetSection("LogParser").Bind(logParserSettings);
builder.Services.AddSingleton(logParserSettings);

// 7. Сервис парсинга
builder.Services.AddScoped<ILogParserService, LogParserService>();

// 8. Hangfire
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddHangfireServer();

// 9. Наши сервисы
builder.Services.AddScoped<IUserSyncService, UserSyncService>();
builder.Services.AddScoped<IJwtService, JwtService>();

// 10. Контроллеры
builder.Services.AddControllers();

// 11. CORS (для WPF-клиента)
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

app.UseCors("AllowAll");

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>("/chatHub");

// Hangfire Dashboard
app.UseHangfireDashboard("/hangfire");

// Cron-задача: парсинг логов по расписанию
RecurringJob.AddOrUpdate<ILogParserService>(
    "parse-logs",
    service => service.ParseAllLogsAsync(),
    logParserSettings.CronSchedule);

Console.WriteLine($"[Hangfire] Cron-задача настроена: {logParserSettings.CronSchedule}");

using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
    var dbContext =
    scope.ServiceProvider.GetRequiredService<MessengerDbContext>();

    // Создаём роль Admin, если её нет
    if (!await roleManager.RoleExistsAsync("Admin"))
    {
        await roleManager.CreateAsync(new IdentityRole("Admin"));
        Console.WriteLine("[Init] Роль Admin создана");
    }

    // Создаём администратора, если его нет
    var adminEmail = "admin@messenger.com";
    var adminUser = await userManager.FindByEmailAsync(adminEmail);
    if (adminUser == null)
    {
        adminUser = new IdentityUser
        {
            UserName = adminEmail,
            Email = adminEmail,
            EmailConfirmed = true
        };
        var result = await userManager.CreateAsync(adminUser, "Admin1234!");
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(adminUser, "Admin");
            Console.WriteLine("[Init] Администратор создан: admin@messenger.com / Admin1234!");
        }
        else
        {
            Console.WriteLine($"[Init] Ошибка создания админа: {string.Join(", ", result.Errors.Select(e => e.Description))}");
        }
    }
    else if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
    {
        await userManager.AddToRoleAsync(adminUser, "Admin");
        Console.WriteLine("[Init] Администратору добавлена роль Admin");
    }

    // Синхронизация администратора с таблицей Users
    var appAdmin = await dbContext.Users
        .FirstOrDefaultAsync(u => u.Email == adminEmail);

    if (appAdmin == null)
    {
        // Создаём роль Admin в таблице приложения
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

        // Создаём администратора в таблице Users
        appAdmin = new Messenger.Core.Models.User
        {
            Id = Guid.NewGuid(),
            Name = "Administrator",
            Email = adminEmail,
            Provider = "Local",
            RoleId = adminRole.Id
        };

        dbContext.Users.Add(appAdmin);
        await dbContext.SaveChangesAsync();

        Console.WriteLine("[Init] Администратор синхронизирован с Users");
    }
}

app.Run();