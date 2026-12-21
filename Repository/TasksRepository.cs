using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Driver.Core.Connections;

namespace ASP.MongoDb.API.Repository
{ 


    public interface ITasksRepository : IRepository<Tasks>
    {
        Task CreateTaskAsync(IClientSessionHandle session, Tasks task);
        Task<bool> UpdateTaskStatusRecoverAsync(IClientSessionHandle session, string taskId);
        Task<bool> UpdateTaskStatusEndTaskAsync(IClientSessionHandle session, EndTaskDto task);

        Task<TaskFieldResult<List<Tasks.TaskLogEntry>>> GetTaskLogsAsync(string id);

        Task<TaskFieldResult<List<Tasks.TaskAttachedData>>> GetTaskAttachmentsAsync(string id);

        Task<List<TaskListDto>> GetPagedTasksAsync(FilterDefinition<Tasks> filter, int skip, int take);
    }

    public class TasksRepository : Repository<Tasks>, ITasksRepository
    {
        public TasksRepository(MongoClient client, IOptions<MongoDbSettings> settings)
            : base(client, settings) { }


        public async Task CreateTaskAsync(
    IClientSessionHandle session,
    Tasks task)
        {
            await _collection.InsertOneAsync(
                session,
                task
            );
        }

        public async Task<bool> UpdateTaskStatusRecoverAsync(IClientSessionHandle session, string taskId)
        {
           
            var filter = Builders<Tasks>.Filter.And(
               Builders<Tasks>.Filter.Eq(x => x.id, taskId),
               Builders<Tasks>.Filter.Eq(x => x.status, false)
           );




            var update = Builders<Tasks>.Update
                .Set(x => x.status, true)
                .Set(x => x.timeSpan, DateTime.UtcNow)
                .Set(x => x.statusIdentifier, "აღდგენილი");



            var result = await _collection.UpdateOneAsync(
                    session,
                    filter,
                    update
                );

            return result.MatchedCount > 0;

        }

        public async Task<bool> UpdateTaskStatusEndTaskAsync(
     IClientSessionHandle session,
     EndTaskDto taskInfo)
        {
            var filter = Builders<Tasks>.Filter.And(
                Builders<Tasks>.Filter.Eq(x => x.id, taskInfo.taskId),
                Builders<Tasks>.Filter.Eq(x => x.status, true)
            );

            var update = Builders<Tasks>.Update
                .Set(x => x.status, false)
                .Set(x => x.timeSpan, DateTime.UtcNow)
                .Set(
                    x => x.statusIdentifier,
                    taskInfo.isLoose ? "წაგებული" : "მოგებული"
                );

            var result = await _collection.UpdateOneAsync(
                session,
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<TaskFieldResult<List<Tasks.TaskLogEntry>>>
     GetTaskLogsAsync(string id)
        {
            var filter = Builders<Tasks>.Filter.Eq(x => x.id, id);

            var result = await _collection
                .Find(filter)
                .Project(x => new
                {
                    x.dataLogs
                })
                .FirstOrDefaultAsync();

            if (result == null)
            {
                return new TaskFieldResult<List<Tasks.TaskLogEntry>>
                {
                    Found = false,
                    Data = null
                };
            }

            return new TaskFieldResult<List<Tasks.TaskLogEntry>>
            {
                Found = true,
                Data = result.dataLogs ?? new List<Tasks.TaskLogEntry>()
            };
        }

        public async Task<TaskFieldResult<List<Tasks.TaskAttachedData>>>
    GetTaskAttachmentsAsync(string id)
        {
            var filter = Builders<Tasks>.Filter.Eq(x => x.id, id);

            var result = await _collection
                .Find(filter)
                .Project(x => new
                {
                    x.taskAttachedData
                })
                .FirstOrDefaultAsync();

            if (result == null)
            {
                return new TaskFieldResult<List<Tasks.TaskAttachedData>>
                {
                    Found = false,
                    Data = null
                };
            }

            return new TaskFieldResult<List<Tasks.TaskAttachedData>>
            {
                Found = true,
                Data = result.taskAttachedData
                    ?? new List<Tasks.TaskAttachedData>()
            };
        }
        public async Task<List<TaskListDto>> GetPagedTasksAsync(
            FilterDefinition<Tasks> filter,
            int skip,
            int take
            )
        {
            var projection = Builders<Tasks>.Projection
                .Expression(t => new TaskListDto
                {
                    id = t.id,
                    workingCode = t.workingCode,
                    convicted = t.convicted,
                    registerDate = t.registerDate,
                    lawyer = t.lawyer,
                    dataLogs = t.dataLogs,
                    statusIdentifier = t.statusIdentifier,
                    lawyerId = t.lawyerId,
                    region = t.region
                });

            return await _collection
                .Find(filter)
                .SortByDescending(t => t.timeSpan)
                .Skip(Math.Max(0, skip))
                .Limit(Math.Clamp(take, 1, 100))
                .Project(projection)
                .ToListAsync();
        }

    }
}
