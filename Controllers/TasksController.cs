using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Models;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.Services.TasksServices;
using ASP.MongoDb.API.SignalIR;
using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using MongoDB.Bson;
using MongoDB.Driver;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using static ASP.MongoDb.API.Entities.Tasks;

namespace ASP.MongoDb.API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TasksController : ControllerBase
    {
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IUserRepository _userRepository;
        private readonly ITasksRepository _tasksRepository;
        private readonly TaskTransactionsService _taskCreationService;
        private readonly RedisExample _redisExample;
        private readonly IFileService _fileService;
        private readonly FileLogger _logger;
        private readonly IGeorgianMapRepository _georgianMapRepository;


       
        public TasksController(
            ITasksRepository tasksRepository,
            TaskTransactionsService taskCreationService,
            IUserRepository userRepository,
            IHubContext<NotificationHub> hubContext,
            RedisExample redisExample,
            IFileService fileService,
            IConfiguration configuration,
            IGeorgianMapRepository georgianMapRepository
            )
        {
            _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
            _taskCreationService = taskCreationService ?? throw new ArgumentNullException(nameof(taskCreationService));
            _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
            _tasksRepository = tasksRepository ?? throw new ArgumentNullException(nameof(tasksRepository));
            _redisExample = redisExample ?? throw new ArgumentNullException(nameof(redisExample));
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _logger = new FileLogger(configuration, "TasksAPI") ?? throw new ArgumentNullException(nameof(configuration));
            _georgianMapRepository = georgianMapRepository;
        }

        [HttpGet("finished")]
        public async Task<IActionResult> GetOnFinished(int skip, int take)
        {
            return await GetFilteredTasksAsync(false, skip, take);

        }
        /// აბრუნებს მიმდინარე დავალებებს (onGoing)
        [HttpGet("onGoing")]
        public async Task<IActionResult> GetOnGoing(int skip, int take)
            => await GetFilteredTasksAsync(true, skip, take);

        /// აბრუნებს მომლოდინე დავალებებს (onPending)
       

       

        ///// აბრუნებს კონკრეტული საქმის სრულ ინფორმაციას ID-ის მიხედვით
        //[HttpGet("getSpecificTaskData")]
        //public async Task<IActionResult> GetSpecificTask([FromQuery] string taskId)
        //{
        //    if (string.IsNullOrEmpty(taskId))
        //        return BadRequest("there is Error not taskId");

        //    var specificTask = await _tasksRepository.GetByIdAsync(taskId);
        //    if (specificTask == null)
        //        return BadRequest("there is not that task something error");

        //    return Ok(specificTask);
        //}

        /// ფილტრაციისთვის საჭირო მოდელი
        public class GetFilteredDatas
        {
            public SearchInterface filterData { get; set; } = null!;
            public string choosedOption { get; set; } = null!;
            public int skip { get; set; }
            public int take { get; set; }
        }

        /// აბრუნებს საქმეებს მოცემული ფილტრების მიხედვით (მომხმარებლის დონისა და სტატუსის გათვალისწინებით)
        [HttpPost("getFilteredData")]
        public async Task<IActionResult> GetFilteredData([FromBody] GetFilteredDatas? filteredData)
        {
            await _logger.WriteLogAsync("INFO", $"მოთხოვნა დაიწყო", "getFilteredData");

            if (filteredData == null || filteredData.filterData == null)
            {


                await _logger.WriteLogAsync("ERROR", $"საქმეების ფილტრის დროს ერთ-ერთი property: filterData ან filterData.filterData იყო null", "getFilteredData");
                return BadRequest("მიღებული ფილტრის მონაცემებიდან ერთ-ერთი იყო null");
            }

            var user = await GetValidUserAsync();
            if (user == null)
            {
                await _logger.WriteLogAsync("ERROR", $"საქმეების ფილტრის დროს იუზერის ვალიდაცია ტოკენით ვერ მოხერხდა", "getFilteredData");
                return Unauthorized("საქმეების ფილტრის დროს იუზერის ვალიდაცია ტოკენით ვერ მოხერხდა");
            }

            var filterBuilder = Builders<Tasks>.Filter;
            var filters = new List<FilterDefinition<Tasks>>();

            // User-level filters (status + userId)
            if(filteredData.choosedOption == "finished")
            {
                Console.WriteLine(filteredData.skip);
            filters.Add(filterBuilder.Eq("status", false));
            }else
            {
                Console.WriteLine(filteredData.skip);

                filters.Add(filterBuilder.Eq("status", true));

            }


            // WorkingCode
            if (!string.IsNullOrEmpty(filteredData.filterData.datas.workingCode))
                filters.Add(filterBuilder.Regex("workingCode",
                    new BsonRegularExpression(filteredData.filterData.datas.workingCode, "i")));

            // Convicted
            if (!string.IsNullOrEmpty(filteredData.filterData.datas.convicted))
                filters.Add(filterBuilder.Regex("convicted",
                    new BsonRegularExpression(filteredData.filterData.datas.convicted, "i")));

            // RegisterDate
            if (!string.IsNullOrEmpty(filteredData.filterData.datas.registerDate))
                filters.Add(filterBuilder.Regex("registerDate",
                    new BsonRegularExpression(filteredData.filterData.datas.registerDate, "i")));

            // Lawyer
            if (!string.IsNullOrEmpty(filteredData.filterData.datas.lawyer))
                filters.Add(filterBuilder.Regex("lawyer",
                    new BsonRegularExpression(filteredData.filterData.datas.lawyer, "i")));

            var combinedFilter = filterBuilder.And(filters);

            try
            {
             
               
                var tasks = await _tasksRepository.GetPagedTasksAsync(
                combinedFilter,
                filteredData.skip,
                filteredData.take
            );

                var results = tasks.Select(t => new
                {
                    t.id,
                    t.workingCode,
                    t.convicted,
                    t.registerDate,
                    t.lawyer,
                    t.dataLogs,
                    t.statusIdentifier,
                    t.lawyerId,
                    t.region
                });


                await _logger.WriteLogAsync("SUCCESS", $"საქმეები წარმატებით გაიფილტრა და დაუბრუნდა მომხმარებელს", "getFilteredData");

                return Ok(results);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"ფილტრაციის დროს მოხდა შეცდომა: {ex.Message}", "getFilteredData");
                return StatusCode(500, "სერვერის შიდა პრობლემა");
            }
           
        }



        /// საქმის დასრულება 
        [HttpPut("endTask")]
        public async Task<IActionResult> EndTask([FromBody] OverTaskRequest? overtaskRequest)
        {
            await _logger.WriteLogAsync("INFO", $"მოთხოვნა დაიწყო", "endTask");

            if (overtaskRequest == null)
            {
                await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს მოხდა შეცდომა: მიღებული Request არის null", "endTask");
                return BadRequest($"დავალების დასრულების დროს მოხდა შეცდომა: მიღებული Request არის null");
            }

            try
            {
                var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
                var georgiaTime = TimeZoneInfo.ConvertTime(DateTime.Now, georgiaTimeZone);

                var taskId = overtaskRequest.taskId;
                if (string.IsNullOrEmpty(taskId))
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს მოხდა შეცდომა: overTaskRequest.taskId არის null", "endTask");
                    return BadRequest($"დავალების დასრულების დროს მოხდა შეცდომა: overTaskRequest.taskId არის null");
                }

                var taskById = await _tasksRepository.GetByIdAsync(taskId);
                if (taskById == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს ვერ მოიძებნა Task ID: {taskId}", "endTask");
                    return NotFound($"დავალების დასრულების დროს ვერ მოიძებნა Task ID: {taskId}");
                }

                var userId = await getUserIdViaSessionToken();
                if (string.IsNullOrEmpty(userId))
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს ვერ მოიძებნა UserId სესიის ტოკენიდან", "endTask");
                    return Unauthorized($"დავალების დასრულების დროს ვერ მოიძებნა UserId სესიის ტოკენიდან");
                }

                if (userId != taskById.lawyerId)
                {

                    var sessionToken = HttpContext.Request.Cookies["session-token"];
                    if(string.IsNullOrEmpty(sessionToken))
                    {
                        await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს იუზერმა,რომლის id-Cookie-ში არც მოიძებნა {userId} სცადა სხვისი საქმის დასრულება (TaskId: {taskId})", "endTask");
                        return Unauthorized("შენ არ ხარ ადმინი და არც სესიის ტოკენი მოიძებნა ნახუი სისტემიდან");
                    }
                    var hashedSessionToken = TokenHelper.HashedThings(sessionToken);
                    await _redisExample.RemoveSessionAsync(hashedSessionToken);

                    HttpContext.Session.Remove("session-token");
                    Response.Cookies.Append("session-token", "", new CookieOptions
                    {
                        Expires = DateTime.UtcNow.AddDays(-1),
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict
                    });
                    await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს იუზერმა {userId} სცადა სხვისი საქმის დასრულება (TaskId: {taskId})", "endTask");
                    return Unauthorized("შენ არ ხარ ადმინი");
                }

                var lawyerUser = await _userRepository.GetByIdAsync(taskById.lawyerId);
                if(lawyerUser == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"მომხმარებელი ვერ მოიძებნა ბაზაზე", "endTask");
                    return BadRequest("მონაცემთა ბაზაში ვერ მოიძებნა მომხმარებელი");
                }

             

                if (overtaskRequest.result == "მოვიგეთ")
                {
                    var ratingString = lawyerUser.rating; // "5.0

                    // გადააქციე double‑ად
                    if (ratingString != "5.0")
                    {

                        if (double.TryParse(ratingString, out double ratingValue))
                        {
                       

                            ratingValue += 0.1;

                            // ისევ string‑ად, ორი ათწილადი
                            string formatted = ratingValue.ToString("F1");
                            lawyerUser.rating = formatted;
                        }
                    }
                    lawyerUser.winTasks += 1;
                }else if(overtaskRequest.result == "წავაგეთ")
                {
                    var ratingString = lawyerUser.rating; // "5.0

                    if (double.TryParse(ratingString, out double ratingValue))
                    {


                        ratingValue -= 0.1;

                        // ისევ string‑ად, ორი ათწილადი
                        string formatted = ratingValue.ToString("F1");
                        lawyerUser.rating = formatted;
                    }
                    lawyerUser.loseTasks += 1;
                }
                lawyerUser.amountOfOnGoingTasks -= 1;
                lawyerUser.amountOfFinishedTasks += 1;
                await _userRepository.UpdateAsync(taskById.lawyerId, lawyerUser);

                taskById.status = false;
                taskById.timeSpan = DateTime.UtcNow;
                taskById.statusIdentifier = overtaskRequest.result == "მოვიგეთ" ? "მოგებული" : overtaskRequest.result == "წავაგეთ" ? "წაგებული" : overtaskRequest.result;
                await _tasksRepository.UpdateAsync(overtaskRequest.taskId, taskById);

                await _logger.WriteLogAsync("SUCCESS", $"Task {taskId} წარმატებით დასრულდა იუზერის {userId} მიერ", "endTask");

                var GeorgianMapState = await _georgianMapRepository.GetAllAsync();
                var first = GeorgianMapState.FirstOrDefault();
                if (first != null && first.id != null)
                {

                    first.amountOfOnGoingAll -= 1;
                    first.amountOfOnFinishedAll += 1;
                    if (overtaskRequest.result == "მოვიგეთ")
                    {
                        first.amountOfFWonAll += 1;
                    }else
                    
                    {
                        first.amountOfLoseAll += 1;
                    }

                    await _logger.WriteLogAsync("SUCCESS", $"დასრულებული საქმეები წარმატებით განახლდა", "addNewTask");

                    if (taskById.region!= null)
                    {
                        var regionInfo = first.datasOfRegions?.FirstOrDefault(r => r.region == taskById.region);

                        if (regionInfo != null)
                        {

                            regionInfo.onGoingTasks -= 1;
                            regionInfo.finishedTasks += 1;
                            if(overtaskRequest.result == "მოვიგეთ")
                            {
                                regionInfo.win += 1;
                            }else
                            {
                                regionInfo.lose += 1;
                            }
                            await _logger.WriteLogAsync("SUCCESS", $"{regionInfo.region}-ს ინფორმაცია რუკაში განახლდა წარმატებით", "endTask");
                        }
                        else
                        {
                            await _logger.WriteLogAsync("ERROR", $"regionInfo არის null, ამიტომ ვერ განახლდა რუკის მონაცემები", "endTask");

                        }
                    }
                    else
                    {
                        await _logger.WriteLogAsync("ERROR", $"request.FirstArgument.addNew არის null, შესაბამისად ვერ მივიღეთ რეგიონი რათა ამ რეგიონის მიმდინარე საქმეები გაზრდილიყო", "endTask");

                    }
                    await _georgianMapRepository.UpdateAsync(first.id, first);
                }
                else
                {
                    await _logger.WriteLogAsync("ERROR", $"first != null ან first.id != null გამოასწორე", "endTask");

                }

                return Ok("დავალება წარმატებით გადავიდა დასრულებული საქმეების რეესტრში");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს მოხდა Exception: {ex.Message}", "endTask");
                return StatusCode(500, $"სერვერის პრობლემა: {ex.Message}");
            }
        }

        /// საქმის აღდგენა
        [HttpPut("recoverTask")]
        public async Task<IActionResult> RecoverTask([FromBody] OverTaskRequest? overtaskRequest)
        {
            await _logger.WriteLogAsync("INFO", $"recoverTask მოთხოვნა დაიწყო", "recoverTask");

            if (overtaskRequest == null)
            {
                await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს მიღებული Request არის null", "recoverTask");
                return BadRequest($"დავალების აღდგენის დროს მიღებული Request არის null");
            }

            try
            {
                var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
                var georgiaTime = TimeZoneInfo.ConvertTime(DateTime.Now, georgiaTimeZone);

                var taskId = overtaskRequest.taskId;
                if (string.IsNullOrEmpty(taskId))
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს მიღებული taskId არის null", "recoverTask");
                    return BadRequest("საქმის TaskId ვერ მოიძებნა");
                }

                var taskById = await _tasksRepository.GetByIdAsync(taskId);
                if (taskById == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს ვერ მოიძებნა Task ID: {taskId}", "recoverTask");
                    return NotFound($"საქმე id-ით {taskId} not found");
                }

                var userId = await getUserIdViaSessionToken();
                if (string.IsNullOrEmpty(userId))
                {
                    await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს ვერ მოიძებნა UserId სესიის ტოკენიდან", "recoverTask");
                    return Unauthorized("დავალების აღდგენის დროს ვერ მოიძებნა UserId სესიის ტოკენიდან");
                }

                if (userId != taskById.lawyerId)
                {

                    var sessionToken = HttpContext.Request.Cookies["session-token"];
                    if(sessionToken == null)
                    {
                        await _logger.WriteLogAsync("ERROR", $"სესიის ტოკენი არ მოიძებნა", "recoverTask");
                        return Unauthorized("სესიის ტოკენი არ მოიძებნა");
                    }
                    var hashedSessionToken = TokenHelper.HashedThings(sessionToken);
                    await _redisExample.RemoveSessionAsync(hashedSessionToken);

                    HttpContext.Session.Remove("session-token");
                    Response.Cookies.Append("session-token", "", new CookieOptions
                    {
                        Expires = DateTime.UtcNow.AddDays(-1),
                        HttpOnly = true,
                        Secure = true,
                        SameSite = SameSiteMode.Strict
                    });
                    await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს იუზერმა {userId} სცადა სხვისი საქმის აღდგენა (TaskId: {taskId})", "recoverTask");
                    return Unauthorized("არა ავტორიზირებული მოთხოვნა ");
                }

                taskById.status = true;
                taskById.timeSpan = DateTime.UtcNow;

                var lawyerUser = await _userRepository.GetByIdAsync(taskById.lawyerId);
                if(lawyerUser == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"მომხმარებელი ვერ მოიძებნა ბაზაში", "recoverTask");
                    return BadRequest("მონაცემთა ბაზაში ვერ მოიძებნა მომხმარებელი");
                }
                lawyerUser.amountOfFinishedTasks -= 1;
                lawyerUser.amountOfOnGoingTasks += 1;

               

                var GeorgianMapState = await _georgianMapRepository.GetAllAsync();
                var first = GeorgianMapState.FirstOrDefault();
                if (first != null && first.id != null)
                {

                    first.amountOfOnGoingAll += 1;
                    first.amountOfOnFinishedAll -= 1;
                    if (taskById.statusIdentifier == "მოგებული")
                    {
                        var ratingString = lawyerUser.rating; // "5.0

                        // გადააქციე double‑ად
                        if (ratingString == "5.0")
                        {

                            
                        }else if (ratingString != "5.0") 
                        {

                            if (double.TryParse(ratingString, out double ratingValue))
                            {


                                ratingValue -= 0.1;

                                // ისევ string‑ად, ორი ათწილადი
                                string formatted = ratingValue.ToString("F1");
                                lawyerUser.rating = formatted;
                            }
                        }


                        lawyerUser.winTasks -= 1;

                        first.amountOfFWonAll -= 1;
                    }
                    else 

                    {
                        var ratingString = lawyerUser.rating;

                        // გადააქციე double‑ად
                        

                            if (double.TryParse(ratingString, out double ratingValue))
                            {


                                ratingValue += 0.1;
                                if(ratingValue > 5.0)
                            {
                                ratingValue = 5.0;
                            }

                                // ისევ string‑ად, ორი ათწილადი
                                string formatted = ratingValue.ToString("F1");
                                lawyerUser.rating = formatted;
                            }



                        lawyerUser.loseTasks -= 1;
                        first.amountOfLoseAll -= 1;
                    }

                    await _logger.WriteLogAsync("SUCCESS", $"რუკაში წარმატებით დაუბრუნდა ძველ მონაცემებს რაც იყო საქმის აღდგენამდე", "recoverTask");

                    if (taskById.region != null)
                    {
                        var regionInfo = first.datasOfRegions?.FirstOrDefault(r => r.region == taskById.region);

                        if (regionInfo != null)
                        {

                            regionInfo.onGoingTasks += 1;
                            regionInfo.finishedTasks -= 1;
                            if (taskById.statusIdentifier == "მოგებული")

                            {
                                regionInfo.win -= 1;
                            }
                            else
                            {
                                regionInfo.lose -= 1;
                            }
                            await _logger.WriteLogAsync("SUCCESS", $"{regionInfo.region}-ს ინფორმაცია რუკაში განახლდა წარმატებით", "recoverTask");
                        }
                        else
                        {
                            await _logger.WriteLogAsync("ERROR", $"regionInfo არის null, ამიტომ ვერ განახლდა რუკის მონაცემები", "recoverTask");

                        }
                    }
                    else
                    {
                        await _logger.WriteLogAsync("ERROR", $"request.FirstArgument.addNew არის null, შესაბამისად ვერ მივიღეთ რეგიონი რათა ამ რეგიონის მიმდინარე საქმეები გაზრდილიყო", "recoverTask");

                    }
                    await _georgianMapRepository.UpdateAsync(first.id, first);
                }
                else
                {
                    await _logger.WriteLogAsync("ERROR", $"first != null ან first.id != null გამოასწორე", "recoverTask");

                }

                taskById.statusIdentifier = "აღდგენილი";
                await _userRepository.UpdateAsync(taskById.lawyerId, lawyerUser);
                await _tasksRepository.UpdateAsync(overtaskRequest.taskId, taskById);

                await _logger.WriteLogAsync("SUCCESS", $"Task {taskId} წარმატებით აღდგა იუზერის {userId} მიერ", "recoverTask");

                return Ok("მოთხოვნა წარმატებით დამუშავდა");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"დავალების აღდგენის დროს მოხდა Exception: {ex.Message}", "recoverTask");
                return StatusCode(500, $"შიდა სერვერის პრობლემა: {ex.Message}");
            }
        }


        /// ახალი დავალების შექმნა
        [HttpPost("addNewTask")]
        public async Task<IActionResult> AddNewTask([FromBody] AddTaskRequest? request)
        {
            await _logger.WriteLogAsync("INFO", $"მოთხოვნა დაიწყო", "addNewTask");

            if (request?.FirstArgument == null)
            {
                await _logger.WriteLogAsync("ERROR", $"ახალი დავალების დამატების დროს მიღებული FirstArgument არის null", "addNewTask");
                return BadRequest($"ახალი დავალების დამატების დროს მიღებული FirstArgument არის null");
            }

            try
            {
                var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
                var georgiaTime = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgiaTimeZone);

                var task = request.FirstArgument;
                var userLevel = $"level{request.SecondArgument.level}";
                if (request.SecondArgument.id == null ) {
                     await _logger.WriteLogAsync("ERROR", $"ახალი დავალების დამატების დროს მიღებული SecondArgument.id არის null", "addNewTask");
                    return BadRequest("ახალი დავალების დამატების დროს მიღებული SecondArgument.id  არის null");
                } 
               
                var user = await GetValidUserAsync();

                if (user == null)
                {
                    return Unauthorized("მომხმარებლის იდენტიფიკაცია ვერ მოხერხდა");
                }

                var receiverUser = await _userRepository.GetByIdAsync(request.thirdArgument);

                if (user == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"ახალი დავალების დამატების დროს ვერ მოიძებნა ავტორი UserId: {request.SecondArgument.id}", "addNewTask");
                    return Unauthorized("ახალი დავალების დამატების დროს ვერ მოიძებნა დავალების დამმატებელი");
                }

                if (receiverUser == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"ახალი დავალების დამატების დროს ვერ მოიძებნა მიმღები UserId: {request.thirdArgument}", "addNewTask");
                    return BadRequest("დავალების მიმღების ინფორმაცია ვერ წამოვიდა ბაზიდან");
                }

                if (user.role != "Admin" && user.id != receiverUser.id)
                {
                    await _logger.WriteLogAsync("ERROR", $"არა ავტორიზირებული ქმედება: მომხმარებელი {user.id} სცადა სხვა მომხმარებლისთვის საქმის დამატება", "addNewTask");
                    return BadRequest("არა ავტორიზირებული ქმედება, მომხმარებელმა რომელიც არ არის ადმინი სცადა სხვა მომხმარებლისთვის საქმის დამატება");
                }

                if(receiverUser.id == null) {
                    await _logger.WriteLogAsync("ERROR", $"დავალების მიმღების id არის null", "addNewTask");

                    return BadRequest("მიმღები მომხმარებლის Id არის null ხარვეზია");
                }

                if(task.addNew == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"მიღებული პარამეტრები, კერძოდ Task.addNew არის null", "addNewTask");

                    return BadRequest("მიღებული პარამეტრები, კერძოდ Task.addNew არის null");
                }
               

                Console.WriteLine($"{task.addNew.region}");
                var wholeData = new Tasks
                {
                    workingCode = task.addNew.workingCode,
                    convicted = task.addNew.convicted,
                    lawyer = task.addNew.lawyer,
                    registerDate = georgiaTime.ToString("yyyy-MM-dd"),
                    region = task.addNew.region,
                    status = true,
                    taskAttachedData = [],
                    lawyerId = request.thirdArgument,
                    statusIdentifier = "მიმდინარე",
                    timeSpan = DateTime.UtcNow,
                    dataLogs = new List<Tasks.TaskLogEntry>
            {
                new Tasks.TaskLogEntry
                {
                    level = user.level,
                    timestamp = georgiaTime.ToString("yyyy-MM-dd HH:mm:ss"),
                    addedByName = user.fullname,
                    addedById = user.id,
                    description = "საქმის დამატება ბაზაში",
                    receiverName = user.fullname,
                    receiverId = user.id,
                    comment = "საქმე დამატებულია",
                    imgUrl = user.imgUrl
                }
            }
                };



                if (string.IsNullOrWhiteSpace(wholeData.region))
                {
                    return BadRequest("საქმის რეგიონი აუცილებელია");
                }

                await _taskCreationService.CreateTaskWithTransactionAsync(
                    wholeData,
                    receiverUser.id,
                    wholeData.region
                );



                await _logger.WriteLogAsync("SUCCESS", $"ახალი Task წარმატებით დაემატა UserId: {user.id} → ReceiverId: {receiverUser.id}", "addNewTask");

                return Ok("დავალება წარმატებით დაემატა ბაზაზე");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"ახალი დავალების დამატების დროს მოხდა Exception: {ex.Message}", "addNewTask");
                return StatusCode(500, $"შიდა სერვერის პრობლემა: {ex.Message}");
            }
        }

        [HttpGet("getDataLogs")]
        public async Task<IActionResult> GetDataLogs(
    [FromQuery] string id)
        {
            await _logger.WriteLogAsync(
                "INFO",
                "მოთხოვნა დაიწყო",
                "getDataLogs"
            );

            if (string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "მიღებული id არის null ან ცარიელი",
                    "getDataLogs"
                );

                return BadRequest("id არ არის ვალიდური");
            }

            try
            {
                var result = await _tasksRepository.GetTaskLogsAsync(id);

                if (!result.Found)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Task ვერ მოიძებნა ID: {id}",
                        "getDataLogs"
                    );

                    return NotFound("საქმე ვერ მოიძებნა");
                }

                await _logger.WriteLogAsync(
                    "SUCCESS",
                    $"Task {id}-ის dataLogs წარმატებით დაბრუნდა",
                    "getDataLogs"
                );

                return Ok(result.Data);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    $"Exception: {ex.Message}",
                    "getDataLogs"
                );

                return StatusCode(500, "სერვერის პრობლემა");
            }
        }


        [RequestSizeLimit(2L * 1024 * 1024 * 1024)]  // 2 GB
        [HttpPost("upload")]
        public async Task<IActionResult> UploadFile([FromForm] IFormFile file, [FromForm] string id)
        {
            await _logger.WriteLogAsync("INFO", "ფაილის ატვირთვის მოთხოვნა დაიწყო", "upload");

            if (file == null || file.Length == 0 || string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync("ERROR", "არასწორი Request: file ან id ცარიელია", "upload");
                return BadRequest("ფაილი ან ID არასწორია.");
            }

            // დამატებითი უსაფრთხოების შემოწმება
            if (file.Length > 2L * 1024 * 1024 * 1024)
                return BadRequest("ფაილი ძალიან დიდია (მაქს. 2 GB).");

            var currentTask = await _tasksRepository.GetByIdAsync(id);
            if (currentTask == null)
            {
                await _logger.WriteLogAsync("ERROR", $"Task ვერ მოიძებნა. ID: {id}", "upload");
                return BadRequest("საქმე ვერ მოიძებნა.");
            }

            // ფაილის ტიპის განსაზღვრა
            string subFolder = file.ContentType.StartsWith("image") ? "image" :
                               file.ContentType.StartsWith("video") ? "video" :
                               file.ContentType.Contains("word") ? "word" :
                               file.ContentType == "application/pdf" ? "pdf" : "others";

            var targetFolder = _fileService.GetTargetFolder(subFolder);
            var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(file.FileName).ToLower()}";
            var filePath = Path.Combine(targetFolder, uniqueFileName);

            try
            {
                // უკეთესი გზა დიდი ფაილებისთვის
                await using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write,
                                                        FileShare.None, bufferSize: 128 * 1024,
                                                        useAsync: true);

                await file.CopyToAsync(stream);
                await stream.FlushAsync();
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"ფაილის შენახვის შეცდომა: {ex.Message}", "upload");
                return StatusCode(500, "ფაილის შენახვისას შეცდომა მოხდა.");
            }

            // ზომის გამოთვლა
            string size = file.Length switch
            {
                >= 1024 * 1024 * 1024 => $"{Math.Round(file.Length / (1024.0 * 1024 * 1024), 2)} GB",
                >= 1024 * 1024 => $"{Math.Round(file.Length / (1024.0 * 1024), 2)} MB",
                _ => $"{Math.Round(file.Length / 1024.0, 2)} KB"
            };

            var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
            var georgiaTime = TimeZoneInfo.ConvertTime(DateTime.Now, georgiaTimeZone);
            var georgiaDateString = georgiaTime.ToString("dd MMMM yyyy", new CultureInfo("ka-GE"));

            var attachmentData = new TaskAttachedData
            {
                timeSpan = DateTime.UtcNow,
                type = subFolder == "video" ? "ვიდეო" : subFolder == "image" ? "სურათი" : "დოკუმენტი",
                url = Path.Combine(subFolder, uniqueFileName).Replace("\\", "/"),
                name = file.FileName,
                identifyType = subFolder,
                size = size,
                date = georgiaDateString,
                iconColor = subFolder == "video" ? "bg-purple-100 text-purple-600" :
                            subFolder == "image" ? "bg-teal-100 text-teal-600" : "bg-yellow-100 text-yellow-600"
            };

            currentTask.taskAttachedData ??= new List<TaskAttachedData>();
            currentTask.taskAttachedData.Add(attachmentData);

            // User Info
            var userId = await getUserIdViaSessionToken();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized("მომხმარებლის იდენტიფიკაცია ვერ მოხერხდა.");

            var userInfo = await _userRepository.GetByIdAsync(userId);
            if (userInfo == null)
                return Unauthorized("მომხმარებელი ვერ მოიძებნა.");

            // Logs
            currentTask.dataLogs ??= new List<Tasks.TaskLogEntry>();
            currentTask.dataLogs.Add(new Tasks.TaskLogEntry
            {
                level = userInfo.level,
                timestamp = georgiaTime.ToString("M/d/yyyy, h:mm:ss tt"),
                addedByName = userInfo.fullname,
                addedById = userInfo.id,
                description = "დოკუმენტის ან ფოტო/ვიდეო-ს ატვირთვა",
                receiverName = "",
                receiverId = "",
                comment = $"{userInfo.fullname}-მა ატვირთა {file.FileName}",
                imgUrl = userInfo.imgUrl
            });

            await _tasksRepository.UpdateAsync(id, currentTask);

            await _logger.WriteLogAsync("SUCCESS", $"Task {id}-ში წარმატებით აიტვირთა ფაილი: {file.FileName} | User: {userId}", "upload");

            return Ok(new
            {
                message = "ფაილი წარმატებით აიტვირთა",
                filePath = filePath,
                attachments = currentTask.taskAttachedData
            });
        }


        /// ფაილის ჩამოტვირთვა შენახული URL-ის მიხედვით
        /// 
        [HttpGet("download")]
        public async Task<IActionResult> DownloadFile([FromQuery] string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return BadRequest("URL პარამეტრი აუცილებელია.");

            var filePath = _fileService.GetFullFilePath(url);

            if (!System.IO.File.Exists(filePath))
                return NotFound("ფაილი ვერ მოიძებნა.");

            var fileName = Path.GetFileName(url);
            var contentType = _fileService.GetContentType(filePath);

            try
            {
                var fileStream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 128 * 1024,                    // 128 KB
                    options: FileOptions.Asynchronous | FileOptions.SequentialScan);

                // სწორი გამოყენება File() helper-ის
                var result = File(
                    fileStream,           // stream
                    contentType,          // MIME ტიპი
                    fileName,             // ჩამოტვირთვის სახელი
                    enableRangeProcessing: true);   // ★ მნიშვნელოვანი

                // დამატებითი headers
                Response.Headers["Accept-Ranges"] = "bytes";
                Response.Headers["X-Content-Type-Options"] = "nosniff";

                return result;
            }
            catch (IOException ex) when (ex.Message.Contains("used by another process"))
            {
                await _logger.WriteLogAsync("Error", "ფაილი დაკავებულია: {FilePath}", filePath);
                return StatusCode(503, "ფაილი დროებით დაკავებულია. სცადეთ მოგვიანებით.");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("Error", "შეცდომა ფაილის გაგზავნისას: {FilePath}", filePath);
                return StatusCode(500, "შიდა სერვერის შეცდომა ფაილის გადმოწერისას.");
            }
        }



        /// კონკრეტული დოკუმენტის წაშლა დავალებიდან (ჯერ სერვერიდან, შემდეგ ბაზიდან)
        [HttpDelete("removeDocumentFromTask")]
        public async Task<IActionResult> RemoveSpecificDocumentFromTasks([FromQuery] string taskId, [FromQuery] int number, [FromQuery] string fileName)
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "removeDocumentFromTask");

            if (string.IsNullOrEmpty(taskId))
            {
                await _logger.WriteLogAsync("ERROR", $"დოკუმენტის წაშლის დროს მიღებული taskId არის null ან ცარიელი", "removeDocumentFromTask");
                return BadRequest("დოკუმენტის წაშლის დროს მიღებული taskId არის null ან ცარიელი.");
            }

            var task = await _tasksRepository.GetByIdAsync(taskId);
            if (task == null)
            {
                await _logger.WriteLogAsync("ERROR", $"დოკუმენტის წაშლის დროს ვერ მოიძებნა Task ID: {taskId}", "removeDocumentFromTask");
                return NotFound("დოკუმენტის წაშლის დროს ვერ მოიძებნა Task ID");
            }

            if (task.taskAttachedData == null || task.taskAttachedData.Count == 0)
            {
                await _logger.WriteLogAsync("ERROR", $"Task {taskId}-ს არ აქვს attachment-ს", "removeDocumentFromTask");
                return BadRequest($"Task {taskId}-ს არ აქვს attachment-ს.");
            }

            if (number < 0 || number >= task.taskAttachedData.Count)
            {
                await _logger.WriteLogAsync("ERROR", $"Task {taskId}-ში წაშლის დროს index {number} არასწორია", "removeDocumentFromTask");
                return BadRequest($"Task {taskId}-ში წაშლის დროს index {number} არასწორია");
            }

            var attachmentToDelete = task.taskAttachedData[number];
            if (string.IsNullOrEmpty(attachmentToDelete.url))
            {
                await _logger.WriteLogAsync("ERROR", $"Task {taskId}-ში attachment URL ცარიელია", "removeDocumentFromTask");
                return BadRequest($"Task {taskId}-ში attachment URL ცარიელია");
            }

            bool fileDeleted = _fileService.DeleteFile(attachmentToDelete.url);
            task.taskAttachedData.RemoveAt(number);

            var userId = await getUserIdViaSessionToken();
            if (string.IsNullOrEmpty(userId))
            {
                await _logger.WriteLogAsync("ERROR", $"დოკუმენტის წაშლის დროს ვერ მოიძებნა UserId სესიის ტოკენიდან", "removeDocumentFromTask");
                return Unauthorized($"დოკუმენტის წაშლის დროს ვერ მოიძებნა UserId სესიის ტოკენიდან");
            }

            var userInfo = await _userRepository.GetByIdAsync(userId);
            if (userInfo == null)
            {
                await _logger.WriteLogAsync("ERROR", $"დოკუმენტის წაშლის დროს ვერ მოიძებნა UserInfo UserId: {userId}", "removeDocumentFromTask");
                return Unauthorized($"დოკუმენტის წაშლის დროს ვერ მოიძებნა UserInfo UserId: {userId}");
            }

            var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
            var georgiaTime = TimeZoneInfo.ConvertTime(DateTime.Now, georgiaTimeZone);

            task.dataLogs ??= new List<Tasks.TaskLogEntry>();
            task.dataLogs.Add(new Tasks.TaskLogEntry
            {
                level = userInfo.level,
                timestamp = georgiaTime.ToString("M/d/yyyy, h:mm:ss tt"),
                addedByName = userInfo.fullname,
                addedById = userInfo.id,
                description = "დოკუმენტის ან ფოტო/ვიდეო-ს წაშლა",
                receiverName = "",
                receiverId = "",
                comment = $"{userInfo.fullname}-მა წაშალა {attachmentToDelete.name}",
                imgUrl = userInfo.imgUrl
            });

            await _tasksRepository.UpdateAsync(taskId, task);

            await _logger.WriteLogAsync("SUCCESS", $"Task {taskId}-დან attachment {attachmentToDelete.name} წარმატებით წაიშალა UserId: {userId}-ის მიერ", "removeDocumentFromTask");

            return Ok(new
            {
                message = "Document removed successfully",
                fileDeletedSuccessfully = fileDeleted,
                remainingAttachments = task.taskAttachedData
            });
        }


        [HttpGet("getTaskDocuments")]
        public async Task<IActionResult> GetTaskDocuments(
     [FromQuery] string id)
        {
            await _logger.WriteLogAsync(
                "INFO",
                "მოთხოვნა დაიწყო",
                "getTaskDocuments"
            );

            if (string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "მიღებული id არის null ან ცარიელი",
                    "getTaskDocuments"
                );

                return BadRequest("id არ არის ვალიდური");
            }

            try
            {
                var result =
                    await _tasksRepository.GetTaskAttachmentsAsync(id);

                if (!result.Found)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Task ვერ მოიძებნა ID: {id}",
                        "getTaskDocuments"
                    );

                    return NotFound("საქმე ვერ მოიძებნა");
                }

                await _logger.WriteLogAsync(
                    "SUCCESS",
                    $"Task {id}-ის attachments წარმატებით დაბრუნდა",
                    "getTaskDocuments"
                );

                return Ok(new
                {
                    message = "დოკუმენტები და ფოტო/ვიდეო მასალა ჩაიტვირთა წარმატებით",
                    attachments = result.Data
                });
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    $"Exception: {ex.Message}",
                    "getTaskDocuments"
                );

                return StatusCode(500, "სერვერის პრობლემა");
            }
        }


        /// შიდა მეთოდი - აბრუნებს დავალებებს სტატუსის მიხედვით (გამოიყენება ზემოთ არსებული Get მეთოდებში)
        private async Task<IActionResult> GetFilteredTasksAsync(bool status, int skip, int take)
        {
            var statusApiName = status == false ? "finished" : "onGoing";
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", statusApiName);

            var user = await GetValidUserAsync();
            var statusInString = status == false ? "დამთავრებული საქმეების რეესტრში" : "მიმდინარე საქმეებში";

            if (user == null)
            {
                await _logger.WriteLogAsync("ERROR", $"{statusInString} საქმეები ვერ წამოიღო იუზერების ვალიდურობის პრობლემა", $"{statusApiName}-");
                return Unauthorized($"{statusInString} საქმეები ვერ წამოიღო იუზერების ვალიდურობის პრობლემა");
            }

            var filterBuilder = Builders<Tasks>.Filter;
            var filters = new List<FilterDefinition<Tasks>>
    {
        filterBuilder.Eq("status", status)
    };

            var combinedFilter = filterBuilder.And(filters);

            try
            {
                var tasks = await _tasksRepository.GetPagedTasksAsync(combinedFilter, skip, take);

                if (tasks == null || !tasks.Any())
                {
                    await _logger.WriteLogAsync("INFO", $"{statusInString} ჩანაწერები ვერ მოიძებნა", statusApiName);
                    return Ok(new List<object>()); // ცარიელი ლისტი დავაბრუნოთ
                }

                var results = tasks.Select(t => new
                {
                    t.id,
                    t.workingCode,
                    t.convicted,
                    t.lawyer,
                    t.registerDate,
                    t.dataLogs,
                    t.statusIdentifier,
                    t.lawyerId,
                    t.region
                });

                await _logger.WriteLogAsync("SUCCESS", $"{statusInString} მონაცემები წარმატებით წამოვიდა და ჩაიტვირთა", statusApiName);
                return Ok(results);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"{statusInString} მონაცემების წამოღება ჩავარდა: {ex.Message}", statusApiName);
                return StatusCode(500, $"{statusInString} მონაცემების წამოღება ვერ მოხერხდა");
            }
        }




        public async Task<string?> getUserIdViaSessionToken()
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "getUserIdViaSessionToken");

            var sessionToken = Request.Cookies["session-token"];

            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", "სესიის ტოკენი ვერ მოიძებნა Cookie-დან", "getUserIdViaSessionToken");
                return null;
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

                    return null;
                }

                if (!session.IsActive)
                {
                    return null;
                }
                var userId = session.UserId;

                if (string.IsNullOrEmpty(userId))
                {
                    await _logger.WriteLogAsync("ERROR", "Redis-ში ვერ მოიძებნა UserId მოცემული sessionToken-ით", "getUserIdViaSessionToken");
                    return null;
                }

                await _logger.WriteLogAsync("SUCCESS", $"UserId {userId} წარმატებით მოიძებნა sessionToken-ით", "getUserIdViaSessionToken");
                return userId;
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"getUserIdViaSessionToken Exception: {ex.Message}", "getUserIdViaSessionToken");
                return null;
            }
        }


        /// აბრუნებს ავტორიზებული მომხმარებლის სრულ ინფორმაციას
        public async Task<Users?> GetValidUserAsync()
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "GetValidUserAsync");

            var sessionToken = Request.Cookies["session-token"];

            if (string.IsNullOrEmpty(sessionToken))
            {
                await _logger.WriteLogAsync("ERROR", "Cookies-ში sessionToken ვერ მოიძებნა", "GetValidUserAsync");
                return null;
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

                    return null;
                }

                if (!session.IsActive)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Session არ არის აქტიური UserId: {session.UserId}",
                        "GetValidUserAsync");

                    return null;
                }
                var userId = session.UserId;

                if (string.IsNullOrEmpty(userId))
                {
                    await _logger.WriteLogAsync("ERROR", "Redis-ში ვერ მოიძებნა UserId sessionToken-ით", "GetValidUserAsync");
                    return null;
                }

                var user = await _userRepository.GetByIdAsync(userId);
                if (user == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"UserId {userId} ვერ მოიძებნა მონაცემთა ბაზაში", "GetValidUserAsync");
                    return null;
                }

                await _logger.WriteLogAsync("SUCCESS", $"UserId {userId} წარმატებით მოიძებნა და დაბრუნდა სრული ინფორმაცია", "GetValidUserAsync");
                return user;
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"GetValidUserAsync Exception: {ex.Message}", "GetValidUserAsync");
                return null;
            }
        }


        public static class TokenHelper
        {
            public static string HashedThings(string sessionToken)
            {
                if (string.IsNullOrEmpty(sessionToken))
                    throw new ArgumentNullException(nameof(sessionToken));

                using var sha = SHA256.Create();
                var hashBytes = sha.ComputeHash(Encoding.UTF8.GetBytes(sessionToken));
                return Convert.ToBase64String(hashBytes);
            }
        }
    }
}



/// SignalR-ის საშუალებით აგზავნის განახლების შეტყობინებას მითითებულ მომხმარებელთან
//public async Task SendData(string userId)
//{
//    if (string.IsNullOrEmpty(userId)) return;

//    var connectionId = NotificationHub.GetConnectionId(userId);
//    if (!string.IsNullOrEmpty(connectionId))
//    {
//        string uniqueId = Guid.NewGuid().ToString();
//        await _hubContext.Clients.Client(connectionId).SendAsync("ReceiveData", $"Update database - {uniqueId}");
//    }
//}

/// აბრუნებს მომხმარებლის ID-ს სესიის ტოკენიდან (Redis-იდან)