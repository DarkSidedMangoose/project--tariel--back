using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Settings;
using DocumentFormat.OpenXml.Office2010.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Connections;

namespace ASP.MongoDb.API.Repository
{ 


    public interface ITasksRepository : IRepository<Tasks>
    {
        Task CreateTaskAsync(IClientSessionHandle session, Tasks task);
        Task<bool> UpdateTaskStatusRecoverAsync(IClientSessionHandle session, string taskId);
        Task<bool> UpdateTaskStatusEndTaskAsync(IClientSessionHandle session, EndTaskDto task);
        Task<bool> CheckIfTaskConnectedToUserAsCreator(string taskId, string userId);
        Task<bool> CheckIfTaskConnectedToUser(string taskId, string userId,string url);
        Task<bool> UpdateTaskAttachments(string taskId, string url, List<string> attachments);
         Task<List<string>> GetTaskAttachedUsers(string taskId, string url);


        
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

        public async Task<bool> UpdateTaskAttachments(
     string taskId,
     string url,
     List<string> attachments)
        {
            var filter = Builders<Tasks>.Filter.And(
                Builders<Tasks>.Filter.Eq(x => x.id, taskId),
                Builders<Tasks>.Filter.Eq(x => x.status, true),
                Builders<Tasks>.Filter.Eq("taskAttachedData.url", url)
            );

            var update = Builders<Tasks>.Update
                .Set("taskAttachedData.$.attachedUsers", attachments);

            var result = await _collection.UpdateOneAsync(
                filter,
                update
            );

            return result.MatchedCount > 0;
        }

        public async Task<List<string>?> GetTaskAttachedUsers(
     string taskId,
     string url)
        {
            var filter = Builders<Tasks>.Filter.And(
                Builders<Tasks>.Filter.Eq(x => x.id, taskId),
                Builders<Tasks>.Filter.Eq(x => x.status, true),
                Builders<Tasks>.Filter.Eq("taskAttachedData.url", url)
            );

            var task = await _collection
                .Find(filter)
                .FirstOrDefaultAsync();

            if (task == null)
                return null;

            var attachedData = task.taskAttachedData
                .FirstOrDefault(x => x.url == url);

            if (attachedData == null)
                return null;

            return attachedData.attachedUsers ?? new List<string>();
        }

        public async Task<bool> CheckIfTaskConnectedToUserAsCreator(string taskId, string userId)
        {
            var filter = Builders<Tasks>.Filter.And(
                Builders<Tasks>.Filter.Eq(e => e.id, taskId),
                Builders<Tasks>.Filter.Eq(e => e.lawyerId, userId)
                );

            return await _collection.Find(filter).AnyAsync();
        }

        public async Task<bool> CheckIfTaskConnectedToUser(
      string taskId,
      string userId,
      string url)
        {
            var filter = Builders<Tasks>.Filter.And(
                Builders<Tasks>.Filter.Eq(e => e.id, taskId),

                Builders<Tasks>.Filter.Or(
                    Builders<Tasks>.Filter.Eq(e => e.lawyerId, userId),

                    Builders<Tasks>.Filter.ElemMatch(
                        "taskAttachedData",
                        Builders<Tasks.TaskAttachedData>.Filter.And(
                            Builders<Tasks.TaskAttachedData>.Filter.Eq(x => x.url, url),
                            Builders<Tasks.TaskAttachedData>.Filter.AnyEq(
                                x => x.attachedUsers, userId
                            )
                        )
                    )
                )
            );

            return await _collection.Find(filter).AnyAsync();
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
