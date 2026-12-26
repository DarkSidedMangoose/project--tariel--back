using ASP.MongoDb.API.Middleware;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Security.Permissions;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.Services.TasksServices;
using ASP.MongoDb.API.Settings;
using ASP.MongoDb.API.SignalIR;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using StackExchange.Redis;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// ==================== Rate Limiting Configuration ====================
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    // ==============================
    // GLOBAL API LIMIT
    // ==============================

    options.GlobalLimiter =
        PartitionedRateLimiter.Create<HttpContext, string>(
            context =>
            {
                var userId = context.User?.FindFirst(
                    System.Security.Claims.ClaimTypes.NameIdentifier
                )?.Value;

                var ip = context.Connection.RemoteIpAddress?
                    .ToString() ?? "unknown";

                var partitionKey = !string.IsNullOrEmpty(userId)
                    ? $"user:{userId}"
                    : $"ip:{ip}";

                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey,
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }
                );
            }
        );

    // ==============================
    // LOGIN
    // ==============================

    options.AddPolicy("LoginLimit", context =>
    {
        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            $"login:{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // MFA VERIFY
    // ==============================

    options.AddPolicy("MfaVerifyLimit", context =>
    {
        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            $"mfa-verify:{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(3),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // MFA RESEND
    // ==============================

    options.AddPolicy("MfaResendLimit", context =>
    {
        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            $"mfa-resend:{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // FILE UPLOAD
    // ==============================

    options.AddPolicy("FileUploadLimit", context =>
    {
        var userId = context.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier
        )?.Value;

        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        var key = !string.IsNullOrEmpty(userId)
            ? $"upload:user:{userId}"
            : $"upload:ip:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // FILE DOWNLOAD
    // ==============================

    options.AddPolicy("DodwnloadLimit", context =>
    {
        var userId = context.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier
        )?.Value;

        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        var key = !string.IsNullOrEmpty(userId)
            ? $"upload:user:{userId}"
            : $"upload:ip:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });


    // ==============================
    // GenerateFile
    // ==============================

    options.AddPolicy("GenerateFileLimit", context =>
    {
        var userId = context.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier
        )?.Value;

        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        var key = !string.IsNullOrEmpty(userId)
            ? $"generateFile:user:{userId}"
            : $"generateFile:ip:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // AddNewTemplate
    // ==============================

    options.AddPolicy("AddNewTemplate", context =>
    {
        var userId = context.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier
        )?.Value;

        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        var key = !string.IsNullOrEmpty(userId)
            ? $"AddNewTemplate:user:{userId}"
            : $"AddNewTemplate:ip:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });

    // ==============================
    // UpdateTemplate
    // ==============================

    options.AddPolicy("UpdateTemplate", context =>
    {
        var userId = context.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier
        )?.Value;

        var ip = context.Connection.RemoteIpAddress?
            .ToString() ?? "unknown";

        var key = !string.IsNullOrEmpty(userId)
            ? $"UpdateTemplate:user:{userId}"
            : $"UpdateTemplate:ip:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 3,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }
        );
    });


});

// ==================== Kestrel Configuration (დიდი ფაილებისთვის) ====================
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxConcurrentConnections = null;
    options.Limits.MaxRequestBodySize = null;
    options.Limits.MaxResponseBufferSize = null;
    options.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(20);
    options.Limits.RequestHeadersTimeout = TimeSpan.FromMinutes(5);
    options.Limits.MinRequestBodyDataRate = null;
    options.Limits.MinResponseDataRate = null;
});

// ==================== Form Options (Uploads) ====================
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 2L * 1024 * 1024 * 1024; // 2 GB
    options.MultipartHeadersLengthLimit = 64 * 1024;
    options.ValueLengthLimit = int.MaxValue;
});

// ==================== Redis Cache ====================
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("RedisConnection");
});
builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
{
    var connectionString = builder.Configuration
        .GetConnectionString("RedisConnection")
        ?? throw new InvalidOperationException("Redis connection string missing");

    return ConnectionMultiplexer.Connect(connectionString);
});

builder.Services.AddScoped<IDatabase>(sp =>
    sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase()
);

// ==================== MongoDB ====================
builder.Services.Configure<MongoDbSettings>(builder.Configuration.GetSection("MongoDbSettings"));

builder.Services.AddSingleton<MongoClient>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<MongoDbSettings>>().Value;
    return new MongoClient(settings.ConnectionString);
});

// ==================== Services ====================
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
});

builder.Services.AddScoped<LoginAttemptService>();
builder.Services.AddScoped<UserRoles>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<ISessionRepository, SessionRepository>();
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IGenerateFilesRepository, GenerateFilesRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IGeorgianMapRepository, GeorgianMapRepository>();
builder.Services.AddScoped<ITasksRepository, TasksRepository>();
builder.Services.AddScoped<ICalendarRepository, CalendarRepository>();
builder.Services.AddScoped<IServerLogsRepository, ServerLogsRepository>();

builder.Services.AddSingleton<RedisExample>(provider =>
{
    var cache = provider.GetRequiredService<IDistributedCache>();
    var redis = provider.GetRequiredService<IConnectionMultiplexer>();
    var database = redis.GetDatabase();

    return new RedisExample(cache,redis,database);
});

builder.Services.AddHostedService<HeartbeatService>();
builder.Services.AddScoped<TaskTransactionsService>();

// ==================== Controllers & Other ====================
builder.Services.AddControllersWithViews();
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
        policy.WithOrigins("https://localhost:3000", "https://localhost")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

builder.Services.AddOpenApi();
builder.Services.AddSignalR();

builder.Logging.AddConsole();

// ==================== Build ====================
var app = builder.Build();

// ==================== Middleware Pipeline ====================
app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("AllowFrontend");
app.UseSession();


app.UseMiddleware<SessionAuthorizationMiddleware>();
//app.UseMiddleware<LoggingMiddleware>();
app.UseRateLimiter();                          // ← Rate Limiting

// ==================== Endpoints ====================
app.MapControllers();
app.MapHub<NotificationHub>("/notificationHub");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Run();