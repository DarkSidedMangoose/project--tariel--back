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
        Task<bool> CheckIfUserHavePermissionToEdit(string id,string userId);
        Task<List<CalendarEvent>> GetEventsInRangeAsync(DateTime start, DateTime end);
        
        Task<bool> DeleteCalendarEventAsync (string id, string userId);


        // აქ არაფერს ვაბრუნებთ, უბრალოდ Task
        Task<bool> UpdateAsyncCalendar(string id, CalendarEvent entity, string userId);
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

        public async Task<bool> CheckIfUserHavePermissionToEdit(string id, string userId)
        {

            var filter = Builders<CalendarEvent>.Filter.And(
                Builders<CalendarEvent>.Filter.Eq(e => e.id, id),
                Builders<CalendarEvent>.Filter.Eq(e => e.userWhoCreate, userId));

            return await _collection.Find(filter).AnyAsync();
        }

        public async Task<List<CalendarEvent>> GetEventsInRangeAsync(
    DateTime start,
    DateTime end)
        {
            var filter = Builders<CalendarEvent>.Filter.And(
                Builders<CalendarEvent>.Filter.Gte(e => e.date, start),
                Builders<CalendarEvent>.Filter.Lt(e => e.date, end)
            );

            return await _calendarCollection
                .Find(filter)
                .SortBy(e => e.date)
                .ToListAsync();
        }
        // მთავარი UpdateAsyncCalendar
        public async Task<bool> UpdateAsyncCalendar(
     string id,
     CalendarEvent entity,
     string userId)
        {
            var filter = Builders<CalendarEvent>.Filter.And(
                Builders<CalendarEvent>.Filter.Eq(x => x.id, id),
                Builders<CalendarEvent>.Filter.Eq(x => x.userWhoCreate, userId)
            );

            var update = Builders<CalendarEvent>.Update
                .Set(x => x.title, entity.title)
                .Set(x => x.time, entity.time)
                .Set(x => x.location, entity.location)
                .Set(x => x.color, entity.color)
                .Set(x => x.date, entity.date)
                .Set(x => x.day, entity.day)
                .Set(x => x.duration, entity.duration)
                .Set(x => x.startHour, entity.startHour);

            var result = await _calendarCollection.UpdateOneAsync(filter, update);

            return result.MatchedCount > 0;
        }

        public async Task<bool> DeleteCalendarEventAsync(
    string id,
    string userId)
        {
            var filter = Builders<CalendarEvent>.Filter.And(
                Builders<CalendarEvent>.Filter.Eq(x => x.id, id),
                Builders<CalendarEvent>.Filter.Eq(x => x.userWhoCreate, userId)
            );

            var result = await _calendarCollection.DeleteOneAsync(filter);

            return result.DeletedCount > 0;
        }
    }

}
