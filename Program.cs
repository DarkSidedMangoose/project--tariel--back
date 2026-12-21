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
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Global Rate Limit - 100 მოთხოვნა წუთში თითოეული იუზერისთვის/IP-სთვის
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        var userId = httpContext.User?.Identity?.Name
                     ?? httpContext.Connection.RemoteIpAddress?.ToString()
                     ?? "anonymous";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: userId,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 10
            });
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
builder.Services.AddControllers();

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
app.UseCors("AllowFrontend");
app.UseSession();
app.UseHttpsRedirection();

app.UseRateLimiter();                          // ← Rate Limiting

app.UseMiddleware<SessionAuthorizationMiddleware>();
app.UseMiddleware<LoggingMiddleware>();

// ==================== Endpoints ====================
app.MapControllers();
app.MapHub<NotificationHub>("/notificationHub");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.Run();