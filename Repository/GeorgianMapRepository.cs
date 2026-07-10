using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface IGeorgianMapRepository : IRepository<GeorgianMap> { }
    public class GeorgianMapRepository : Repository<GeorgianMap>, IGeorgianMapRepository
    {
        public GeorgianMapRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) { }
    }
}
