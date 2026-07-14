using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface ICalendarRepository : IRepository<CalendarEvent>
    {
        Task<CalendarEvent?> GetNextEventAsync(DateTime referenceDate);
        Task<CalendarEvent?> GetPreviousEventAsync(DateTime referenceDate);
        Task<List<CalendarEvent>> GetEventsInRangeAsync(DateTime start, DateTime end);

        // აქ არაფერს ვაბრუნებთ, უბრალოდ Task
        Task UpdateAsyncCalendar(string id, CalendarEvent entity);
    }

    public class CalendarRepository : Repository<CalendarEvent>, ICalendarRepository
    {
        private readonly IMongoCollection<CalendarEvent> _calendarCollection;

        public CalendarRepository(MongoClient client, IOptions<MongoDbSettings> settings)
            : base(client, settings)
        {
            var database = client.GetDatabase(settings.Value.DatabaseName);
            _calendarCollection = database.GetCollection<CalendarEvent>(nameof(CalendarEvent));
        }

        public async Task<CalendarEvent?> GetNextEventAsync(DateTime referenceDate)
        {
            var filter = Builders<CalendarEvent>.Filter.Gt(e => e.date, referenceDate);
            var sort = Builders<CalendarEvent>.Sort.Ascending(e => e.date);

            return await _calendarCollection
                .Find(filter)
                .Sort(sort)
                .FirstOrDefaultAsync();
        }

        public async Task<CalendarEvent?> GetPreviousEventAsync(DateTime referenceDate)
        {
            var filter = Builders<CalendarEvent>.Filter.Lt(e => e.date, referenceDate);
            var sort = Builders<CalendarEvent>.Sort.Descending(e => e.date);

            return await _calendarCollection
                .Find(filter)
                .Sort(sort)
                .FirstOrDefaultAsync();
        }

        public async Task<List<CalendarEvent>> GetEventsInRangeAsync(DateTime start, DateTime end)
        {
            var filter = Builders<CalendarEvent>.Filter.And(
                Builders<CalendarEvent>.Filter.Gte(e => e.date, start),
                Builders<CalendarEvent>.Filter.Lte(e => e.date, end)
            );

            return await _calendarCollection
                .Find(filter)
                .SortBy(e => e.date)
                .ToListAsync();
        }

        // მთავარი UpdateAsyncCalendar
        public async Task UpdateAsyncCalendar(string id, CalendarEvent entity)
        {
            var filter = Builders<CalendarEvent>.Filter.Eq(x => x.id, id);

            var update = Builders<CalendarEvent>.Update
                .Set(x => x.title, entity.title)
                .Set(x => x.time, entity.time)
                .Set(x => x.location, entity.location)
                .Set(x => x.color, entity.color)
                .Set(x => x.date, entity.date)
                .Set(x => x.day, entity.day)
                .Set(x => x.duration, entity.duration)
                .Set(x => x.startHour, entity.startHour);

            await _calendarCollection.UpdateOneAsync(filter, update);
        }
    }
}
