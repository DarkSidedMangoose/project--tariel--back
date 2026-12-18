
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface ISessionRepository : IRepository<Session> {

        Task<bool> RemoveConnectionIfMatchesAsync(
    string sessionId,
    string connectionId,
    DateTime utcNow,
    string georgianTime
);
        Task<bool> UpdateConnectionAsync(
    string sessionId,
    string connectionId,
    DateTime utcNow,
    string georgianTime
);
        Task<Session?> GetBySessionIdAsync(string sessionId);


    }


    public class SessionRepository : Repository<Session>, ISessionRepository
    {
        public SessionRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) {
        
        }

        public async Task<bool> RemoveConnectionIfMatchesAsync(
    string sessionId,
    string connectionId,
    DateTime utcNow,
    string georgianTime)
        {
            var filter = Builders<Session>.Filter.And(
                Builders<Session>.Filter.Eq(x => x.SessionId, sessionId),
                Builders<Session>.Filter.Eq(x => x.ConnectionId, connectionId)
            );

            var update = Builders<Session>.Update
                .Set(x => x.ConnectionId, null)
                .Set(x => x.LastActivity, utcNow)
                .Set(x => x.LastActivityGeorgiaTime, georgianTime)
                .Set(x => x.LastHeartbeat, utcNow)
                .Set(x => x.LastHeartBeatGeorgianTime, georgianTime);

            var result = await _collection.UpdateOneAsync(filter, update);

            return result.ModifiedCount > 0;
        }



        public async Task<bool> UpdateConnectionAsync(
    string sessionId,
    string connectionId,
    DateTime utcNow,
    string georgianTime)
        {
            var filter = Builders<Session>.Filter.Eq(
                x => x.SessionId,
                sessionId
            );

            var update = Builders<Session>.Update
                .Set(x => x.ConnectionId, connectionId)
                .Set(x => x.LastActivity, utcNow)
                .Set(x => x.LastActivityGeorgiaTime, georgianTime)
                .Set(x => x.LastHeartbeat, utcNow)
                .Set(x => x.LastHeartBeatGeorgianTime, georgianTime);

            var result = await _collection.UpdateOneAsync(
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<Session?> GetBySessionIdAsync(string sessionId)
        {
            var filter = Builders<Session>.Filter
                .Eq(x => x.SessionId, sessionId);

            return await _collection
                .Find(filter)
                .FirstOrDefaultAsync();
        }

    }
}
