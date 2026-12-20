using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Text.RegularExpressions;
using static ASP.MongoDb.API.Entities.templateChildValue;

namespace ASP.MongoDb.API.Repository
{
    public interface IGenerateFilesRepository : IRepository<GenerateFiles> {
        Task<bool> UpdateTemplateFavoriteAsync(string id, bool isFavorite);
        Task<long> GetTemplatesCountAsync(string baseName);
        Task<List<TemplateListDto>> GetFilteredTemplatesAsync(
            string? search,
            string baseName,
            int skip,
            int limit);
    };

    public class GenerateFilesRepository : Repository<GenerateFiles>, IGenerateFilesRepository
    {
        public GenerateFilesRepository(MongoClient client, IOptions<MongoDbSettings> settings)
       : base(client, settings) { 
        


        }

        public async Task<bool> UpdateTemplateFavoriteAsync(
    string id,
    bool isFavorite)
        {
            var filter = Builders<GenerateFiles>.Filter.Eq(
                x => x.id,
                id
            );

            var update = Builders<GenerateFiles>.Update
                .Set(x => x.isFavorite, isFavorite);

            if (isFavorite)
            {
                update = update.Set(
                    x => x.whenIsFavorited,
                    DateTime.UtcNow
                );
            }

            var result = await _collection.UpdateOneAsync(
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<long> GetTemplatesCountAsync(string baseName)
        {
            var builder = Builders<GenerateFiles>.Filter;

            var filter = baseName == "ყველა შაბლონი"
                ? builder.Empty
                : builder.Eq(x => x.isFavorite, true);

            return await _collection.CountDocumentsAsync(filter);
        }

        public async Task<List<TemplateListDto>> GetFilteredTemplatesAsync(
            string? search,
            string baseName,
            int skip,
            int limit)
        {
            var builder = Builders<GenerateFiles>.Filter;

            var filter = builder.Empty;

            // 1. სახელით ძებნა
            if (!string.IsNullOrEmpty(search))
            {
                filter &= builder.Regex(
                    x => x.templateName,
                    new BsonRegularExpression(
                        Regex.Escape(search),
                        "i"
                    )
                );
            }

            // 2. ფავორიტების ფილტრაცია
            if (baseName != "ყველა შაბლონი")
            {
                filter &= builder.Eq(x => x.isFavorite, true);
            }

            // 3. დალაგება
            var sort = baseName == "ყველა შაბლონი"
                ? Builders<GenerateFiles>.Sort.Descending(x => x.whenAdded)
                : Builders<GenerateFiles>.Sort.Descending(x => x.whenIsFavorited);

            // 4. მხოლოდ საჭირო ველების წამოღება
            var projection = Builders<GenerateFiles>.Projection
                .Expression(x => new TemplateListDto
                {
                    templateName = x.templateName,
                    templateId = x.id,
                    category = x.category,
                    description = x.description,
                    isFavorite = x.isFavorite
                });

            // 5. Pagination MongoDB-ში
            return await _collection
                .Find(filter)
                .Sort(sort)
                .Skip(Math.Max(0, skip))
                .Limit(Math.Clamp(limit, 1, 100))
                .Project(projection)
                .ToListAsync();
        }
    }
}
