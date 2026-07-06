using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface IServerLogsRepository : IRepository<ServerLogs> { }
    public class ServerLogsRepository : Repository<ServerLogs>, IServerLogsRepository
    {
        public ServerLogsRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) { }
    }
}
