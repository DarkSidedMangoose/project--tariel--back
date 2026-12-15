// AuthController.cs
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.SignalIR;
using Google.Protobuf;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Driver.Core.Connections;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IUserRepository _userRepository;
        private readonly IConfiguration _configuration; // For accessing the secret key
        private readonly IDistributedCache _cache;
        private readonly FileLogger _logger;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ISessionRepository _sessionRepository;
        private readonly RedisExample _redisExample;



        public AuthController(IUserRepository userRepository, IConfiguration configuration, IDistributedCache cache, IConfiguration configurationLogger, IHubContext<NotificationHub> hubContext, ISessionRepository sessionRepository, RedisExample redisExample)
        {
            _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _logger = new FileLogger(configurationLogger, "AuthApi");
            _hubContext = hubContext;
            _sessionRepository = sessionRepository;
            _redisExample = redisExample;
        }
        [HttpPost("eraseSessionToken")]
        public async Task<IActionResult> EraseSessionToken()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "eraseSessionToken");

            var sessionToken = HttpContext.Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session-token ვერ მოიძებნა Cookies-დან", "eraseSessionToken");
                return Unauthorized("სესიის ტოკენი ვერ მოიძებნა cookie-დან");
            }

            var hashedToken = TokenHelper.HashedThings(sessionToken);
            var session = await _redisExample.GetSessionByToken(hashedToken);

            if (session == null)
            {
                await _logger.WriteLogAsync("ERROR", " Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "eraseSessionToken");
                return Unauthorized("სესიის ტოკენი ვერ მოიძებნა რედისში");
            }

            var userId = session.UserId;
            if (string.IsNullOrEmpty(userId))
            {
                await _logger.WriteLogAsync("ERROR", " Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "eraseSessionToken");
                return Unauthorized("სესიის ტოკენი ვერ მოიძებნა რედისში");
            }

            await _cache.RemoveAsync($"session:{hashedToken}");

            HttpContext.Response.Cookies.Append("session-token", "", new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTime.UtcNow.AddDays(-1)
            });

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით წაიშალა UserId: {userId}", "eraseSessionToken");
            return Ok(new { message = "სესიის ტოკენი წაიშალა წარმატებით Redis-დან და Cookie-დან" });
        }



        public class OutUnauthorizedSessions
        {
            public string userId { get; set; }
            public string sessionId { get; set; }
        }

        [HttpPost("outUnauthorizedSession")]
        public async Task<IActionResult> OutUnauthorizedSession([FromBody] OutUnauthorizedSessions info)
        {

            if (info != null)
            {
                if(info.userId == null)
                {
                    return BadRequest("ვერ მოხერხდა userId-ს მიღება");
                }else if(info.sessionId == null)
                {
                    return BadRequest("მომხმარებლის სესიის აიდი ვერ მივიღეთ");
                }
            var user = await _userRepository.GetByIdAsync(info.userId);
                if(user == null)
                {
                    return BadRequest("მომხმარებლის ინფორმაციის წამოღება ბაზიდან ვერ მოხერხდა");
                }
            user.status = "არა აქტიური";
                user.isAdminBloked = true;

                await _userRepository.UpdateAsync(user.id, user);
            await _hubContext.Clients.Client(info.sessionId).SendAsync("forceLogout");

                var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
                var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgianTimeZone);
                var todayGeorgianDate = georgianNow.Date;

                var allSession = await _sessionRepository.GetAllAsync();
                var todaySession = allSession?.LastOrDefault(s =>
                    TimeZoneInfo.ConvertTimeFromUtc(s.day, georgianTimeZone).Date == todayGeorgianDate);

                if (todaySession != null)
                {
                    var userSession = todaySession.CurrentDaySessions
                        .FirstOrDefault(s => s.connectionId == info.sessionId);

                    if (userSession != null)
                    {
                        userSession.status = false;
                        userSession.whenDisconnected = georgianNow.ToString("HH:mm:ss");

                        Console.WriteLine($"Updating MongoDB for connection {info.sessionId}");

                        NotificationHub.RemoveConnection(info.sessionId);

                        await _sessionRepository.UpdateAsync(todaySession.id, todaySession);

                        // აქაც ვაგზავნით Admin ჯგუფში
                        await _hubContext.Clients.Group("Admins").SendAsync("UsersUpdate");
                    }
                }
            }
            return Ok("yes");
        }

        [HttpGet("LogOut")]
        public async Task<IActionResult> LogOut([FromQuery] string Id)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "LogOut");

            if (string.IsNullOrEmpty(Id))
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს Id არის null", "LogOut");
                return Unauthorized("Id-იყო null");
            }

            var sessionToken = HttpContext.Request.Cookies["session-token"];
            var hashedToken = TokenHelper.HashedThings(sessionToken);
            await _redisExample.RemoveSessionAsync(hashedToken);

            HttpContext.Session.Remove("session-token");

            Response.Cookies.Append("session-token", "", new CookieOptions
            {
                Expires = DateTime.UtcNow.AddDays(-1),
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict
            });

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით შესრულდა UserId: {Id}", "LogOut");
            return Ok("სესია წარმატებით დასრულდა.");
        }


        [HttpPost("updateSessionToken")]
        public async Task<IActionResult> UpdateSessionToken([FromServices] IDistributedCache cache)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "updateSessionToken");

            var sessionToken = HttpContext.Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session-token ვერ მოიძებნა Cookie-ში", "updateSessionToken");
                return Unauthorized("სესიის ტოკენი ვერ მოიძებნა Cookie-ში.");
            }

            var hashedToken = TokenHelper.HashedThings(sessionToken);
            var session =
           await _redisExample.GetSessionByToken(hashedToken);

            if (session == null)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "სესია ვერ მოიძებნა Redis-ში",
                    "updateSessionToken");

                return Unauthorized(
                    "სესია ვერ მოიძებნა Redis-ში.");
            }

            await _cache.RemoveAsync($"session:{hashedToken}");

            var newToken = GenerateSecureToken();
            var newTokenHashed =
                TokenHelper.HashedThings(newToken);

            var expiration = TimeSpan.FromMinutes(30);

            session.LastHeartbeat = DateTime.UtcNow;
            session.LastActivity = DateTime.UtcNow;
            session.SessionId = newTokenHashed;

            var sessionJson =
                JsonSerializer.Serialize(session);

            await _cache.SetStringAsync(
                $"session:{newTokenHashed}",
                sessionJson,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow =
                        expiration
                });

            Response.Cookies.Append(
                "session-token",
                newToken,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Expires = DateTime.UtcNow.Add(expiration)
                });

            await _logger.WriteLogAsync(
                "SUCCESS",
                $"სესია წარმატებით განახლდა UserId: {session.UserId}",
                "updateSessionToken");
            return Ok(new { message = "სესიის ტოკენი წარმატებით განახლდა" });
        }



        [HttpPost("login")]
public async Task<IActionResult> Login([FromBody] LoginRequest loginRequest,
                                       [FromServices] LoginAttemptService attemptService)
{
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "login");

    if (loginRequest == null)
    {
        await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს loginRequest არის null", "login");
        return BadRequest("მომხმარებლიდან ვერ მოხდა ინფორმაციის მიღება.");
    }

    if (string.IsNullOrEmpty(loginRequest.Username) || string.IsNullOrEmpty(loginRequest.Password))
    {
        await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს Username ან Password არის null", "login");
        return BadRequest("მიღებული Username ან Passwor არის Null.");
    }

    if (await attemptService.IsLockedOutAsync(loginRequest.Username))
    {
        await _logger.WriteLogAsync("ERROR", $" მომხმარებელი {loginRequest.Username} დაბლოკილია 15 წუთით", "login");
        return Unauthorized("მომხმარებელი დაბლოკილია 15 წუთით.");
    }

    var users = await _userRepository.GetAllAsync();
    var user = users.FirstOrDefault(u => u.username == loginRequest.Username);

    if (user == null )
    {
        await _logger.WriteLogAsync("ERROR", $" მომხმარებლის სახელი არასწორია Username: {loginRequest.Username}", "login");
        

        return Unauthorized("შეყვანილი მომხმარებლის სახელი არასწორია");
    }
    if (user.status == "არა აქტიური")
            {
                if(user.isAdminBloked == true)
                {
                    await _logger.WriteLogAsync("ERROR", $" მომხმარებელი დაბლოკილია Username: {loginRequest.Username}", "login");
                    return Unauthorized("მომხმარებელი დაბლოკილია მიმართეთ ადმინს");
                }
                else
                {
                    user.status = "აქტიური";
                    await _userRepository.UpdateAsync(user.id, user);
                }
            }
                if (!BCrypt.Net.BCrypt.Verify(loginRequest.Password, user?.passwordHash ?? ""))
            {
                var key = $"login:attemplts:{loginRequest.Username}";
                var data = await _cache.GetStringAsync(key);
                var attempts = 4;
                if (!string.IsNullOrEmpty(data))
                {
                    attempts -= int.Parse(data);
                }
                await attemptService.RegisterFailedAttemptAsync(loginRequest.Username);
                
               

                await _logger.WriteLogAsync("ERROR", $" პაროლი არასწორია დარჩენილია {data}/{attempts} Username: {loginRequest.Username}", "login");
                if(attempts != 0)
                {
                return BadRequest($"მომხმარებლის პაროლი არასწორია დაბლოკვამდე დარჩენილია {attempts} ცდა");

                }else
                {
                    await _cache.RemoveAsync(key);
                    return BadRequest($"მომხმარებლი დაიბლოკა 15 წუთით");

                }
            }
            if (user.id != null && user.email != null)
    {
        await CreateMfaCodeAndSetInRedis(user.id, user.email);
    }
    else
    {
        await _logger.WriteLogAsync("ERROR", " მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციის მიღება", "login");
        return BadRequest("მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციების მიღება");
    }

    await _logger.WriteLogAsync("SUCCESS", $" წარმატებით შესრულდა Username: {loginRequest.Username}, MFA კოდი გაიგზავნა", "login");
    return Ok(new { message = "MFA კოდი გაიგზავნა mail-ზე", userId = user.id, userEmail = user.email });
}

        public class MfaRequest
        {
            public string UserId { get; set; }     // მომხმარებლის უნიკალური ID
            public string Code { get; set; }       // MFA კოდი, რომელიც მომხმარებელმა შეიყვანა
        }

        public class ResetMfaRequest
        {
            public string UserId { get; set; }
            public string Email { get; set; }
        }

        [HttpPost("reset-mfa")]
        public async Task<IActionResult> ResetMfa([FromBody] ResetMfaRequest request)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "resetMfa");

            if (request.UserId == null || request.Email == null)
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს UserId ან Email არის null", "resetMfa");
                return BadRequest("მომხმარებლის მიერ ვერ მოხდა ინფორმაციის სწორად მიღება");
            }

            await _cache.RemoveAsync($"mfa:{request.UserId}");

            if (request.UserId != null && request.Email != null)
            {
                await CreateMfaCodeAndSetInRedis(request.UserId, request.Email);
            }
            else
            {
                await _logger.WriteLogAsync("ERROR", " მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციის მიღება", "resetMfa");
                return BadRequest("მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციების მიღება");
            }

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით შესრულდა UserId: {request.UserId}", "resetMfa");
            return Ok("კოდი თავიდან გაიგზავნა Mail-ზე");
        }



        [HttpPost("verify-mfa")]
        public async Task<IActionResult> VerifyMfa([FromBody] MfaRequest request)
        {
            await _logger.WriteLogAsync("INFO", $" მოთხოვნა დაიწყო", "verifyMfa");

            var code = await _cache.GetStringAsync($"mfa:{request.UserId}");
            var inputHash = TokenHelper.HashedThings(request.Code);

            if (code == null || code != inputHash)
            {
                await _logger.WriteLogAsync("ERROR", $" კოდი არასწორია ან ამოიწურა UserId: {request.UserId}", "verifyMfa");
                return Unauthorized("კოდი არასწორია, ან ამოიწურა მისი მოქმედების დრო");
            }

            var uniqueId = GenerateSecureToken();
            var expiration = TimeSpan.FromMinutes(30);

            var hashedToken = TokenHelper.HashedThings(uniqueId);
            var session = new SessionInfo
            {
                SessionId = hashedToken,
                UserId = request.UserId,
                ConnectionId = null,
                CreatedAt = DateTime.UtcNow,
                LastActivity = DateTime.UtcNow,
                LastHeartbeat = DateTime.UtcNow,
                IsActive = true
            };


            var sessionJson = JsonSerializer.Serialize(session);

            await _cache.SetStringAsync($"session:{hashedToken}", sessionJson,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration });

            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTime.UtcNow.Add(expiration)
            };

            Response.Cookies.Append("session-token", uniqueId, cookieOptions);

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით შესრულდა UserId: {request.UserId}", "verifyMfa");
            return Ok(new { message = "მომხმარებელი წარმატებით დაუკავშირდა სისტემას" });
        }

        private string GenerateSecureToken(int size = 32)
        {
            // 32 bytes = 256-bit token
            byte[] tokenBytes = new byte[size];
            RandomNumberGenerator.Fill(tokenBytes);
            return Convert.ToBase64String(tokenBytes);
        }

        private async Task SendMfaCodeAsync(string toEmail, string code)
        {
            using var smtp = new SmtpClient("smtp.gmail.com", 587)
            {
                Credentials = new NetworkCredential("topuria2074@gmail.com", "chsy qeef wwtj dohp"),
                EnableSsl = true
            };

            var mail = new MailMessage("topuria2074@gmail.com", toEmail)
            {
                Subject = "MFA Code",
                Body = $"ვერიფიკაციის კოდი არის {code}"
            };

            await smtp.SendMailAsync(mail);
        }

        private async Task CreateMfaCodeAndSetInRedis(string userId, string userEmail)
        {
            var code = new Random().Next(100000, 999999).ToString();
            // Hash OTP before storing
            using var sha = SHA256.Create();
            var hashedOtp = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(code)));

            await _cache.SetStringAsync($"mfa:{userId}", hashedOtp,
        new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(3) });

            // Send MFA code via Gmail
            await SendMfaCodeAsync(userEmail, code);

        }
    }
}


public class SessionInfo
{
    public string SessionId { get; set; } = null!;
    public string UserId { get; set; } = null!;
    public string? ConnectionId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime LastActivity { get; set; }

    public DateTime LastHeartbeat { get; set; }

    public bool IsActive { get; set; }
}











