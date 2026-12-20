using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using DocumentFormat.OpenXml.Bibliography;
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

        public async Task RecoverTaskWithTransactionAsync(
            Tasks task,
            Users User,
            string region
            )
        {
            using var session = await _mongoClient.StartSessionAsync();
            session.StartTransaction();




            var userData = new UpdateUserWhenRecoverTaskAsyncDto()
            {
                id = User.id,
                isLoosed = task.statusIdentifier == "წაგებული" ? true : false,
                rating = User.rating ?? "5.0",
                amountOfFinishedTasks = User.amountOfFinishedTasks ?? 0,
                amountOfOnGoingTasks = User.amountOfOnGoingTasks ?? 0
            };


            var GeoMap = new UpdateMapStatisticsOnRecoverAsyncDto()
            {
                isLoose = task.statusIdentifier == "წაგებული" ? true : false,
                region = region
            };
            try
            {
                // 1. მომხმარებლის სტატისტიკის განახლება
                var userUpdated =
                    await _userRepository.UpdateUserWhenRecoverTaskAsync(
                        session,
                        userData
                    );

                if (!userUpdated)
                {
                    throw new InvalidOperationException(
                        "მომხმარებლის სტატისტიკა ვერ განახლდა"
                    );
                }

                // 2. ახალი საქმის აღდგენა
                var taskUpdate = await _tasksRepository.UpdateTaskStatusAsync(
                    session,
                    task
                );

                if(!taskUpdate)
                {
                    throw new InvalidOperationException(
                       "საქმე ვერ აღდგა და ინფორმაცია ვერ განახლდა"
                   );
                }

                // 3. რუკის სტატისტიკის განახლება
                var mapUpdated =
                    await _georgianMapRepository.UpdateMapStatisticsOnRecoverAsync(
                        session,
                        GeoMap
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
    }
}
