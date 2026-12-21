using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Security.Permissions;
using ASP.MongoDb.API.Services;
using DocumentFormat.OpenXml.Bibliography;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using static ASP.MongoDb.API.Controllers.TasksController;



namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class SessionController : ControllerBase
    {
        private readonly ISessionRepository _sessionRepository;

        private readonly RedisExample _redisExample;
        private readonly IUserRepository _repository;
        private readonly IFileService _fileService;
        private readonly UserRoles _userRoles;
        private readonly FileLogger _logger;


        public SessionController(ISessionRepository sessionRepository, IUserRepository userRepository, RedisExample redisExample, IFileService fileService, UserRoles userRoles, IConfiguration configuration)
        {
            _sessionRepository = sessionRepository;
            _repository = userRepository;
            _redisExample = redisExample;
            _fileService = fileService;
            _userRoles = userRoles;
            _logger = new FileLogger(configuration, "SessionsApi");
        }



        [HttpGet("getSessions")]
        public async Task<IActionResult> GetSessions()

        {

            
                await _logger.WriteLogAsync("INFO", $"მოთხოვნა დაიწყო", "getSessions");
            var (userId, permissionResult) = await CheckAdminPermission();
            try
            {

                var currentSessions = await _redisExample.GetAllSessionsAsync();

                Console.WriteLine($"Sessions Count: {currentSessions.Count}");

                var json = JsonSerializer.Serialize(currentSessions);
                Console.WriteLine(json);

                return Ok(currentSessions);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"GetAllSession Exception: {ex.Message}", "getSessions");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }



        private async Task<(string? userId, IActionResult? result)> CheckAdminPermission()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "CheckAdminPermission");

            var sessionToken = Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session-token ვერ მოიძებნა Cookie-დან", "CheckAdminPermission");
                return (null, NotFound("ტოკენი დაიკარგა Cookie-ში"));
            }

            try
            {
                var hashedToken = TokenHelper.HashedThings(sessionToken);
                var session = await _redisExample.GetSessionByToken(hashedToken);

                if (session == null)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        "Session ვერ მოიძებნა Redis-ში",
                        "getUserIdViaSessionToken");

                    return (null, StatusCode(500, "სესიის პრობლემა"));

                }

                if (!session.IsActive)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Session არ არის აქტიური UserId: {session.UserId}",
                        "CheckAdminPermission");

                    return (null, Unauthorized("სესია არ არის აქტიური")); ;
                }

                var userId = session.UserId;

                if (string.IsNullOrEmpty(userId))
                {
                    await _logger.WriteLogAsync("ERROR", " Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "CheckAdminPermission");
                    return (null, NotFound("რედისში ტოკენი ვერ მოიძებნა"));
                }

                if (!await _userRoles.HasRole(userId, "Admin"))
                {
                    var userWhoTakeAction = await _repository.GetByIdAsync(userId);
                    if (userWhoTakeAction != null)
                    {
                        userWhoTakeAction.status = "არა აქტიური";
                        await _repository.UpdateAsync(userId, userWhoTakeAction);
                    }

                    HttpContext.Session.Remove("session-token");
                    Response.Cookies.Append("session-token", "", new CookieOptions
                    {
                        Expires = DateTime.UtcNow.AddDays(-1),
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict
                    });

                    await _logger.WriteLogAsync("ERROR", $" მომხმარებელი {userId} სცადა ადმინის უფლების გარეშე მოქმედება და დაბლოკილია", "CheckAdminPermission");
                    return (null, Unauthorized("წვდომა შეზღუდულია არ ხარ ადმინი მომხმარებელი დაბლოკილია"));
                }

                await _logger.WriteLogAsync("SUCCESS", $" წარმატებით გაიარა UserId: {userId}", "CheckAdminPermission");
                return (userId, null);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $" Exception: {ex.Message}", "CheckAdminPermission");
                return (null, StatusCode(500, "შიდა სერვერის პრობლემა"));
            }
        }
    }
    }
