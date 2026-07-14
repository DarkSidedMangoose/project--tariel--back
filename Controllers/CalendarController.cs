using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

[Route("api/[controller]")]
[ApiController]
public class CalendarController : ControllerBase
{
    private readonly ICalendarRepository _calendarRepository;
    private readonly FileLogger _logger;

    public CalendarController(ICalendarRepository calendarRepository, IConfiguration configuration)
    {
        _calendarRepository = calendarRepository;
        _logger = new FileLogger(configuration, "CalendarAPI");
    }

    [HttpPost("addNew")]
    public async Task<IActionResult> AddNewEvent([FromBody] CalendarEvent arg)
    {
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "addNew");

        if (arg == null)
        {
            await _logger.WriteLogAsync("ERROR", " მომხმარებლის მიერ მიღებული მონაცემები არის null", "addNew");
            return BadRequest("მომხმარებლის მიერ მიღებული მონაცემები არის null");
        }

        if (arg.date.HasValue)
            arg.date = DateTime.SpecifyKind(arg.date.Value, DateTimeKind.Utc);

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
    public async Task<IActionResult> GetAllEvent([FromQuery] TakeWeeksDay datas)
    {
        await _logger.WriteLogAsync("INFO", $"  მოთხოვნა დაიწყო ", "getCurrentWeekEvents");

        var allData = await _calendarRepository.GetAllAsync();

        var weekDates = new List<DateOnly>
        {
            DateOnly.FromDateTime(datas.week1),
            DateOnly.FromDateTime(datas.week2),
            DateOnly.FromDateTime(datas.week3),
            DateOnly.FromDateTime(datas.week4),
            DateOnly.FromDateTime(datas.week5),
            DateOnly.FromDateTime(datas.week6),
            DateOnly.FromDateTime(datas.week7)
        };

        var filteredEvents = allData
            .Where(e => e.date.HasValue && weekDates.Contains(DateOnly.FromDateTime(e.date.Value)))
            .ToList();

        await _logger.WriteLogAsync("SUCCESS", $" getCurrentWeekEvents დაბრუნდა {filteredEvents.Count} ჩანაწერი", "getCurrentWeekEvents");
        return Ok(filteredEvents);
    }

    [HttpGet("getNextEvent")]
    public async Task<IActionResult> GetNextEvent([FromQuery] DateTime referenceDate)
    {
        await _logger.WriteLogAsync("INFO", " მოთხოვნა დაიწყო", "getNextEvent");

        var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
        var georgiaReference = TimeZoneInfo.ConvertTimeFromUtc(referenceDate, georgiaTimeZone);

        var nextEvent = await _calendarRepository.GetNextEventAsync(georgiaReference);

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
    public async Task<IActionResult> RemoveEvent([FromBody] RemoveEventRequest eventId)
    {
        await _logger.WriteLogAsync("INFO", "RemoveAsync started", "removeEvent");

        try
        {
            Console.WriteLine(eventId);
            await _calendarRepository.DeleteAsync(eventId.eventId);
            await _logger.WriteLogAsync("SUCCESS", "Finished Succesfully", "removeEvent");

            return Ok("ღონისძიება წარმატებით წაიშალა");
        }
        catch {
            await _logger.WriteLogAsync("ERROR", "Event Doesnt Remove", "removeEvent");

           return BadRequest("There was Problem");
        }
    }

    public class UpdateEventInterface { 
    public string taskId { get; set; }
        public CalendarEvent arg { get; set; }

    }


    [HttpPost("updateEvent")]
    public async Task<IActionResult> UpdateEvent([FromBody] UpdateEventInterface eventProps)
    {
        await _logger.WriteLogAsync("INFO", "UpdateAsync started", "updateEvent");

        Console.WriteLine("=== Incoming UpdateEvent Request ===");
        Console.WriteLine($"TaskId: {eventProps.taskId}");
        Console.WriteLine($"Arg: {System.Text.Json.JsonSerializer.Serialize(eventProps.arg)}");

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
            await _calendarRepository.UpdateAsyncCalendar(eventProps.taskId, eventProps.arg);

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

        var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
        var georgiaReference = TimeZoneInfo.ConvertTimeFromUtc(referenceDate, georgiaTimeZone);

        var prevEvent = await _calendarRepository.GetPreviousEventAsync(georgiaReference);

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


// Updated TakeWeeksDay to use DateTime for binding
public class TakeWeeksDay
    {
        public DateTime week1 { get; set; }
        public DateTime week2 { get; set; }
        public DateTime week3 { get; set; }
        public DateTime week4 { get; set; }
        public DateTime week5 { get; set; }
        public DateTime week6 { get; set; }
        public DateTime week7 { get; set; }
    }
}
