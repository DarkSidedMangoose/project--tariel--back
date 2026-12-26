using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using static ASP.MongoDb.API.Controllers.TasksController;

[Route("api/[controller]")]
[ApiController]
public class CalendarController : ControllerBase
{
    private readonly ICalendarRepository _calendarRepository;
    private readonly FileLogger _logger;
    private readonly RedisExample _redisExample;

    public CalendarController(ICalendarRepository calendarRepository, IConfiguration configuration, RedisExample redisExample)
    {
        _calendarRepository = calendarRepository;
        _logger = new FileLogger(configuration, "CalendarAPI");
        _redisExample = redisExample;
    }

    [HttpPost("addNew")]
    [ValidateAntiForgeryToken]

    public async Task<IActionResult> AddNewEvent([FromBody] CalendarEvent arg)
    {
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "addNew");

        var sessionToken = HttpContext.Request.Cookies["session-token"];
        if (string.IsNullOrEmpty(sessionToken))
        {
            return Unauthorized("ავტორიზაციის პრობლემა, გადამისამართება მთავარ გვერდზე.");
        }
        var hashedSessionToken = TokenHelper.HashedThings(sessionToken);
        var userId = await _redisExample.GetUserIdBySessionToken(hashedSessionToken);
        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized("ავტორიზაციის პრობლემა, გადამისამართება მთავარ გვერდზე.");
        }




        if (arg == null)
        {
            await _logger.WriteLogAsync("ERROR", " მომხმარებლის მიერ მიღებული მონაცემები არის null", "addNew");
            return BadRequest("მომხმარებლისგან სწორად ვერ მივიღეთ ინფორმაციები");
        }
        if (!arg.date.HasValue)
        {
            return BadRequest("ღონისძიების თარიღი აუცილებელია");
        }

        arg.date = DateTime.SpecifyKind(
            arg.date.Value.Date,
            DateTimeKind.Utc
        );
        arg.userWhoCreate = userId;
        await _calendarRepository.CreateAsync(arg);
        await _logger.WriteLogAsync("SUCCESS", $" ახალი ღონისძიება {arg.title} დაემატა წარმატებით  ", "addNew");
        return Ok("ახალი ღონისძიება დაემატა წარმატებით");
    }

    [HttpGet("getDate")]
    public async Task<IActionResult> GetDate(DateTime? inputDate = null)
    {
        await _logger.WriteLogAsync("INFO", $" მოთხოვნდა დაიწყო", "getDate");


        var utcDate = inputDate ?? DateTime.UtcNow;
        try
        {

            var a = await MethodToTakeDesireInfoForCalendar(utcDate);
            await _logger.WriteLogAsync("SUCCESS", $" getDate მოთხოვნა შესრულდა {utcDate}", "getDate");
            return a;
        }
        catch
        {
            await _logger.WriteLogAsync("ERROR", $" getDate მოთხოვნა ვერ შესრულდა ", "getDate");
            return BadRequest("მოხდა შეცდომა თარიღის მიღებისას");

        }
    }

    [HttpGet("getCalendarDaysMonthAndEvents")]
    public async Task<IActionResult> GetCurrentInfo([FromQuery] DateTime date)
    {
        await _logger.WriteLogAsync("INFO", $"  მოთხოვნა დაიწყო ", "getCalendarDaysMonthAndEvents");

        try
        {

        var a = await MethodToTakeDesireInfoForCalendar(date);
            await _logger.WriteLogAsync("SUCCESS", $" getCalendarDaysMonthAndEvents მოთხოვნა შესრულდა {date}", "getCalendarDaysMonthAndEvents");
            return a;
        }
        catch
        {
            await _logger.WriteLogAsync("ERROR", $" getCalendarDaysMonthAndEvents მოთხოვნა ვერ შესრულდა ", "getCalendarDaysMonthAndEvents");
            return BadRequest("მოხდა შეცდომა ღონისძიებების მიღებისას ");

        }
    }

    [HttpGet("getCurrentWeekEvents")]
    public async Task<IActionResult> GetAllEvent([FromQuery] DateTime date)
    {
        await _logger.WriteLogAsync(
            "INFO",
            "მოთხოვნა დაიწყო",
            "getCurrentWeekEvents"
        );

        try
        {
            // მხოლოდ თარიღის ნაწილი
            var startDate = DateTime.SpecifyKind(
                date.Date.AddDays(-3),
                DateTimeKind.Utc
            );

            // 7 დღის შემდეგი 00:00
            var endDate = startDate.AddDays(7);

            var events = await _calendarRepository.GetEventsInRangeAsync(
                startDate,
                endDate
            );

            await _logger.WriteLogAsync(
                "SUCCESS",
                $"getCurrentWeekEvents დაბრუნდა {events.Count} ჩანაწერი",
                "getCurrentWeekEvents"
            );

            return Ok(events);
        }
        catch (Exception ex)
        {
            await _logger.WriteLogAsync(
                "ERROR",
                $"getCurrentWeekEvents შეცდომა: {ex.Message}",
                "getCurrentWeekEvents"
            );

            return StatusCode(
                500,
                "ღონისძიებების მიღებისას მოხდა შეცდომა"
            );
        }
    }

    [HttpGet("getNextEvent")]
    public async Task<IActionResult> GetNextEvent([FromQuery] DateTime referenceDate)
    {
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getNextEvent");

        var utcReference = DateTime.SpecifyKind(
        referenceDate.Date,
        DateTimeKind.Utc
    );

        var nextEvent = await _calendarRepository.GetNextEventAsync(
            utcReference
        );

        if (nextEvent == null)
        {
            await _logger.WriteLogAsync("ERROR", " NextEvent ვერ მოიძებნა", "getNextEvent");
            return NotFound("არ მოიძებნა შემდეგი ღონისძიება.");
        }

        if (nextEvent?.date == null)
        {
            await _logger.WriteLogAsync("ERROR", " NextEvent-ს არ აქვს სწორი თარიღის ფორმულირება", "getNextEvent");
            return BadRequest("არასწორი ფორმატი დროის.");
        }

        try
        {
            var a = await MethodToTakeDesireInfoForCalendar(nextEvent.date.Value);
            await _logger.WriteLogAsync("SUCCESS", $" NextEvent წარმატებით მოიძებნა {nextEvent.title} და იმ კვირის ღონისძიებები წარმატებით ჩაიტვირთა", "getNextEvent");

            return a;

        }catch
        {
            await _logger.WriteLogAsync("ERROR", $" რაღაც პრობლემა ღონისძიებების წამოღებისას", "getNextEvent");

            return BadRequest("მოხდა შეცდომა კვირის ივენთების წამოღებისას");
        }
    }


    public class RemoveEventRequest { 
    
    public string eventId { get; set; }
    }

    [HttpPost("removeEvent")]
    [ValidateAntiForgeryToken]

    public async Task<IActionResult> RemoveEvent([FromBody] RemoveEventRequest eventId)
    {
        await _logger.WriteLogAsync("INFO", "RemoveAsync started", "removeEvent");

        try
        {
            var sessionToken = HttpContext.Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken))
            {
                return Unauthorized("სესიის ტოკენი ამოიწურა");
            }
            var hashedSessionToken = TokenHelper.HashedThings(sessionToken);
            var userId = await _redisExample.GetUserIdBySessionToken(hashedSessionToken);

            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized("რედისიდან userId-ს სწორად ამოღება ვერ მოხერხდა");
            }

            var checkIfUserHavePermissionToEdit = await _calendarRepository.DeleteCalendarEventAsync(eventId.eventId, userId);
            if (!checkIfUserHavePermissionToEdit)
            {
                return NotFound(" არ გაქვთ ღონისძიების წაშლის უფლება.");
            }
            await _logger.WriteLogAsync("SUCCESS", "Finished Succesfully", "removeEvent");

            


            return Ok("ღონისძიება წარმატებით წაიშალა");
        }
        catch {
            await _logger.WriteLogAsync("ERROR", "Event Doesnt Remove", "removeEvent");

           return BadRequest("ღონისძიების წაშლის დროს მოხდა შეცდომა");
        }
    }

    public class UpdateEventInterface { 
    public string taskId { get; set; }
        public CalendarEvent arg { get; set; }

    }


    [HttpPost("updateEvent")]
    [ValidateAntiForgeryToken]

    public async Task<IActionResult> UpdateEvent([FromBody] UpdateEventInterface eventProps)
    {
        await _logger.WriteLogAsync("INFO", "UpdateAsync started", "updateEvent");

        var sessionToken = HttpContext.Request.Cookies["session-token"];
        if (string.IsNullOrEmpty(sessionToken))
        {
            return Unauthorized("სესიის ტოკენი ამოიწურა");
        }
        var hashedSessionToken = TokenHelper.HashedThings(sessionToken);
        var userId = await _redisExample.GetUserIdBySessionToken(hashedSessionToken);

        if (string.IsNullOrEmpty(userId))
        {
            return Unauthorized("რედისიდან userId-ს სწორად ამოღება ვერ მოხერხდა");
        }

        //var checkIfUserHavePermissionToEdit = await _calendarRepository.CheckIfUserHavePermissionToEdit(eventProps.taskId, userId);


        //if(!checkIfUserHavePermissionToEdit)
        //{
        //    return BadRequest("მომხმარებელს არ აქვს წვდომა ამ ცვლილებაზე");
        //}


        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors)
                                          .Select(e => e.ErrorMessage);
            return BadRequest(string.Join("; ", errors));
        }

        try
        {
            if (eventProps.arg?.date.HasValue == true)
            {
                var dt = eventProps.arg.date.Value;
                if (dt.Kind == DateTimeKind.Unspecified)
                {
                    eventProps.arg.date = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                }
            }

            

            // აქ გამოვიძახოთ ახალი მეთოდი
            var updated = await _calendarRepository.UpdateAsyncCalendar(
    eventProps.taskId,
    eventProps.arg,
    userId
);

            if (!updated)
            {
                return NotFound("ღონისძიება ვერ მოიძებნა ან არ გაქვთ რედაქტირების უფლება");
            }

            await _logger.WriteLogAsync("SUCCESS", "Finished Successfully", "updateEvent");
            return Ok("ღონისძიება წარმატებით განახლდა");
        }
        catch (Exception ex)
        {
            await _logger.WriteLogAsync("ERROR", $"Event Doesn't Update: {ex.Message}", "updateEvent");
            return BadRequest("ღონისძიება ვერ განახლდა");
        }
    }




    [HttpGet("getPreviousEvent")]
    public async Task<IActionResult> GetPreviousEvent([FromQuery] DateTime referenceDate)
    {
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getPreviousEvent");

        var utcReference = DateTime.SpecifyKind(
    referenceDate.Date,
    DateTimeKind.Utc
);

        var prevEvent = await _calendarRepository.GetPreviousEventAsync(
            utcReference
        );
        if (prevEvent == null)
        {
            await _logger.WriteLogAsync("ERROR", " Cannot find previous Event", "getPreviousEvent");
            return NotFound("არ მოიძებნა წინა ღონისძიება.");
        }

        if (prevEvent?.date == null)
        {
            await _logger.WriteLogAsync("ERROR", " წინა ღონისძიებას-ს არ აქვს სწორი თარიღი", "getPreviousEvent");
            return BadRequest("წინა ღონისძიებას არ აქვს სწორის დროის ფორმატი.");
        }

        try
        {
        var a = await MethodToTakeDesireInfoForCalendar(prevEvent.date.Value);
            await _logger.WriteLogAsync("SUCCESS", $"  წარმატებით მოიძებნა {prevEvent.title} და ჩაიტვირთა მაგ კვირის ღონისძიებები", "getPreviousEvent");
            return a;
        }catch
        {
            await _logger.WriteLogAsync("ERROR", $"   მოიძებნა {prevEvent.title} მაგრამ ვერ ჩაიტვირთა მაგ კვირის ღონისძიებები", "getPreviousEvent");
            return BadRequest("წინა ღონისძიების მიმდინარე კვირის ღონისძიებების წამოღებისას მოხდა შეცდომა");
        }
    }

    private async Task<IActionResult> MethodToTakeDesireInfoForCalendar(DateTime date)
    {
        var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
        var georgiaDate = TimeZoneInfo.ConvertTimeFromUtc(date, georgiaTimeZone);

        var georgianCulture = new CultureInfo("ka-GE");

        var days = Enumerable.Range(-3, 7)
            .Select(offset =>
            {
                var d = georgiaDate.AddDays(offset);
                return new
                {
                    FullDate = d.ToString("yyyy-MM-dd"),
                    DateIso = d.ToString("o"),
                    Year = d.Year,
                    Month = d.Month,
                    Day = d.Day,
                    WeekDay = d.ToString("dddd", georgianCulture)
                };
            })
            .ToList();

        var monthsInvolved = days
            .Select(d => new DateTime(d.Year, d.Month, 1).ToString("MMMM", georgianCulture))
            .Distinct()
            .ToList();

        var result = new
        {
            Days = days,
            MonthsInvolved = monthsInvolved
        };

        await _logger.WriteLogAsync("INFO", $" MethodToTakeDesireInfoForCalendar შესრულდა {date}", "MethodToTakeDesireInfoForCalendar");
        return Ok(result);
    }



}
