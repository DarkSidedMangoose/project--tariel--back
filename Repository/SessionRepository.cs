
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface ISessionRepository : IRepository<Session> {

        Task<Session?> GetBySessionIdAsync(string sessionId);
    }


    public class SessionRepository : Repository<Session>, ISessionRepository
    {
        public SessionRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) {
        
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
