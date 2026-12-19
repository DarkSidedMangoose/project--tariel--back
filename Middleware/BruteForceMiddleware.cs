using Microsoft.AspNetCore.Http;
using System.Threading.Tasks;
using ASP.MongoDb.API.Services; // აქ არის შენი RedisExample

public class BruteForceMiddleware
{
    private readonly RequestDelegate _next;
    private readonly RedisExample _redis;

    public BruteForceMiddleware(RequestDelegate next, RedisExample redis)
    {
        _next = next;
        _redis = redis;
    }

    public async Task Invoke(HttpContext context)
    {
        // 1. IP მისამართის ამოღება
        var ip = context.Connection.RemoteIpAddress?.ToString();

        // 2. Username ამოღება (მაგ. login ფორმიდან)
        var username = context.Request.Form["username"];

        // --- Per-IP Rate Limit ---
        var ipKey = $"rate:ip:{ip}";
        var ipAttempts = await _redis.IncrementAsync(ipKey, TimeSpan.FromMinutes(1));
        if (ipAttempts > 10)
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.Response.WriteAsync("Too many requests from this IP");
            return;
        }

        // --- Per-User Lockout Check ---
        var lockoutKey = $"lockout:{username}";
        if (await _redis.ExistsAsync(lockoutKey))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("Account temporarily locked");
            return;
        }

        // თუ არც IP ლიმიტი და არც lockout trigger-და → request pipeline გრძელდება
        await _next(context);
    }
}
