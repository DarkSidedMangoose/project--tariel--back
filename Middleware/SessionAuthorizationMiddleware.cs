using ASP.MongoDb.API.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Security.Claims;
using static ASP.MongoDb.API.Controllers.TasksController;
namespace ASP.MongoDb.API.Middleware;


public class SessionAuthorizationMiddleware
{
    private readonly RequestDelegate _next;

    private readonly RedisExample _redisExample;

    public SessionAuthorizationMiddleware(RequestDelegate next, RedisExample redisExample)
    {
        _next = next;
        _redisExample = redisExample;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value;

        // Allow the /login and /verify-mfa endpoints to bypass authentication
        if (path.Equals("/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/auth/verify-mfa", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("/api/auth/reset-mfa", StringComparison.OrdinalIgnoreCase)
           
            )
        {
            await _next(context);
            return;
        }

        var sessionToken = context.Request.Cookies["session-token"];

       

        if (string.IsNullOrEmpty(sessionToken))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("Session token is missing.");
            return;
        }


        var hashedToken = TokenHelper.HashedThings(sessionToken);



        var session =
    await _redisExample.GetSessionByToken(hashedToken);

        if (session == null)
        {
            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            await context.Response.WriteAsync(
                "Unauthorized access.");

            return;
        }
        if (!session.IsActive)
        {
            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            await context.Response.WriteAsync(
                "Session is inactive.");

            return;
        }
        var userId = session.UserId;

        if (string.IsNullOrEmpty(userId))
        {
            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            await context.Response.WriteAsync("Unauthorized access.");
            return;
        }

        // Redis-იდან გადამოწმებული UserId
        var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, userId)
            };

        var identity = new ClaimsIdentity(
            claims,
            authenticationType: "RedisSession"
        );

        context.User = new ClaimsPrincipal(identity);

        await _next(context);

    }

}
