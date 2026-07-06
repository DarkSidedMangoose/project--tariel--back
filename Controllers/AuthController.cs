// AuthController.cs
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IServerLogsRepository _serverLogsRepository;
        private readonly IUserRepository _userRepository;
        private readonly IConfiguration _configuration; // For accessing the secret key
        private readonly IDistributedCache _cache;

        public AuthController(IUserRepository userRepository, IConfiguration configuration, IDistributedCache cache)
        {
            _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        }
        [HttpPost("eraseSessionToken")]
        public async Task<IActionResult> EraseSessionToken([FromServices] IDistributedCache cache)
        {
            var sessionToken = HttpContext.Request.Cookies["session-token"];
            if(string.IsNullOrEmpty(sessionToken))
            {
                return Unauthorized("session Token is missed from cookies");
            }
            var hashedToken = TokenHelper.HashedThings(sessionToken);
            var userId = await cache.GetStringAsync($"session:{hashedToken}");
            if(string.IsNullOrEmpty(userId))
            {
                return Unauthorized("sessionToken is missed from redis");
            }

            await cache.RemoveAsync($"session:{hashedToken}");

            
                // Remove cookie by setting it with an expired date
                HttpContext.Response.Cookies.Append("session-token", "", new CookieOptions
                {
                    HttpOnly = true,
                    Secure = true,
                    SameSite = SameSiteMode.Strict,
                    Expires = DateTime.UtcNow.AddDays(-1) // Expired in the past
                });
               
            return Ok(new { message = "session token removed succesfully" });
        }
        [HttpGet("LogOut")]
        public async Task<IActionResult> LogOut([FromQuery] string Id)
        {
            if (string.IsNullOrEmpty(Id))
            {
                return BadRequest("token is missed");
            }

            var sessionToken = HttpContext.Request.Cookies["session-token"];
            var hashedToken = TokenHelper.HashedThings(sessionToken);
            await _cache.RemoveAsync($"session:{hashedToken}");



            Console.WriteLine("everything work well");
            HttpContext.Session.Remove("session-token");

            // Expire the HttpOnly cookie
            Response.Cookies.Append("session-token", "", new CookieOptions
            {
                Expires = DateTime.UtcNow.AddDays(-1), // Forces expiration
                HttpOnly = true, // Keeps it secure
                Secure = true, // Required if using HTTPS
                SameSite = SameSiteMode.Strict // Adjust based on security needs
            });

            return Ok("Session-token cookie removed successfully.");
        }

        [HttpPost("updateSessionToken")]
        public async Task<IActionResult> UpdateSessionToken([FromServices] IDistributedCache cache)
        {
            var sessionToken = HttpContext.Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                return Unauthorized("Session token is missing");
            }

            var hashedToken = TokenHelper.HashedThings(sessionToken);

            var userId = await cache.GetStringAsync($"session:{hashedToken}");
            if (userId == null)
            {
                return Unauthorized("Session token not found or expired");
            }

            await cache.RemoveAsync($"session:{hashedToken}");

            // Generate secure session token
            var newToken = GenerateSecureToken();
            var expiration = TimeSpan.FromMinutes(30);

            var newTokenHashed = TokenHelper.HashedThings(newToken);

            await cache.SetStringAsync($"session:{newTokenHashed}", userId, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiration
            });

            HttpContext.Response.Cookies.Append("session-token", newToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTime.UtcNow.Add(expiration)
            });

            return Ok(new { message = "Session token updated successfully" });
        }



        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest loginRequest,
                                       [FromServices] LoginAttemptService attemptService)
        {
            if (loginRequest == null)
                return BadRequest("Login request is missing.");

            if (string.IsNullOrEmpty(loginRequest.Username) || string.IsNullOrEmpty(loginRequest.Password))
                return BadRequest("Username or password is missing.");

            if (await attemptService.IsLockedOutAsync(loginRequest.Username))
                return Unauthorized("მომხმარებელი დაბლოკილია 15 წუთით.");


            var users = await _userRepository.GetAllAsync();
            var user = users.FirstOrDefault(u => u.username == loginRequest.Username);

            if (user == null || user.status == "არა აქტიური" || !BCrypt.Net.BCrypt.Verify(loginRequest.Password, user.passwordHash))
            {
                if(!BCrypt.Net.BCrypt.Verify(loginRequest.Password, user.passwordHash)) {
                    attemptService.RegisterFailedAttemptAsync(loginRequest.Username);
                }
                return Unauthorized("შეყვანილი User ან Password არასწორია");
            }

            if(user.id != null && user.email != null)
            {

            await CreateMfaCodeAndSetInRedis(user.id, user.email);
            } else
            {
                return BadRequest("მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციების მიღება");
            }



            return Ok(new
            {
                message = "MFA Code sent to email",
                userId = user.id,
                userEmail = user.email
            });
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
            if(request.UserId == null || request.Email == null)
            {
                return BadRequest("Unknown Error თავიდან სცადეთ და დაუკავშირდით დეველოპერს");
            }

            await _cache.RemoveAsync($"mfa:{request.UserId}");

            if (request.UserId != null && request.Email != null)
            {

                await CreateMfaCodeAndSetInRedis(request.UserId, request.Email);
            }
            else
            {
                return BadRequest("მონაცემთა ბაზიდან ვერ მოხდა საჭირო ინფორმაციების მიღება");
            }


            return Ok("everything worked well");
        }


        [HttpPost("verify-mfa")]
        public async Task<IActionResult> VerifyMfa([FromBody] MfaRequest request)
        {
            var code = await _cache.GetStringAsync($"mfa:{request.UserId}");
            var inputHash = TokenHelper.HashedThings(request.Code);
            
            if (code == null || code != inputHash)
                return Unauthorized("კოდი არასწორია, ან ამოიწურა მისი მოქმედების დრო");

            // Generate secure session token
            var uniqueId = GenerateSecureToken();
            var expiration = TimeSpan.FromMinutes(30);


            var hashedToken = TokenHelper.HashedThings(uniqueId);
            await _cache.SetStringAsync($"session:{hashedToken}", request.UserId,
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration });

            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Expires = DateTime.UtcNow.Add(expiration)
            };

            Response.Cookies.Append("session-token", uniqueId, cookieOptions);

            return Ok(new { message = "Authentication successful" });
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
                Subject = "Your MFA Code",
                Body = $"Your verification code is {code}"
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

















//var token = GenerateJwtToken(user);

//var cookieOptions = new CookieOptions
//{
//    HttpOnly = true,
//    Secure = true, // Set to true for HTTPS in production
//    SameSite = SameSiteMode.None, // Required for cross-origin requests
//    Path = "/",
//    Expires = DateTime.UtcNow.AddHours(1),
//};

//Response.Cookies.Append("auth-token", token, cookieOptions);



//return Ok(new { message = "Authentication succesful!" });
//        }

//        private string GenerateJwtToken(Users user)
//{
//    // Add the user's role as a standard "role" claim
//    var claims = new[] {
//                new Claim(JwtRegisteredClaimNames.Sub, user.id),  // User's id
//                new Claim(ClaimTypes.Role, user.role) // Role of the user
//            };

//    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_configuration["JwtSettings:SecretKey"]));
//    var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

//    var token = new JwtSecurityToken(
//        issuer: _configuration["JwtSettings:Issuer"],
//        audience: _configuration["JwtSettings:Audience"],
//        claims: claims,
//        expires: DateTime.Now.AddHours(1),
//        signingCredentials: creds);

//    return new JwtSecurityTokenHandler().WriteToken(token);
//}