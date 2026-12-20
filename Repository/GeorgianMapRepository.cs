using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using DocumentFormat.OpenXml.Bibliography;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ASP.MongoDb.API.Repository
{
    public interface IGeorgianMapRepository : IRepository<GeorgianMap> {
        
            Task<bool> IncrementMapStatisticsAsync(
                IClientSessionHandle session,
                string region
            );
        Task<bool> UpdateMapStatisticsOnRecoverAsync(IClientSessionHandle session, UpdateMapStatisticsOnRecoverAsyncDto region);

        Task<bool> UpdateMapStatisticsOnEndTaskAsync(IClientSessionHandle session, UpdateMapStatisticsOnEndTaskAsyncDto region);
    }
    public class GeorgianMapRepository : Repository<GeorgianMap>, IGeorgianMapRepository
    {
        public GeorgianMapRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) { }

        public async Task<bool> IncrementMapStatisticsAsync(IClientSessionHandle session, string region)
        {
            if (string.IsNullOrWhiteSpace(region))
                return false;

            // ვპოულობთ რუკას, რომელსაც შესაბამისი რეგიონი აქვს
            var filter = Builders<GeorgianMap>.Filter
                .Eq("datasOfRegions.region", region);

            // საერთო სტატისტიკის გაზრდა
            var update = Builders<GeorgianMap>.Update
                .Inc(x => x.amountOfOnGoingAll, 1)
                .Inc("datasOfRegions.$[selectedRegion].onGoingTasks", 1);

            // კონკრეტული რეგიონის არჩევა
            var options = new UpdateOptions
            {
                ArrayFilters = new[]
                {
                    new BsonDocumentArrayFilterDefinition<BsonDocument>(
                        new BsonDocument(
                            "selectedRegion.region",
                            region
                        )
                    )
                }
            };

            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update,
                options
            );

            return result.MatchedCount > 0;
        }

        public async Task<bool> UpdateMapStatisticsOnRecoverAsync(IClientSessionHandle session, UpdateMapStatisticsOnRecoverAsyncDto region)
        {
            // ვპოულობთ რუკას, რომელსაც შესაბამისი რეგიონი აქვს
            var filter = Builders<GeorgianMap>.Filter
                .Eq("datasOfRegions.region", region.region);

            // საერთო სტატისტიკის გაზრდა
            var update = Builders<GeorgianMap>.Update
                .Inc(x => x.amountOfOnGoingAll, 1)
                .Inc(x => x.amountOfOnFinishedAll, -1)
                .Inc(x => region.isLoose ? x.amountOfLoseAll : x.amountOfFWonAll, -1)
                .Inc(region.isLoose ? "datasOfRegions.$[selectedRegion].lose" : "datasOfRegions.$[selectedRegion].win", -1)
                .Inc("datasOfRegions.$[selectedRegion].onGoingTasks", 1)
                .Inc("datasOfRegions.$[selectedRegion].finishedTasks", -1);

         
            var options = new UpdateOptions
            {
                ArrayFilters = new[]
                {
                    new BsonDocumentArrayFilterDefinition<BsonDocument>(
                        new BsonDocument(
                            "selectedRegion.region",
                            region.region
                        )
                    )
                }
            };

            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update,
                options
            );

            return result.MatchedCount > 0;

        }

        public async Task<bool> UpdateMapStatisticsOnEndTaskAsync(IClientSessionHandle session, UpdateMapStatisticsOnEndTaskAsyncDto region)
        {
            // ვპოულობთ რუკას, რომელსაც შესაბამისი რეგიონი აქვს
            var filter = Builders<GeorgianMap>.Filter
                .Eq("datasOfRegions.region", region.region);

            var update = Builders<GeorgianMap>.Update
                .Inc(x => x.amountOfOnGoingAll, -1)
                .Inc(x => x.amountOfOnFinishedAll, +1)
                .Inc(x => region.isLoose ? x.amountOfLoseAll : x.amountOfFWonAll, 1)
                .Inc(region.isLoose ? "datasOfRegions.$[selectedRegion].lose" : "datasOfRegions.$[selectedRegion].win", 1)
                .Inc("datasOfRegions.$[selectedRegion].onGoingTasks", -1)
                .Inc("datasOfRegions.$[selectedRegion].finishedTasks", +1);

            var options = new UpdateOptions
            {
                ArrayFilters = new[]
               {
                    new BsonDocumentArrayFilterDefinition<BsonDocument>(
                        new BsonDocument(
                            "selectedRegion.region",
                            region.region
                        )
                    )
                }
            };
            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update,
                options
            );

            return result.MatchedCount > 0;
        }
    }
}
