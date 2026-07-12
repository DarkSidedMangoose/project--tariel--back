
using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface ISessionRepository : IRepository<Session> { }


    public class SessionRepository : Repository<Session>, ISessionRepository
    {
        public SessionRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) { }
    }
}
