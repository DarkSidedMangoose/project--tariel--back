using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Security.Permissions;
using ASP.MongoDb.API.Services;
using Microsoft.AspNetCore.Mvc;

using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Controllers
{
    //[Authorize(Policy = "SuperAdminPolicy")]
    [Route("api/[controller]")]
    [ApiController]
    public class UsersController : ControllerBase
    {
        private readonly RedisExample _redisExample;
        private readonly IUserRepository _repository;
        private readonly IFileService _fileService;
        private readonly UserRoles _userRoles;
        private readonly FileLogger _logger;


        public UsersController(IUserRepository userRepository, RedisExample redisExample, IFileService fileService, UserRoles userRoles, IConfiguration configuration)
        {
            _repository = userRepository;
            _redisExample = redisExample;
            _fileService = fileService;
            _userRoles = userRoles;
            _logger = new FileLogger(configuration, "UserAPI");

        }

        [HttpGet]
        public async Task<IActionResult> GetAllUser()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "GetAllUser");

            try
            {
                var users = await _repository.GetAllAsync();

                if (users == null || !users.Any())
                {
                    await _logger.WriteLogAsync("ERROR", "მომხმარებლები ვერ მოიძებნა", "GetAllUser");
                    return Ok(new List<Users>());
                }

                await _logger.WriteLogAsync("SUCCESS", $"მომხმარებლები წარმატებით წამოიღეს ({users.Count()} ჩანაწერი)", "GetAllUser");
                return Ok(users);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"GetAllUser Exception: {ex.Message}", "GetAllUser");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> Get(string id)
        {
            await _logger.WriteLogAsync("INFO", "  მოთხოვნა დაიწყო", "GetUser");

            if (string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync("ERROR", "Get User მოთხოვნის დროს id არის null ან ცარიელი", "GetUser");
                return BadRequest("მომხმარებლის Id-არის null ან ცარიელი");
            }

            try
            {
                var user = await _repository.GetByIdAsync(id);
                if (user == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"User ვერ მოიძებნა Id: {id}", "GetUser");
                    return NotFound("User not found");
                }

                await _logger.WriteLogAsync("SUCCESS", $"User წარმატებით მოიძებნა Id: {id}", "GetUser");
                return Ok(user);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"User Exception: {ex.Message}", "GetUser");
                return StatusCode(500, "სერვერის პრობლემა.");
            }
        }

        [HttpGet("checkToken")]
        public async Task<IActionResult> CheckToken()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "CheckToken");

            var sessionToken = Request.Cookies["session-token"];



            if (sessionToken == null)
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session-token ვერ მოიძებნა Cookie-დან", "CheckToken");
                return Unauthorized("ტოკენი ვერ მოიძებნა");
            }

            try
            {
                var hashedToken = TokenHelper.HashedThings(sessionToken);

                var session =
    await _redisExample.GetSessionByToken(hashedToken);

                if (session == null)
                {
                    await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session ვერ მოიძებნა", "CheckToken");
                    return Unauthorized("სესია ვერ მოიძებნა");
                }

                if (!session.IsActive)
                {
                    await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს session არ არის აქტიური", "CheckToken");

                    return Unauthorized("სესია არაა აქტიური");
                }
                var userId = session.UserId;
                if (userId != null)
                {
                    await _logger.WriteLogAsync("SUCCESS", $" სესიის ტოკენი წარმატებით მოიძებნა UserId: {userId}", "CheckToken");
                    return Ok("სესიის ტოკენი მოიძებნა წარმატებით");
                }
                else
                {
                    await _logger.WriteLogAsync("ERROR", " ვერ მოიძებნა UserId მოცემული sessionToken-ით", "CheckToken");

                    return Unauthorized("რედის-ში სესიის ტოკენი ვერ მოიძებნა");
                }
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $" Exception: {ex.Message}", "CheckToken");
                return StatusCode(500, "სერვერის პრობლემა");
            }
        }




        [HttpPost("editUser")]
        public async Task<IActionResult> EditUserData([FromForm] Users user)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "editUser");


            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "editUser");
                return permissionResult;
            }

            if (user == null)
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს user არის null", "editUser");
                return NotFound("მომხმარებლის მიერ მიღებული პარამეტრები არის null.");
            }

            if (string.IsNullOrEmpty(user.id))
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს user.id არის null", "editUser");
                return NotFound("მომხმარებლის Id ვერ მოიძებნა ბაზაზე.");
            }

            var currentUser = await _repository.GetByIdAsync(user.id);
            if (currentUser == null)
            {
                await _logger.WriteLogAsync("ERROR", $"  ვერ მოიძებნა UserId: {user.id}", "editUser");
                return NotFound("მომხმარებელი ვერ მოიძებნა ბაზაზე.");
            }

            // Handle file upload
            if (user.file != null && user.file.Length > 0 && user.file.ContentType.StartsWith("image"))
            {
                string subFolder = "userImages";
                var targetFolder = _fileService.GetTargetFolder(subFolder);
                var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(user.file.FileName)}";
                var filePath = Path.Combine(targetFolder, uniqueFileName);

                try
                {
                    if (!string.IsNullOrEmpty(currentUser.imgUrl))
                        _fileService.DeleteFile(currentUser.imgUrl);

                    await using var stream = System.IO.File.Create(filePath);
                    await user.file.CopyToAsync(stream);
                       
                    currentUser.imgUrl = Path.Combine(subFolder, uniqueFileName).Replace("\\", "/");
                }
                catch (Exception ex)
                {
                    await _logger.WriteLogAsync("ERROR", $" ფაილის შენახვის დროს Exception: {ex.Message}", "editUser");
                    return StatusCode(500, $"ფაილის შენახვის პრობლემა: {ex.Message}");
                }
            }

            // Update other fields
            currentUser.fullname = user.fullname;
            currentUser.userId = user.userId;
            currentUser.dateOfBirth = user.dateOfBirth;
            currentUser.phone = user.phone;
            currentUser.email = user.email;
            currentUser.username = user.username;
            if(currentUser.status == "არა აქტიური" && user.status == "აქტიური")
            {
            currentUser.status = user.status;
                currentUser.isAdminBloked = false;
            }
            else if(currentUser.status == "აქტიური" && user.status == "არა აქტიური")
            {
                currentUser.isAdminBloked = true;
                currentUser.status = user.status;
            }else if(currentUser.status == "აქტიური" && user.status == "აქტიური")
            {
                currentUser.isAdminBloked = false;
                currentUser.status = user.status;
            }
            else if(currentUser.status == "არა აქტიური" && user.status == "არა აქტიური")
            {
                currentUser.isAdminBloked = true;
                currentUser.status = user.status;
            }

            if (!string.IsNullOrEmpty(user.passwordHash))
                currentUser.passwordHash = BCrypt.Net.BCrypt.HashPassword(user.passwordHash);


            await _repository.UpdateAsync(user.id, currentUser);

            await _logger.WriteLogAsync("SUCCESS", $"User {user.id} წარმატებით განახლდა", "editUser");
            return Ok("User განახლდა წარმატებით");
        }



        [HttpGet("getUserById/{id}")]
        public async Task<IActionResult> GetUserById(string id)
        {
            await _logger.WriteLogAsync("INFO", $" მოთხოვნა დაიწყო", "getUserById");

            if (string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს id არის null", "getUserById");
                return NotFound("მომხმარებელი ვერ მოიძებნა");
            }

            var newData = await _repository.GetByIdAsync(id);
            if (newData == null)
            {
                await _logger.WriteLogAsync("ERROR", $"  ვერ მოიძებნა UserId: {id}", "getUserById");
                return NotFound("მომხმარებლის ინფორმაცია ბაზაზე ვერ მოიძებნა");
            }

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით მოიძებნა UserId: {id}", "getUserById");
            return Ok(newData);
        }


        [HttpGet("getUserInfoDetails")]
        public async Task<IActionResult> GetUserInfoDetails()
        {
            await _logger.WriteLogAsync("INFO", $" მოთხოვნა დაიწყო", "getUserInfoDetails");

            var sessionToken = Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს session-token ვერ მოიძებნა Cookie-დან", "getUserInfoDetails");
                return Unauthorized("ტოკენი ვერ მოიძებნა");
            }

            var hashedToken = TokenHelper.HashedThings(sessionToken);
            var session =
    await _redisExample.GetSessionByToken(hashedToken);

            if (session == null)
            {
                await _logger.WriteLogAsync("ERROR", " Redis-ში სესია ვერ მოიძებნა", "getUserInfoDetails");

                return Unauthorized("სესია ვერ მოიძებნა");
            }

            if (!session.IsActive)
            {
                await _logger.WriteLogAsync("ERROR", " სესია არ არის აქტიური ", "getUserInfoDetails");

                return Unauthorized("სესია არაა აქტიური");
            }

            var userId = session.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                await _logger.WriteLogAsync("ERROR", " Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "getUserInfoDetails");
                return Unauthorized("რედისში ტოკენი ვერ მოიძებნა");
            }

            var userInfo = await _repository.GetByIdAsync(userId);
            if (userInfo == null)
            {
                await _logger.WriteLogAsync("ERROR", $"  ვერ მოიძებნა UserId: {userId} მონაცემთა ბაზაში", "getUserInfoDetails");
                return NotFound("მომხმარებლის ინფორმაცია ვერ მოიძებნა");
            }

            var filePath = _fileService.GetFullFilePath(userInfo.imgUrl);
            var userData = new
            {
                imgUrl = userInfo.imgUrl,
                fullname = userInfo.fullname,
                userId = userInfo.userId,
                phone = userInfo.phone,
                email = userInfo.email,
                dateOfBirth = userInfo.dateOfBirth,
                rating = userInfo.rating,
                amountOfFinishedTasks = userInfo.amountOfFinishedTasks,
                amountOfOnGoingTasks = userInfo.amountOfOnGoingTasks,
                winTasks = userInfo.winTasks,
                loseTasks = userInfo.loseTasks
            };

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით დაბრუნდა UserId: {userId}", "getUserInfoDetails");
            return Ok(userData);
        }


        [HttpGet("getLawyers")]
        public async Task<IActionResult> GetLawyers()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getLawyers");

            var users = await _repository.GetAllAsync();
            if (users == null)
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს მომხმარებლები ვერ მოიძებნა Mongo-დან", "getLawyers");
                return BadRequest("users getting problem from mongo");
            }

            var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
            var georgiaNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgiaTimeZone);

            var result = users.Select(u => new { u.id, u.fullname });

            await _logger.WriteLogAsync("INFO", $" წარმატებით დაბრუნდა {result.Count()} ჩანაწერი", "getLawyers");
            return Ok(new { date = georgiaNow.ToString("yyyy-MM-dd HH:mm:ss"), response = result });
        }




        [HttpGet("getUserInfo")]
        public async Task<IActionResult> GetUserInfo()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getUserInfo");

            var sessionToken = Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", "  მოთხოვნის დროს session-token ვერ მოიძებნა Cookie-დან", "getUserInfo");
                return Unauthorized("ტოკენი ვერ მოიძებნა Cookie-დან");
            }

            var hashedToken = TokenHelper.HashedThings(sessionToken);


            var session =
                await _redisExample.GetSessionByToken(hashedToken);

            if (session == null)
            {
                await _logger.WriteLogAsync("ERROR", " Redis-ში სესია ვერ მოიძებნა", "GetUserInfo");

                return Unauthorized("სესია ვერ მოიძებნა");
            }

            if (!session.IsActive)
            {
                await _logger.WriteLogAsync("ERROR", " სესია არ არის აქტიური ", "GetUserInfo");

                return Unauthorized("სესია არაა აქტიური");
            }

            var userId = session.UserId;

            if (string.IsNullOrEmpty(userId))
            {
                await _logger.WriteLogAsync("ERROR", "  Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "getUserInfo");
                return Unauthorized("ტოკენი არ არის ვალიდური");
            }

            var userInfo = await _repository.GetByIdAsync(userId);
            if (userInfo == null)
            {
                await _logger.WriteLogAsync("ERROR", $"  ვერ მოიძებნა UserId: {userId}", "getUserInfo");
                return Unauthorized("მომხმარებელი ვერ მოიძებნა");
            }

            var desireInfo = new { userInfo.id, userInfo.fullname, userInfo.level, userInfo.imgUrl, userInfo.role };

            await _logger.WriteLogAsync("SUCCESS", $"  წარმატებით დაბრუნდა UserId: {userId}", "getUserInfo");
            return Ok(desireInfo);
        }




        [HttpPost("addUsers")]
        public async Task<IActionResult> Create([FromForm] Users user)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "addUsers");

            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", "Create User მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "addUsers");
                return permissionResult;
            }

            if (string.IsNullOrEmpty(user.passwordHash))
                user.passwordHash = BCrypt.Net.BCrypt.HashPassword("Sarancha1#");
            else
                user.passwordHash = BCrypt.Net.BCrypt.HashPassword(user.passwordHash);

            if (user.file != null && user.file.Length > 0 && user.file.ContentType.StartsWith("image"))
            {
                string subFolder = "userImages";
                var targetFolder = _fileService.GetTargetFolder(subFolder);
                var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(user.file.FileName)}";
                var filePath = Path.Combine(targetFolder, uniqueFileName);

                try
                {
                    await using var stream = System.IO.File.Create(filePath);
                    await user.file.CopyToAsync(stream);
                    user.imgUrl = Path.Combine(subFolder, uniqueFileName).Replace("\\", "/");
                }
                catch (Exception ex)
                {
                    await _logger.WriteLogAsync("ERROR", $"Create User ფაილის შენახვის დროს Exception: {ex.Message}", "addUsers");
                    return StatusCode(500, $"ფაილი ვერ შეინახა: {ex.Message}");
                }
            }

            user.rating = "5.0";
            user.amountOfFinishedTasks = 0;
            user.amountOfOnGoingTasks = 0;
            user.position = "ადვოკატი";
            user.level = 1;
            user.status = "აქტიური";
            user.role = "lawyer";
            user.winTasks = 0;
            user.loseTasks = 0;

            await _repository.CreateAsync(user);

            await _logger.WriteLogAsync("SUCCESS", $" {user.fullname} წარმატებით დაემატა", "addUsers");
            return Ok("მომხმარებელი შეიქმნა წარმატებით");
        }


        [HttpDelete("DelUser{id}")]
        public async Task<IActionResult> Delete(string id)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "DelUser");

            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", " Delete User მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "DelUser");
                return permissionResult;
            }

            await _repository.DeleteAsync(id);
            await _logger.WriteLogAsync("SUCCESS", $" {id} წარმატებით წაიშალა", "DelUser");
            return Ok(new { success = true, message = "deleted" });
        }

        [HttpGet("AllUsersDesiredData")]
        public async Task<IActionResult> GetDataForConfigurations()
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "AllUsersDesiredData");

            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", " GetDataForConfigurations მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "AllUsersDesiredData");
                return permissionResult;
            }

            var users = await _repository.GetAllAsync();
            var desiredInfoOfUsers = users.Select(d => new { d.id, d.fullname, d.position, d.level, d.status }).ToList();

            await _logger.WriteLogAsync("Success", $"GetDataForConfigurations წარმატებით დაბრუნდა {desiredInfoOfUsers.Count} ჩანაწერი", "AllUsersDesiredData");
            return Ok(desiredInfoOfUsers);
        }


        public class GetData {
            public string? searchData { get; set; }
        }


        [HttpGet("getFilteredUsers")]
        public async Task<IActionResult> GetFilteredUsers([FromQuery] GetData filterData)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getFilteredUsers");

            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "getFilteredUsers");
                return permissionResult;
            }

            if (filterData == null)
            {
                await _logger.WriteLogAsync("ERROR", " filterData არის null", "getFilteredUsers");
                return BadRequest("მომხმარებლისგან მიღებული ინფორმაცია არის null");
            }

            var users = await _repository.GetAllAsync();
            if (users == null)
            {
                await _logger.WriteLogAsync("ERROR", " მომხმარებლები ვერ მოიძებნა Mongo-დან", "getFilteredUsers");
                return BadRequest("ბაზაზე ვერ მოიძებნა მომხმარებლები");
            }

            var filteredUsers = users;
            if (!string.IsNullOrWhiteSpace(filterData.searchData))
            {
                filteredUsers = users.Where(u => u.fullname != null &&
                                                 u.fullname.Contains(filterData.searchData, StringComparison.OrdinalIgnoreCase));
            }

            var result = filteredUsers.Select(u => new { u.id, u.fullname, u.position, u.level, u.status });

            await _logger.WriteLogAsync("SUCCESS", $" წარმატებით დაბრუნდა {result.Count()} ჩანაწერი", "getFilteredUsers");
            return Ok(result);
        }




        public class Image
        {
            public string? identifier { get; set; } 
            public string? image { get; set; }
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
                var session =
                 await _redisExample.GetSessionByToken(hashedToken);

                if (session == null)
                {
                    await _logger.WriteLogAsync("ERROR", " Redis-ში Session ვერ მოიძებნა", "CheckAdminPermission");

                    return (null, NotFound("სესია ვერ მოიძებნა"));
                }

                if (!session.IsActive)
                {
                    await _logger.WriteLogAsync("ERROR", " Redis-ში Session არ იყო აქტიური {IsActive=false}", "CheckAdminPermission");

                    return (null,
                        Unauthorized("სესია არ არის აქტიური"));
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

                        session.IsActive = false;

                        await _redisExample.UpdateSession(
                            session.SessionId,
                            session
                        );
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
