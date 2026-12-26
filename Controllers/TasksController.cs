using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Models;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.Services.TasksServices;
using ASP.MongoDb.API.SignalIR;
using DocumentFormat.OpenXml.Office2016.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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

    public class UpdateAttachmentsDto
    {
        public List<string> attachmentUsers { get; set; }
        public string url { get; set; }
        public string fileId { get; set; }
    }


    [Route("api/[controller]")]
    [ApiController]
    public class TasksController : ControllerBase
    {
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IUserRepository _userRepository;
        private readonly ITasksRepository _tasksRepository;
        private readonly TaskTransactionsService _taskTransactionsService;
        private readonly RedisExample _redisExample;
        private readonly IFileService _fileService;
        private readonly FileLogger _logger;


       
        public TasksController(
            ITasksRepository tasksRepository,
            TaskTransactionsService taskTransactionsService,
            IUserRepository userRepository,
            IHubContext<NotificationHub> hubContext,
            RedisExample redisExample,
            IFileService fileService,
            IConfiguration configuration
            )
        {
            _hubContext = hubContext ?? throw new ArgumentNullException(nameof(hubContext));
            _taskTransactionsService = taskTransactionsService ?? throw new ArgumentNullException(nameof(taskTransactionsService));
            _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
            _tasksRepository = tasksRepository ?? throw new ArgumentNullException(nameof(tasksRepository));
            _redisExample = redisExample ?? throw new ArgumentNullException(nameof(redisExample));
            _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
            _logger = new FileLogger(configuration, "TasksAPI") ?? throw new ArgumentNullException(nameof(configuration));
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
        [ValidateAntiForgeryToken]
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


        public class GetLawyersNameIdDto {
            public string url { get; set; }
            public string fileId { get; set; }
        }


        [HttpGet("getLawyersNameId")]
        public async Task<IActionResult> GetLawyersNameId([FromQuery] GetLawyersNameIdDto response)
        {
            await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getLawyers");

            var userId = await getUserIdViaSessionToken();

            if(userId == null)
            {
                return Unauthorized("authorization პრობლემა, მიმდინარეობს გადმისამართება");
            }

            var check = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(response.fileId, userId);

            var users = await _userRepository.GetAllAsync();
            if (users == null)
            {
                await _logger.WriteLogAsync("ERROR", " მოთხოვნის დროს მომხმარებლები ვერ მოიძებნა Mongo-დან", "getLawyers");
                return BadRequest("users getting problem from mongo");
            }

            var attachedUsers = await _tasksRepository.GetTaskAttachedUsers(response.fileId, response.url);

            if (attachedUsers == null)
            {
                return BadRequest("ვერ მოხდა დაკავშირებული მომხმარებლების წამოღება");
            }


            var result = users
    .Where(u => u.id != userId)
    .Select(u => new { userId = u.id, userName = u.fullname });

            var MainResult = new
            {
                lawyers = result,
                selected = attachedUsers
            };
            await _logger.WriteLogAsync("INFO", $" წარმატებით დაბრუნდა {result.Count()} ჩანაწერი", "getLawyers");
            return Ok(MainResult);
        }

        [HttpPut("updateAttachments")]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> UpdateAttachments(
    [FromBody] UpdateAttachmentsDto dto)
        {

            var userId = await getUserIdViaSessionToken();

            if(userId == null)
            {

                return BadRequest("userId ვერ მოიძებნა");
            }
            var task = await _tasksRepository.GetByIdAsync(dto.fileId);

            if(task == null || task.id == null)
            {
                return BadRequest("დავალება ბაზაში ვერ მოიძებნა");
            } 
            var check = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(task.id,  userId);

            Console.WriteLine($"url, {dto.url}");
            Console.WriteLine($"attachedUsers, {dto.attachmentUsers}");
            Console.WriteLine($"taskId, {dto.fileId}");

            if (!check)
            {
                return BadRequest("თქვენ არ გაქვთ უფლება");
            }

            var updateTaskAttachments = await _tasksRepository.UpdateTaskAttachments(task.id, dto.url, dto.attachmentUsers);

            if(!updateTaskAttachments)
            {
                return BadRequest("მონაცემთა ბაზაში  მომხმარებლების დაკავშირება ვერ მოხერხდა");
            }

            return Ok("ყველაფერი განახლდა წარმატებით");




        }

        /// საქმის დასრულება 
        [HttpPut("endTask")]
        [ValidateAntiForgeryToken]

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

                var check = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(taskId, userId);

                if(!check)
                {
                    return BadRequest("მომხმარებელს არ აქვს მოცემული საქმის დასრულების უფლება");
                }

                var lawyerUser = await _userRepository.GetByIdAsync(taskById.lawyerId);
                if(lawyerUser == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"მომხმარებელი ვერ მოიძებნა ბაზაზე", "endTask");
                    return BadRequest("მონაცემთა ბაზაში ვერ მოიძებნა მომხმარებელი");
                }


                if (overtaskRequest.result == "მოვიგეთ")
                {
                    lawyerUser.rating = CalculateRating(
                        (lawyerUser.winTasks ?? 0) + 1,
                        lawyerUser.loseTasks ?? 0
                    );
                }
                else if (overtaskRequest.result == "წავაგეთ")
                {
                    lawyerUser.rating = CalculateRating(
                        lawyerUser.winTasks ?? 0,
                        (lawyerUser.loseTasks ?? 0) + 1
                    );
                }

                if (string.IsNullOrWhiteSpace(taskById.region))
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Task {taskId}-ს რეგიონი არ აქვს მითითებული",
                        "endTask"
                    );

                    return BadRequest("საქმის რეგიონი მითითებული არ არის");
                }

                await _taskTransactionsService.EndTaskWithTransactionAsync(
                    taskById,
                    lawyerUser,
                    overtaskRequest.result,
                    taskById.region
                );

                await _logger.WriteLogAsync("SUCCESS", $"Task {taskId} წარმატებით დასრულდა იუზერის {userId} მიერ", "endTask");


                return Ok("დავალება წარმატებით გადავიდა დასრულებული საქმეების რეესტრში");
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync("ERROR", $"დავალების დასრულების დროს მოხდა Exception: {ex.Message}", "endTask");
                return StatusCode(500, $"სერვერის პრობლემა: {ex.Message}");
            }
        }
                //taskById.statusIdentifier = overtaskRequest.result == "მოვიგეთ" ? "მოგებული" : overtaskRequest.result == "წავაგეთ" ? "წაგებული" : overtaskRequest.result;

        /// საქმის აღდგენა
        [HttpPut("recoverTask")]
        [ValidateAntiForgeryToken]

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

                var check = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(taskId, userId);

                if (!check)
                {
                    return BadRequest("მომხმარებელს არ აქვს მოცემული საქმის აღდგენის უფლება");
                }



                var lawyerUser = await _userRepository.GetByIdAsync(taskById.lawyerId);
                if(lawyerUser == null)
                {
                    await _logger.WriteLogAsync("ERROR", $"მომხმარებელი ვერ მოიძებნა ბაზაში", "recoverTask");
                    return BadRequest("მონაცემთა ბაზაში ვერ მოიძებნა მომხმარებელი");
                }



                if (string.IsNullOrWhiteSpace(taskById.region))
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Task {taskId}-ს რეგიონი არ აქვს მითითებული",
                        "recoverTask"
                    );

                    return BadRequest("საქმის რეგიონი მითითებული არ არის");
                }



                if (taskById.statusIdentifier == "მოგებული")
                {
                    lawyerUser.rating = CalculateRating(
                        Math.Max(0, (lawyerUser.winTasks ?? 0) - 1),
                        lawyerUser.loseTasks ?? 0
                    );
                }
                else if (taskById.statusIdentifier == "წაგებული")
                {
                    lawyerUser.rating = CalculateRating(
                        lawyerUser.winTasks ?? 0,
                        Math.Max(0, (lawyerUser.loseTasks ?? 0) - 1)
                    );
                }




                await _taskTransactionsService.RecoverTaskWithTransactionAsync(taskById, lawyerUser, taskById.region);
             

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
        [ValidateAntiForgeryToken]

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
                var georgiaTime = GetGeorgiaTime();

                var task = request.FirstArgument;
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
                    receiverId = receiverUser.id,
                    comment = "საქმე დამატებულია",
                    imgUrl = user.imgUrl
                }
            }
                };



                if (string.IsNullOrWhiteSpace(wholeData.region))
                {
                    return BadRequest("საქმის რეგიონი აუცილებელია");
                }

                await _taskTransactionsService.CreateTaskWithTransactionAsync(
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

        [EnableRateLimiting("FileUploadLimit")]
        [RequestSizeLimit(2L * 1024 * 1024 * 1024)]
        [HttpPost("upload")]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> UploadFile(
    [FromForm] IFormFile file,
    [FromForm] string id)
        {
            await _logger.WriteLogAsync(
                "INFO",
                "ფაილის ატვირთვის მოთხოვნა დაიწყო",
                "upload"
            );

            // 1. მომხმარებლის შემოწმება
            var userId = await getUserIdViaSessionToken();

            if (string.IsNullOrEmpty(userId))
                return Unauthorized("მომხმარებლის იდენტიფიკაცია ვერ მოხერხდა.");

            var userInfo = await _userRepository.GetByIdAsync(userId);

            if (userInfo == null)
                return Unauthorized("მომხმარებელი ვერ მოიძებნა.");

            // 2. ფაილის ვალიდაცია
            if (file == null || file.Length == 0 || string.IsNullOrEmpty(id))
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    "არასწორი Request: file ან id ცარიელია",
                    "upload"
                );

                return BadRequest("ფაილი ან ID არასწორია.");
            }

            if (file.Length > 2L * 1024 * 1024 * 1024)
                return BadRequest("ფაილი ძალიან დიდია (მაქს. 2 GB).");

            // 3. საქმის მოძებნა
            var currentTask = await _tasksRepository.GetByIdAsync(id);

            if (currentTask == null || currentTask.id == null)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    $"Task ვერ მოიძებნა. ID: {id}",
                    "upload"
                );

                return BadRequest("საქმე ვერ მოიძებნა.");
            }




            var update = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(currentTask.id, userId);

            if(!update)
            {
                return BadRequest("მონაცემთა ბაზაში საქმის დოკუმენტის ატვირთვა ვერ მოხერხდა");
            }

                // 4. ფაილის ტიპის განსაზღვრა
                string subFolder =
                file.ContentType.StartsWith("image") ? "image" :
                file.ContentType.StartsWith("video") ? "video" :
                file.ContentType.Contains("word") ? "word" :
                file.ContentType == "application/pdf" ? "pdf" :
                "others";

            var targetFolder = _fileService.GetTargetFolder(subFolder);

            var uniqueFileName =
                $"{Guid.NewGuid()}{Path.GetExtension(file.FileName).ToLower()}";

            var filePath = Path.Combine(targetFolder, uniqueFileName);

            // 5. ფაილის შენახვა
            try
            {
                await using (var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 128 * 1024,
                    useAsync: true))
                {
                    await file.CopyToAsync(stream);
                    await stream.FlushAsync();
                }
            }
            catch (Exception ex)
            {
                // PARTIAL UPLOAD CLEANUP
                try
                {
                    if (System.IO.File.Exists(filePath))
                    {
                        System.IO.File.Delete(filePath);
                    }

                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"ფაილის ატვირთვა შეწყდა. ნაწილობრივი ფაილი წაიშალა: {filePath}. შეცდომა: {ex.Message}",
                        "upload"
                    );
                }
                catch (Exception cleanupEx)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"Partial Upload Cleanup ვერ შესრულდა. ფაილი: {filePath}. შეცდომა: {cleanupEx.Message}",
                        "upload"
                    );
                }

                return StatusCode(
                    500,
                    "ფაილის ატვირთვა ვერ მოხერხდა"
                );
            }

            // 6. ფაილის ზომის გამოთვლა
            string size = file.Length switch
            {
                >= 1024 * 1024 * 1024 =>
                    $"{Math.Round(file.Length / (1024.0 * 1024 * 1024), 2)} GB",

                >= 1024 * 1024 =>
                    $"{Math.Round(file.Length / (1024.0 * 1024), 2)} MB",

                _ =>
                    $"{Math.Round(file.Length / 1024.0, 2)} KB"
            };

            // 7. საქართველოს დრო
            var georgiaTime = GetGeorgiaTime();

            var georgiaDateString = georgiaTime.ToString(
                "dd MMMM yyyy",
                CultureInfo.GetCultureInfo("ka-GE")
            );

            // 8. Attachment
            var attachmentData = new TaskAttachedData
            {
                attachedUsers = [],
                timeSpan = DateTime.UtcNow,

                type = subFolder == "video" ? "ვიდეო" :
                       subFolder == "image" ? "სურათი" :
                       "დოკუმენტი",

                url = Path.Combine(subFolder, uniqueFileName)
                    .Replace("\\", "/"),

                name = file.FileName,
                identifyType = subFolder,
                size = size,
                date = georgiaDateString,

                iconColor = subFolder == "video"
                    ? "bg-purple-100 text-purple-600"
                    : subFolder == "image"
                        ? "bg-teal-100 text-teal-600"
                        : "bg-yellow-100 text-yellow-600"
            };

            currentTask.taskAttachedData ??= new List<TaskAttachedData>();

            currentTask.taskAttachedData.Add(attachmentData);

            // 9. Logs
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

            // 10. MongoDB Update + Rollback
            try
            {
                await _tasksRepository.UpdateAsync(id, currentTask);
            }
            catch (Exception ex)
            {
                await _logger.WriteLogAsync(
                    "ERROR",
                    $"MongoDB Update შეცდომა: {ex.Message}",
                    "upload"
                );

                // შევამოწმოთ, რეალურად შეინახა თუ არა MongoDB-მ Attachment
                bool attachmentSaved = false;
                bool verificationSucceeded = false;

                try
                {
                    var updatedTask = await _tasksRepository.GetByIdAsync(id);

                    if (updatedTask != null)
                    {
                        verificationSucceeded = true;

                        attachmentSaved =
                            updatedTask.taskAttachedData?.Any(
                                a => a.url == attachmentData.url
                            ) == true;
                    }
                }
                catch (Exception verificationEx)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"MongoDB Verification ვერ შესრულდა: {verificationEx.Message}",
                        "upload"
                    );
                }

                // ფაილს ვშლით მხოლოდ მაშინ,
                // როცა დადასტურდა, რომ Attachment MongoDB-ში არ არის
                if (verificationSucceeded && !attachmentSaved)
                {
                    try
                    {
                        if (System.IO.File.Exists(filePath))
                        {
                            System.IO.File.Delete(filePath);
                        }

                        await _logger.WriteLogAsync(
                            "ERROR",
                            $"Rollback შესრულდა. ფაილი წაიშალა: {filePath}",
                            "upload"
                        );
                    }
                    catch (Exception rollbackEx)
                    {
                        await _logger.WriteLogAsync(
                            "ERROR",
                            $"Rollback ვერ შესრულდა. ფაილი: {filePath}. შეცდომა: {rollbackEx.Message}",
                            "upload"
                        );
                    }
                }
                else if (!verificationSucceeded)
                {
                    await _logger.WriteLogAsync(
                        "ERROR",
                        $"MongoDB-ის მდგომარეობა ვერ გადამოწმდა. ფაილი შენარჩუნებულია: {filePath}",
                        "upload"
                    );
                }

                return StatusCode(
                    500,
                    "ფაილის მონაცემების შენახვისას მოხდა შეცდომა"
                );
            }

            // 11. წარმატებული პასუხი
            await _logger.WriteLogAsync(
                "SUCCESS",
                $"Task {id}-ში წარმატებით აიტვირთა ფაილი: {file.FileName} | User: {userId}",
                "upload"
            );

            return Ok(new
            {
                message = "ფაილი წარმატებით აიტვირთა",
                filePath = filePath,
                attachments = currentTask.taskAttachedData
            });
        }


        /// ფაილის ჩამოტვირთვა შენახული URL-ის მიხედვით
        /// 
        [EnableRateLimiting("DodwnloadLimit")]
        [HttpGet("download")]
        public async Task<IActionResult> DownloadFile([FromQuery] string url, string taskId)
        {
            if (string.IsNullOrWhiteSpace(url))
                return BadRequest("URL პარამეტრი აუცილებელია.");

            // User Info
            var userId = await getUserIdViaSessionToken();
            if (string.IsNullOrEmpty(userId))
                return Unauthorized("მომხმარებლის იდენტიფიკაცია ვერ მოხერხდა.");

            var userInfo = await _userRepository.GetByIdAsync(userId);
            if (userInfo == null)
                return Unauthorized("მომხმარებელი ვერ მოიძებნა.");

            var checkTaskId = await _tasksRepository.CheckIfTaskConnectedToUser(taskId, userId, url);

            if(!checkTaskId)
            {
                return BadRequest("ამ ფაილის გადმოწერის უფლება შეზღუდულია");
            }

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
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> RemoveSpecificDocumentFromTasks([FromQuery] string taskId, [FromQuery] int number, [FromQuery] string fileName)
        {
            await _logger.WriteLogAsync("INFO", "მოთხოვნა დაიწყო", "removeDocumentFromTask");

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




            if (string.IsNullOrEmpty(taskId))
            {
                await _logger.WriteLogAsync("ERROR", $"დოკუმენტის წაშლის დროს მიღებული taskId არის null ან ცარიელი", "removeDocumentFromTask");
                return BadRequest("დოკუმენტის წაშლის დროს მიღებული taskId არის null ან ცარიელი.");
            }

            var task = await _tasksRepository.GetByIdAsync(taskId);



            var updated = await _tasksRepository.CheckIfTaskConnectedToUserAsCreator(taskId, userId);

            if(!updated)
            {
                return BadRequest("მონაცემთა ბაზაში დოკუმენტის წაშლა ვერ მოხდა");
            }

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

            


            var georgiaTime = GetGeorgiaTime();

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


        private static readonly TimeZoneInfo GeorgiaTimeZone =
    TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");

        private static DateTime GetGeorgiaTime()
        {
            return TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.UtcNow,
                GeorgiaTimeZone
            );
        }

        private static string CalculateRating(int wins, int losses)
        {
            double rating = 5.0 + (wins - losses) * 0.02;

            rating = Math.Clamp(rating, 0.0, 5.0);

            return rating.ToString(
                "F2",
                CultureInfo.InvariantCulture
            );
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