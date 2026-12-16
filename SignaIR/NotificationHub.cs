using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using Grpc.Core;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using MongoDB.Driver.Core.Connections;
using System.Collections.Concurrent;
using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.SignalIR
{
    public class NotificationHub : Hub
    {
        // Track active connections (userId → connectionId)
        private static readonly ConcurrentDictionary<string, string> UserConnections = new();

        // Track heartbeat (connectionId → last Pong time)
        private static readonly ConcurrentDictionary<string, DateTime> HeartbeatTracker = new();

        private readonly IDistributedCache _cache;
        private readonly IUserRepository _userRepository;
        private readonly ISessionRepository _sessionRepository;
        private readonly RedisExample _redisExample;

        public NotificationHub(IDistributedCache cache, IUserRepository userRepository, ISessionRepository sessionRepository, RedisExample redisExample)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _userRepository = userRepository;
            _sessionRepository = sessionRepository;
            _redisExample = redisExample;
        }

        // Called when a client connects
        public override async Task OnConnectedAsync()
        {
            // Georgian time
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");

            var utcNow = DateTime.UtcNow;
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);

            var dayKey = georgianNow.ToString("yyyy-MM-dd");
            var time = georgianNow.ToString("HH:mm:ss");

            var session = await GetSession();

            if (session != null)
            {
                if(!session.IsActive) {
                    await base.OnConnectedAsync();
                    return;
                }

               


                var user = await _userRepository.GetByIdAsync(session.UserId);
                if (user == null)
                {
                    await base.OnConnectedAsync();
                    return;
                }

              


                session.ConnectionId = Context.ConnectionId;
                session.LastActivity = DateTime.UtcNow;
                session.LastActivityGeorgiaTime = time;
                session.LastHeartbeat = DateTime.UtcNow;
                session.LastHeartBeatGeorgianTime = time;

                await _redisExample.UpdateSession(
                    session.SessionId,
                    session
                );

                var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);
                if (mongoSession != null)
                {
                    mongoSession.ConnectionId = session.ConnectionId;

                    mongoSession.LastActivity = utcNow;
                    mongoSession.LastActivityGeorgiaTime = time;
                    mongoSession.LastHeartbeat = utcNow;
                    mongoSession.LastHeartBeatGeorgianTime = time;


                    await _sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                }
                else
                {
                    mongoSession = new Session()
                    {

                        SessionId = session.SessionId,
                        UserId = session.UserId,
                        ConnectionId = Context.ConnectionId,
                        CreatedAt = utcNow,
                        CreateAtGeorigaTime = time,
                        LastActivity = utcNow,
                        LastActivityGeorgiaTime = time,
                        LastHeartbeat = utcNow,
                        LastHeartBeatGeorgianTime = time,
                        browser = session.browser,
                        device = session.device,
                        ipAddress = session.ipAddress,
                        IsActive = session.IsActive

                    };

                    await _sessionRepository.CreateAsync(mongoSession);
                }
                if (user.role != null && user.role == "Admin")
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, "Admins");

                }
                    await Clients.Group("Admins").SendAsync("UsersUpdate");
                Console.WriteLine($"User Connected: {session.UserId}, ConnectionId: {Context.ConnectionId}");

            }













            await base.OnConnectedAsync();
        }
        // Called when a client disconnects
        public override async Task OnDisconnectedAsync(Exception? exception)
{
            // Georgian time
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");

            var utcNow = DateTime.UtcNow;
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);

            var dayKey = georgianNow.ToString("yyyy-MM-dd");
            var time = georgianNow.ToString("HH:mm:ss");
            var session = await GetSession();

            if (session != null)
            {
                session.ConnectionId = null;
                session.LastActivityGeorgiaTime = time;
                session.LastActivity = DateTime.UtcNow;
                session.LastHeartbeat = DateTime.UtcNow;
                session.LastHeartBeatGeorgianTime = time;
                await _redisExample.UpdateSession(
                    session.SessionId,
                    session
                );

                var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);
                    if(mongoSession != null)
                {

                    mongoSession.ConnectionId = null;
                    mongoSession.LastActivityGeorgiaTime = time;
                    mongoSession.LastActivity = DateTime.UtcNow;
                    mongoSession.LastHeartbeat = DateTime.UtcNow;
                    mongoSession.LastHeartBeatGeorgianTime = time;

                    await _sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                }
                else
                {
                    await base.OnConnectedAsync();
                    return;

                }



                Console.WriteLine($"User Disconnected: {session.UserId}, ConnectionId: {Context.ConnectionId}");
                await Clients.Group("Admins").SendAsync("UsersUpdate");
            }

           


            


            await base.OnDisconnectedAsync(exception);
}


       

        // Send data to a specific user
        public async Task SendDataToUser(string userId, string message)
        {
            if (UserConnections.TryGetValue(userId, out var connectionId))
            {
                await Clients.Client(connectionId).SendAsync("ReceiveData", message);
            }
        }

        // Heartbeat Pong
        public async Task Pong()
        {

            Console.WriteLine("pong");
            var session = await GetSession();

            if (session != null)
            {
                session.LastHeartbeat = DateTime.UtcNow;

                await _redisExample.UpdateSession(
                    session.SessionId,
                    session
                );
            }
        }

        // Expose active connections for HeartbeatService
        public static IReadOnlyDictionary<string, DateTime> GetActiveConnections()
        {
            return HeartbeatTracker;
        }

        // Resolve userId from session-token
        public async Task<string?> UserId()
        {
            var session = await GetSession();

            return session?.UserId;
        }
        public async Task<Session?> GetSession()
        {
            var sessionToken =
                Context.GetHttpContext()
                       ?.Request.Cookies["session-token"];

            if (string.IsNullOrEmpty(sessionToken))
                return null;

            var hashedToken =
                TokenHelper.HashedThings(sessionToken);

            return await _redisExample.GetSessionByToken(hashedToken);
        }
    }
}
