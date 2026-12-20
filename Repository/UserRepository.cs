using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
   
    public interface IUserRepository : IRepository<Users>
    {
        Task<bool> IncrementOnGoingTasksAsync(IClientSessionHandle session,string userId);
        Task<bool> UpdateUserWhenRecoverTaskAsync(IClientSessionHandle session, UpdateUserWhenRecoverTaskAsyncDto userInfo);
        Task<bool> UpdateUserWhenEndTaskAsync(IClientSessionHandle session, UpdateUserWhenEndTaskAsyncDto userInfo);
        Task<bool> DecrementOnGoingTaskAsync(IClientSessionHandle session,string userId);
        Task<Users?> GetByUsername(string Username);

    }



    public class UserRepository : Repository<Users>, IUserRepository
    {
        public UserRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings)
        {
        }

        public async Task<bool> IncrementOnGoingTasksAsync(IClientSessionHandle session,string userId)
        {
            var filter = Builders<Users>.Filter.Eq(
                x => x.id,
                userId
            );

            var update = Builders<Users>.Update
                .Inc(x => x.amountOfOnGoingTasks, 1);

            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update
            );

            return result.MatchedCount > 0;
        }






        public async Task<bool> UpdateUserWhenRecoverTaskAsync(IClientSessionHandle session, UpdateUserWhenRecoverTaskAsyncDto userInfo)
        {
            var filter = Builders<Users>.Filter.Eq(
                x => x.id,
                userInfo.id
            );



            var update = Builders<Users>.Update
                .Set(x => x.rating, userInfo.rating)
                .Inc(x => userInfo.isLoosed ? x.loseTasks : x.winTasks, -1)
                .Inc(x => x.amountOfFinishedTasks, -1)
                .Inc(x => x.amountOfOnGoingTasks, 1);


            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<bool> UpdateUserWhenEndTaskAsync(IClientSessionHandle session, UpdateUserWhenEndTaskAsyncDto userInfo)
        {
            var filter = Builders<Users>.Filter.Eq(
                x => x.id,
                userInfo.id
            );



            var update = Builders<Users>.Update
                .Set(x => x.rating, userInfo.rating)
                .Inc(x => userInfo.isLoosed ? x.loseTasks : x.winTasks, 1)
                .Inc(x => x.amountOfFinishedTasks, 1)
                .Inc(x => x.amountOfOnGoingTasks, -1);


            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<bool> DecrementOnGoingTaskAsync(IClientSessionHandle session, string userId)
        {
            var filter = Builders<Users>.Filter.And(
                Builders<Users>.Filter.Eq(x => x.id, userId),
                Builders<Users>.Filter.Gt(x => x.amountOfOnGoingTasks, 0)
            );

            var update = Builders<Users>.Update
                .Inc(x => x.amountOfOnGoingTasks, -1);

            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<Users?> GetByUsername(string Username)
        {
            var filter = Builders<Users>.Filter
                .Eq(x => x.username, Username);

            return await _collection
                .Find(filter)
                .FirstOrDefaultAsync();
        }

        public Task<bool> UpdateUserWhenRecoverTaskAsync(IClientSession session, UpdateUserWhenRecoverTaskAsyncDto userInfo)
        {
            throw new NotImplementedException();
        }
    }

}