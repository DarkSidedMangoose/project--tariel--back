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

            if (session == null || !session.IsActive)
            {
                Context.Abort();
                return;
            }
           

               


                var user = await _userRepository.GetByIdAsync(session.UserId);
                if (user == null)
                {
                    Context.Abort();
                    return;
                }




                var connected = await _redisExample.SetConnectionAsync(
                     session.SessionId,
                     Context.ConnectionId,
                     utcNow,
                     time
                 );

                if (!connected)
                {
                    Context.Abort();
                    return;
                }

            Context.Items["SessionId"] = session.SessionId;
            Context.Items["UserId"] = session.UserId;

            var mongoSession = await _sessionRepository.GetBySessionIdAsync(session.SessionId);

                if (mongoSession != null)
                {
                    await _sessionRepository.UpdateConnectionAsync(
                        session.SessionId,
                        Context.ConnectionId,
                        utcNow,
                        time
                    );
                }
                else
                {
                    mongoSession = new Session()
                    {
                        SessionId = session.SessionId,
                        UserId = session.UserId,
                        UserName = session.UserName,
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

            













            await base.OnConnectedAsync();
            
        }
        // Called when a client disconnects
        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            // Georgian time
            var georgianTimeZone =
                TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");

            var utcNow = DateTime.UtcNow;

            var georgianNow =
                TimeZoneInfo.ConvertTimeFromUtc(
                    utcNow,
                    georgianTimeZone
                );

            var time = georgianNow.ToString("HH:mm:ss");

            // SessionId-ის მიღება Context.Items-დან
            if (!Context.Items.TryGetValue("SessionId", out var sessionIdObject)
                || sessionIdObject is not string sessionId)
            {
                await base.OnDisconnectedAsync(exception);
                return;
            }

            // UserId-ის მიღება
            var userId = Context.Items.TryGetValue("UserId", out var userIdObject)
                ? userIdObject as string
                : null;

            // Redis-ში ConnectionId-ის ატომური წაშლა
            var removed = await _redisExample.RemoveConnectionIfMatchesAsync(
                sessionId,
                Context.ConnectionId
            );

            if (removed)
            {
                // MongoDB-ში შესაბამისი ConnectionId-ის წაშლა
                await _sessionRepository.RemoveConnectionIfMatchesAsync(
                    sessionId,
                    Context.ConnectionId,
                    utcNow,
                    time
                );

                Console.WriteLine(
                    $"User Disconnected: {userId}, ConnectionId: {Context.ConnectionId}"
                );

                // Admin-ის ინფორმირება
                await Clients.Group("Admins").SendAsync("UsersUpdate");
            }
            else
            {
                Console.WriteLine(
                    $"Old connection ignored: {Context.ConnectionId}"
                );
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
            if (!Context.Items.TryGetValue(
                "SessionId",
                out var sessionIdObject)
                || sessionIdObject is not string sessionId)
            {
                return;
            }

            var updated = await _redisExample.UpdateHeartbeatAsync(
                sessionId,
                Context.ConnectionId
            );

            if (!updated)
            {
                Console.WriteLine(
                    $"Heartbeat rejected: {Context.ConnectionId}"
                );

                return;
            }

            Console.WriteLine(
                $"Heartbeat updated: {Context.ConnectionId}"
            );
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

            return await _redisExample.GetSessionWithoutRefreshAsync(hashedToken);
        }
    }
}
