using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Security;
using ASP.MongoDb.API.Security.Permissions;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.SignalIR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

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
        private readonly IHubContext<NotificationHub> _hubContext;


        public UsersController(IUserRepository userRepository, RedisExample redisExample, IFileService fileService, UserRoles userRoles, IConfiguration configuration, IHubContext<NotificationHub> hubContext)
        {
            _repository = userRepository;
            _redisExample = redisExample;
            _fileService = fileService;
            _userRoles = userRoles;
            _logger = new FileLogger(configuration, "UserAPI");
            _hubContext = hubContext;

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
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> EditUserData([FromForm] Users user)
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "editUser");

            var (userId, permissionResult) = await CheckAdminPermission();

            if (permissionResult != null)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "მომხმარებელს არ აქვს ადმინის უფლება",
                    "editUser"
                );

                return permissionResult;
            }

            if (user == null)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "user არის null",
                    "editUser"
                );

                return BadRequest("მომხმარებლის მონაცემები არ არის მოწოდებული");
            }

            if (string.IsNullOrEmpty(user.id))
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "user.id არის null",
                    "editUser"
                );

                return BadRequest("მომხმარებლის ID არ არის მითითებული");
            }

            string? newFilePath = null;
            string? oldImageUrl = null;

            try
            {
                var currentUser = await _repository.GetByIdAsync(user.id);

                if (currentUser == null)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"ვერ მოიძებნა UserId: {user.id}",
                        "editUser"
                    );

                    return NotFound("მომხმარებელი ვერ მოიძებნა ბაზაზე");
                }

                // ძველი სურათის მისამართს ვინახავთ
                oldImageUrl = currentUser.imgUrl;

                // ახალი სურათის ატვირთვა მხოლოდ მაშინ,
                // თუ React-იდან ახალი ფაილი მოვიდა
                if (user.file != null)
                {
                    if (!await ImageValidator.IsValidImage(user.file))
                    {
                        return BadRequest(
                            "დაუშვებელი სურათი. ნებადართულია JPG, PNG და WEBP, მაქსიმუმ 5 MB."
                        );
                    }

                    string subFolder = "userImages";

                    var targetFolder = _fileService.GetTargetFolder(subFolder);

                    Directory.CreateDirectory(targetFolder);

                    var extension = Path.GetExtension(user.file.FileName)
                        .ToLowerInvariant();

                    var uniqueFileName = $"{Guid.NewGuid()}{extension}";

                    newFilePath = Path.Combine(targetFolder, uniqueFileName);

                    await using (var stream = System.IO.File.Create(newFilePath))
                    {
                        await user.file.CopyToAsync(stream);
                    }

                    currentUser.imgUrl = Path.Combine(
                        subFolder,
                        uniqueFileName
                    ).Replace("\\", "/");
                }

                // მომხმარებლის დანარჩენი მონაცემების განახლება
                currentUser.fullname = user.fullname;
                currentUser.userId = user.userId;
                currentUser.dateOfBirth = user.dateOfBirth;
                currentUser.phone = user.phone;
                currentUser.email = user.email;
                currentUser.username = user.username;

                // სტატუსის ცვლილება
                if (user.status == "აქტიური")
                {
                    currentUser.status = "აქტიური";
                    currentUser.isAdminBloked = false;
                }
                else if (user.status == "არა აქტიური")
                {
                    currentUser.status = "არა აქტიური";
                    currentUser.isAdminBloked = true;
                }

                // პაროლის განახლება მხოლოდ ახალი პაროლის არსებობისას
                if (!string.IsNullOrEmpty(user.passwordHash))
                {
                    currentUser.passwordHash =
                        BCrypt.Net.BCrypt.HashPassword(user.passwordHash);
                }

                // MongoDB-ში მონაცემების განახლება
                await _repository.UpdateAsync(user.id, currentUser);

                if (currentUser.isAdminBloked == true)
                {
                    // ჯერ ვიღებთ მომხმარებლის აქტიურ SignalR კავშირებს
                    var connectionIds =
                        await _redisExample.GetUserConnectionIdsAsync(user.id);

                    // შემდეგ ვაუქმებთ Redis სესიებს
                    var revokedCount =
                        await _redisExample.RevokeAllUserSessionsAsync(user.id);

                    // ბოლოს ვუგზავნით გამოსვლის შეტყობინებას
                    foreach (var connectionId in connectionIds)
                    {
                        Console.WriteLine(connectionId);
                        await _hubContext.Clients
                            .Client(connectionId)
                            .SendAsync("forceLogout");
                    }

                    await _logger.WriteLogAsync(
                        "INFO",
                        $"მომხმარებლის {user.id} გაუქმდა {revokedCount} სესია",
                        "editUser"
                    );
                }





                // ძველი სურათის წაშლა მხოლოდ MongoDB-ის
                // წარმატებული განახლების შემდეგ
                if (newFilePath != null &&
                    !string.IsNullOrEmpty(oldImageUrl) &&
                    oldImageUrl != currentUser.imgUrl)
                {
                    try
                    {
                        _fileService.DeleteFile(oldImageUrl);
                    }
                    catch (Exception fileEx)
                    {
                        // ძველი ფაილის წაშლის შეცდომამ
                        // მომხმარებლის განახლება არ უნდა გააუქმოს
                        await _logger.WriteLogAsync(
                            "WARNING",
                            $"ძველი სურათი ვერ წაიშალა: {fileEx.Message}",
                            "editUser"
                        );
                    }
                }

                await _logger.WriteLogAsync(
                    "SUCCESS",
                    $"User {user.id} წარმატებით განახლდა",
                    "editUser"
                );

                return Ok("User განახლდა წარმატებით");
            }
            catch (Exception ex)
            {
                // თუ ახალი ფაილი შეიქმნა, მაგრამ
                // MongoDB-ის განახლება ვერ დასრულდა,
                // ვშლით ახალ ფაილს
                if (newFilePath != null)
                {
                    try
                    {
                        if (System.IO.File.Exists(newFilePath))
                        {
                            System.IO.File.Delete(newFilePath);
                        }
                    }
                    catch (Exception cleanupEx)
                    {
                        await _logger.WriteLogAsync(
                            "WARNING",
                            $"ახალი ფაილის გასუფთავება ვერ მოხერხდა: {cleanupEx.Message}",
                            "editUser"
                        );
                    }
                }

                await _logger.WriteLogAsync(
                    "ERROR",
                    $"EditUser Exception: {ex.Message}",
                    "editUser"
                );

                return StatusCode(500, "მომხმარებლის განახლების პრობლემა");
            }
        }


        [HttpGet("getUserById/{id}")]
        public async Task<IActionResult> GetUserById(string id)
        {
            await _logger.WriteLogAsync("INFO", $" მოთხოვნა დაიწყო", "getUserById");

            var (userId, permissionResult) = await CheckAdminPermission();

            if (permissionResult != null)
            {
                await _logger.WriteLogAsync(
                    "WARNING",
                    "მომხმარებელს არ აქვს შესაბამისი უფლება",
                    "getUserById"
                );

                return permissionResult;
            }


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
            newData.passwordHash = "";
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
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([FromForm] Users user)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "addUsers");

            var (userId, permissionResult) = await CheckAdminPermission();
            if (permissionResult != null)
            {
                await _logger.WriteLogAsync("ERROR", "Create User მოთხოვნის დროს მომხმარებელს არ აქვს ადმინის უფლება", "addUsers");
                return permissionResult;
            }

            if (string.IsNullOrWhiteSpace(user.passwordHash))
            {
                return BadRequest("პაროლის მითითება აუცილებელია");
            }

            user.passwordHash =
                BCrypt.Net.BCrypt.HashPassword(user.passwordHash);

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
        [ValidateAntiForgeryToken]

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

            var result = filteredUsers.Select(u => new { u.id, u.fullname, u.position, u.phone, u.level, u.status });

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
                    await _logger.WriteLogAsync(
                        "WARNING",
                        $"მომხმარებელს {userId} არ აქვს Admin-ის უფლება",
                        "CheckAdminPermission"
                    );

                    return (
                        null,
                        StatusCode(403, "წვდომა აკრძალულია")
                    );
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
