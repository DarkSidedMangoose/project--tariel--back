// AuthController.cs
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.SignalIR;
using DocumentFormat.OpenXml.InkML;
using Google.Protobuf;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Driver.Core.Connections;
using StackExchange.Redis;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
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
        [ValidateAntiForgeryToken]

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
            public string connectionId { get; set; }
        }

        [HttpPost("outUnauthorizedSession")]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> OutUnauthorizedSession([FromBody] OutUnauthorizedSessions info)
        {

            if (info != null)
            {
                if(info.userId == null)
                {
                    return BadRequest("ვერ მოხერხდა userId-ს მიღება");
                }else if(info.sessionId == null)
                {
                    return BadRequest("მომხმარებლის სესიის id პრობლემა");
                }
            var user = await _userRepository.GetByIdAsync(info.userId);
                if(user == null)
                {
                    return BadRequest("მომხმარებლის ინფორმაციის წამოღება ბაზიდან ვერ მოხერხდა");
                }
            user.status = "არა აქტიური";
                user.isAdminBloked = true;

                await _userRepository.UpdateAsync(user.id, user);

                // ყველა აქტიური SignalR კავშირის მიღება
                var connectionIds =
                    await _redisExample.GetUserConnectionIdsAsync(info.userId);

                // Redis-ში ყველა აქტიური სესიის გაუქმება
                var revokedCount =
                    await _redisExample.RevokeAllUserSessionsAsync(info.userId);

                // ყველა მოწყობილობაზე ForceLogout
                foreach (var connectionId in connectionIds)
                {
                    await _hubContext.Clients
                        .Client(connectionId)
                        .SendAsync("ForceLogout");
                }

                var session = await _redisExample.GetSessionByToken(info.sessionId);

                if (session != null)
                {
            await _hubContext.Clients.Client(info.connectionId).SendAsync("forceLogout");

                    Console.WriteLine(session.ConnectionId);
                    var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);
                    if (mongoSession != null)
                    {
                        // Georgian time
                        var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
                        var utcNow = DateTime.UtcNow;
                        var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);
                        var georgianToday = georgianNow.Date;

                        var dayKey = georgianNow.ToString("yyyy-MM-dd");



                        var time = georgianNow.ToString("HH:mm:ss");
                        mongoSession.LastActivity = utcNow;
                        mongoSession.LastActivityGeorgiaTime = time;
                        mongoSession.IsActive = false;

                        await _sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                    }
                //await _redisExample.RemoveSessionAsync(session.SessionId);
                }

                //გასასწორებელი


                // აქაც ვაგზავნით Admin ჯგუფში
                await _hubContext.Clients.Group("Admins").SendAsync("UsersUpdate");
                    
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

            var session = await _redisExample.GetSessionByToken(hashedToken);

            if(session != null)
            {

            var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);
            if(mongoSession != null)
                {
                    Console.WriteLine("happend");
                    // Georgian time
                    var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
                    var utcNow = DateTime.UtcNow;
                    var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);
                    var georgianToday = georgianNow.Date;

                    var dayKey = georgianNow.ToString("yyyy-MM-dd");



                    var time = georgianNow.ToString("HH:mm:ss");
                    mongoSession.LastActivity = utcNow;
                    mongoSession.LastActivityGeorgiaTime = time;
                    mongoSession.IsActive = false;

                    await _sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                }
            }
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
        [ValidateAntiForgeryToken]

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

            // Georgian time
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
            var utcNow = DateTime.UtcNow;
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);
            var georgianToday = georgianNow.Date;

            var dayKey = georgianNow.ToString("yyyy-MM-dd");



            var time = georgianNow.ToString("HH:mm:ss");


            var newToken = GenerateSecureToken();
            var newTokenHashed =
                TokenHelper.HashedThings(newToken);

            var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);
            if(mongoSession != null)
            {
            mongoSession.LastHeartbeat = utcNow;
            mongoSession.LastHeartBeatGeorgianTime = time;


            mongoSession.LastActivity = utcNow;
            mongoSession.LastActivityGeorgiaTime = time;
            mongoSession.SessionId = newTokenHashed;

                await _sessionRepository.UpdateAsync(mongoSession.id, mongoSession);

            } else
            {
                return BadRequest(
                   "სესია ვერ მოიძებებნა ბაზაში");

            }

            var expiration = TimeSpan.FromMinutes(30);

            session.LastHeartbeat = utcNow;
            session.LastHeartBeatGeorgianTime = time;
          

            session.LastActivity = utcNow;
            session.LastActivityGeorgiaTime = time;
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


        [EnableRateLimiting("LoginLimit")]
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

    
    var user = await _userRepository.GetByUsername(loginRequest.Username);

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
                await CreateMfaCodeAndSetInRedis(user.email, HttpContext);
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


        [EnableRateLimiting("MfaResendLimit")]
        [HttpPost("reset-mfa")]
        public async Task<IActionResult> ResetMfa(
      [FromBody] ResetMfaRequest request)
        {
            await _logger.WriteLogAsync(
                "INFO",
                "მოთხოვნა დაიწყო",
                "resetMfa"
            );

            if (string.IsNullOrWhiteSpace(request.UserId) ||
                string.IsNullOrWhiteSpace(request.Email))
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "UserId ან Email არ არის მითითებული",
                    "resetMfa"
                );

                return BadRequest("მომხმარებლის ინფორმაცია არასწორია");
            }

            // 1. Get old MFA Session ID from Cookie
            if (Request.Cookies.TryGetValue(
                "mfa-session", out var oldSessionId))
            {
                // 2. Hash old Session ID
                var hashedOldSessionId = Convert.ToBase64String(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(oldSessionId)
                    )
                );

                // 1. Generate 6-digit OTP
                var code = RandomNumberGenerator
                    .GetInt32(100000, 1000000)
                    .ToString();




                // . Hash OTP using SHA256
                var hashedOtp = Convert.ToBase64String(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(code)
                    )
                );

                var result = await _redisExample.TryResendMfaAsync(
                     hashedOldSessionId,
                     hashedOtp,
                     5
                 );

                if (result == 0)
                    return BadRequest( "გთხოვთ დაელოდოთ");

                if (result == -1)
                    return Unauthorized("MFA სესია ამოიწურა");

                if (result != 1)
                    return BadRequest( "შეცდომა მოხდა");

                await SendMfaCodeAsync(request.Email, code);

                Response.Cookies.Append("mfa-session", oldSessionId, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true, // HTTPS-ზე
                    SameSite = SameSiteMode.Strict,
                    Expires = DateTimeOffset.UtcNow.AddMinutes(3),
                    IsEssential = true
                });
            }else
            {
                return Unauthorized("session is missed");
            }
              

            await _logger.WriteLogAsync(
                "SUCCESS",
                $"MFA კოდი თავიდან გაიგზავნა UserId: {request.UserId}",
                "resetMfa"
            );

            return Ok(new
            {
                message = "კოდი თავიდან გაიგზავნა Mail-ზე"
            });
        }


        [EnableRateLimiting("MfaVerifyLimit")]
        [HttpPost("verify-mfa")]
        public async Task<IActionResult> VerifyMfa([FromBody] MfaRequest request)
        {
            await _logger.WriteLogAsync("INFO", $" მოთხოვნა დაიწყო", "verifyMfa");


            // 1. Get MFA Session ID from HttpOnly Cookie
            if (!Request.Cookies.TryGetValue(
                "mfa-session", out var sessionId))
            {
                return Unauthorized("MFA სესია არ არსებობს ან ამოიწურა");
            }

            // 2. Hash Session ID using SHA256
            var hashedSessionId = Convert.ToBase64String(
                SHA256.HashData(
                    Encoding.UTF8.GetBytes(sessionId)
                )
            );

            // 3. Find MFA session in Redis
            var redisKey = $"mfa:{hashedSessionId}";

            // 3. Get OTP hash from Redis Hash
            var storedOtpHash = await _redisExample.GetMfaOtpHashAsync(hashedSessionId);




            if (storedOtpHash == null)
            {

                Console.WriteLine("its error again");
                Response.Cookies.Delete("mfa-session");

                return Unauthorized("MFA სესია ამოიწურა");
            }





            // 4. Hash entered OTP
            var inputHash = TokenHelper.HashedThings(request.Code);

            // 5. Compare OTP
            if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(inputHash),
                Convert.FromBase64String(storedOtpHash)))
            {
                // 6. Decrement attempts
                var remainingAttempts =
                    await _redisExample.DecrementMfaAttemptsAsync(hashedSessionId);

                if (remainingAttempts <= 0)
                {
                    Response.Cookies.Delete("mfa-session");

                    return Unauthorized("მცდელობების რაოდენობა ამოიწურა");
                }

                return BadRequest($"დარჩენილი მცდელობა {remainingAttempts}");
            }

            // 7. OTP correct - Delete MFA Redis session
            await _redisExample.RemoveMfaAsync(hashedSessionId);
            await _redisExample.RemoveCooldownAsync(hashedSessionId);
            

            // 8. Delete MFA Cookie
            Response.Cookies.Delete("mfa-session");


            var uniqueId = GenerateSecureToken();
            var expiration = TimeSpan.FromMinutes(30);

            // Georgian time
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
            var utcNow = DateTime.UtcNow;
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);


            var user = await _userRepository.GetByIdAsync(request.UserId);

            var time = georgianNow.ToString("HH:mm:ss");

            var clientInfo = GetClientInfo();
            Console.WriteLine(clientInfo.Browser);

            var hashedToken = TokenHelper.HashedThings(uniqueId);

            if(user != null && user.id != null && user.fullname != null)
            {
            var session = new Session
            {
                SessionId = hashedToken,
                UserId = user.id,
                UserName = user.fullname,
                ConnectionId = null,
                CreatedAt = utcNow,
                CreateAtGeorigaTime=time,
                LastActivity = utcNow,
                LastActivityGeorgiaTime=time,
                LastHeartbeat = utcNow,
                LastHeartBeatGeorgianTime=time,
                browser = clientInfo.Browser,
                device = clientInfo.Device,
                ipAddress = clientInfo.IpAddress,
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
            }else
            {
                return BadRequest("MFA პრობლემა");
            }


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
                Credentials = new NetworkCredential("topuria2074@gmail.com", "vpzy qrel zypz eahj"),
                EnableSsl = true
            };

            var mail = new MailMessage("topuria2074@gmail.com", toEmail)
            {
                Subject = "MFA Code",
                Body = $"ვერიფიკაციის კოდი არის {code}"
            };

            await smtp.SendMailAsync(mail);
        }


        private (string Browser, string Device, string IpAddress) GetClientInfo()
        {
            var userAgent = Request.Headers["User-Agent"].ToString();

            var browser = "Unknown";
            var device = "Unknown";

            if (userAgent.Contains("Edg/"))
                browser = "Microsoft Edge";
            else if (userAgent.Contains("Chrome/"))
                browser = "Google Chrome";
            else if (userAgent.Contains("Firefox/"))
                browser = "Mozilla Firefox";
            else if (userAgent.Contains("Safari/"))
                browser = "Safari";

            if (userAgent.Contains("Android"))
                device = "Android";
            else if (userAgent.Contains("iPhone"))
                device = "iPhone";
            else if (userAgent.Contains("iPad"))
                device = "iPad";
            else if (userAgent.Contains("Windows"))
                device = "Windows PC";
            else if (userAgent.Contains("Macintosh"))
                device = "Mac";
            else if (userAgent.Contains("Linux"))
                device = "Linux";

            var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
                            ?? "Unknown";

            return (browser, device, ipAddress);
        }

       private async Task CreateMfaCodeAndSetInRedis(
    string userEmail,
    HttpContext httpContext)
{
    // 1. Generate 6-digit OTP
    var code = RandomNumberGenerator
        .GetInt32(100000, 1000000)
        .ToString();

    // 2. Generate Session ID (32 random bytes)
    var sessionId = Convert.ToBase64String(
        RandomNumberGenerator.GetBytes(32)
    );

    // 3. Hash Session ID using SHA256
    var hashedSessionId = Convert.ToBase64String(
        SHA256.HashData(
            Encoding.UTF8.GetBytes(sessionId)
        )
    );

    // 4. Hash OTP using SHA256
    var hashedOtp = Convert.ToBase64String(
        SHA256.HashData(
            Encoding.UTF8.GetBytes(code)
        )
    );

    // 5. Create MFA session data
    var mfaData = new MfaSessionData
    {
        HashedOtp = hashedOtp,
        RemainingAttempts = 5
    };

    // 6. Redis Keys
    var coolDown = $"cooldown:{hashedSessionId}";
    var redisKey = $"mfa:{hashedSessionId}";

    // 7. Serialize and store in Redis for 3 minutes
    await _cache.SetStringAsync(
        redisKey,
        JsonSerializer.Serialize(mfaData),
        new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow =
                TimeSpan.FromMinutes(3)
        }
    );

    // 8. Save Session ID in HttpOnly Cookie
    httpContext.Response.Cookies.Append(
        "mfa-session",
        sessionId,
        new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Expires = DateTime.UtcNow.AddMinutes(3),
            Path = "/"
        }
    );

    // 9. Send MFA code via Gmail
    await SendMfaCodeAsync(userEmail, code);
}
        public class MfaSessionData
        {
            public string HashedOtp { get; set; } = string.Empty;

            public int RemainingAttempts { get; set; } = 5;
        }
    }
}













