using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface IUserRepository : IRepository<Users>
    {
        Task<Users?> GetByUsername(string Username);

    }


    public class UserRepository : Repository<Users>, IUserRepository
    {
        public UserRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings)
        {
        }
        public async Task<Users?> GetByUsername(string Username)
        {
            var filter = Builders<Users>.Filter
                .Eq(x => x.username, Username);

            return await _collection
                .Find(filter)
                .FirstOrDefaultAsync();
        }
    }

}