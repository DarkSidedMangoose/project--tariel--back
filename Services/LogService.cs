//using ASP.MongoDb.API.Entities;
//using ASP.MongoDb.API.Repository;
//using ASP.MongoDb.API.SignalIR;
//using DocumentFormat.OpenXml.InkML;
//using Microsoft.AspNetCore.SignalR;
//using MongoDB.Bson;
//using MongoDB.Driver;

//namespace ASP.MongoDb.API.Services
//{
//    public class LogService
//    {
//        private readonly IServerLogsRepository _serverLogsRepository;
//        private readonly IHubContext<LogHub> _hubContext;
//        private readonly bool _liveTailingEnabled;

//        public LogService(IServerLogsRepository serverLogsRepository, IHubContext<LogHub> hubContext, IConfiguration config)
//        {
//            _serverLogsRepository = serverLogsRepository;
//            _hubContext = hubContext;
//            _liveTailingEnabled = config.GetValue<bool>("LiveTailingEnabled"); // appsettings.json flag
//        }



//        public async Task WriteLogAsync(string action, string userId, string caseId, string message, string? ipAddress , string status, string? ram, string? cpu )
//        {
           

          


//            var log = new ServerLogs
//            {
//                timeStamp = DateTime.UtcNow,
//                action = action,
//                userId = userId,
//                caseId = caseId,
//                message = message,
//                ipAddress = ipAddress ?? "unknown",
//                status = status,
//                ramState = ram ?? "",   // თუ null იქნება → ""
//                cpuState = cpu ?? ""
//            };
//            await _serverLogsRepository.CreateAsync(log);
//            var logId = log.id;

           
//                if (_liveTailingEnabled)
//                {
//                    await _hubContext.Clients.Group("Admins").SendAsync("ReceiveLog", new
//                    {
//                        id = logId?.ToString() ?? "errorId",
//                        action,
//                        userId,
//                        caseId,
//                        status,
//                        timeStamp = DateTime.UtcNow,
//                        ramState = ram ?? "",   // თუ null იქნება → ""
//                        cpuState = cpu ?? ""
//                    });
//                }
            
//        }
//    }
//}
