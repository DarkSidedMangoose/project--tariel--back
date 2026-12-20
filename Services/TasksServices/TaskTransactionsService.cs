using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using MongoDB.Driver;


namespace ASP.MongoDb.API.Services.TasksServices
{
    public class TaskTransactionsService
    {
        private readonly MongoClient _mongoClient;
        private readonly IUserRepository _userRepository;
        private readonly ITasksRepository _tasksRepository;
        private readonly IGeorgianMapRepository _georgianMapRepository;

        public TaskTransactionsService(
            MongoClient mongoClient,
            IUserRepository userRepository,
            ITasksRepository tasksRepository,
            IGeorgianMapRepository georgianMapRepository)
        {
            _mongoClient = mongoClient;
            _userRepository = userRepository;
            _tasksRepository = tasksRepository;
            _georgianMapRepository = georgianMapRepository;
        }

        public async Task CreateTaskWithTransactionAsync(
            Tasks task,
            string receiverUserId,
            string region)
        {
            using var session = await _mongoClient.StartSessionAsync();

            session.StartTransaction();

            try
            {
                // 1. მომხმარებლის სტატისტიკის განახლება
                var userUpdated =
                    await _userRepository.IncrementOnGoingTasksAsync(
                        session,
                        receiverUserId
                    );

                if (!userUpdated)
                {
                    throw new InvalidOperationException(
                        "მომხმარებლის სტატისტიკა ვერ განახლდა"
                    );
                }

                // 2. ახალი საქმის შექმნა
                await _tasksRepository.CreateTaskAsync(
                    session,
                    task
                );

                // 3. რუკის სტატისტიკის განახლება
                var mapUpdated =
                    await _georgianMapRepository.IncrementMapStatisticsAsync(
                        session,
                        region
                    );

                if (!mapUpdated)
                {
                    throw new InvalidOperationException(
                        "რუკის სტატისტიკა ვერ განახლდა"
                    );
                }

                // სამივე ოპერაციის დადასტურება
                await session.CommitTransactionAsync();
            }
            catch
            {
                if (session.IsInTransaction)
                {
                    await session.AbortTransactionAsync();
                }

                throw;
            }
        }

        //public async Task RecoverTaskWithTransactionAsync(
        //    Task task,
        //    string recievedUserId,
        //    string region
        //    )
        //{
        //    using var session = await _mongoClient.StartSessionAsync();
        //    session.StartTransaction();

        //    try
        //    {
        //        // 1. მომხმარებლის სტატისტიკის განახლება
        //        var userUpdated = await _userRepository.DecrementOnGoingTaskAsync(session, recievedUserId);
        //        if (!userUpdated)
        //        {
        //            throw new InvalidOperationException(
        //                "მომხმარებლის სტატისტიკა ვერ განახლდა"
        //            );
        //        }

        //    }
        //}
    }
}
