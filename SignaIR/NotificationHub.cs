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

            Console.WriteLine("onConnected fired");
            var session = await GetSession();

            if (session != null)
            {
                session.ConnectionId = Context.ConnectionId;
                session.LastActivity = DateTime.UtcNow;
                session.LastHeartbeat = DateTime.UtcNow;

                await _redisExample.UpdateSession(
                    session.SessionId,
                    session
                );
            }

            var userId = await UserId();

            if (userId == null)
            {
                await base.OnConnectedAsync();
                return;
            }
           

            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                await base.OnConnectedAsync();
                return;
            }

            if (user.role != null && user.role == "Admin")
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, "Admins");
            }

            // Georgian time
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
            var utcNow = DateTime.UtcNow;
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);
            var georgianToday = georgianNow.Date;

            var allSession = await _sessionRepository.GetAllAsync();
            var lastDayOfSessions = allSession?.LastOrDefault();

            if (lastDayOfSessions != null)
            {
                var georgianLastDay = TimeZoneInfo.ConvertTimeFromUtc(lastDayOfSessions.day, georgianTimeZone).Date;

                if (georgianToday == georgianLastDay)
                {
                    var userSession = lastDayOfSessions.CurrentDaySessions
                        .FirstOrDefault(x => x.userId == userId);

                    if (userSession != null)
                    {
                        // მხოლოდ მაშინ გავაგზავნოთ forceLogout, 
                        // თუ ძველი connectionId განსხვავებულია ახლანდელისგან
                        //if (userSession.status == true &&
                        //    userSession.connectionId != Context.ConnectionId)
                        //{
                        //    await Clients.Client(userSession.connectionId)
                        //        .SendAsync("forceLogout");
                        //}

                        // განახლება
                        userSession.connectionId = Context.ConnectionId;
                        userSession.whenConnected = georgianNow.ToString("HH:mm:ss");
                        userSession.whenDisconnected = string.Empty;
                        userSession.status = true;
                    }
                    else
                    {
                        var newUserSession = new CurrentDaySession
                        {
                            userId = userId,
                            userName = user.fullname,
                            connectionId = Context.ConnectionId,
                            whenConnected = georgianNow.ToString("HH:mm:ss"),
                            whenDisconnected = string.Empty,
                            status = true
                        };
                        lastDayOfSessions.CurrentDaySessions.Add(newUserSession);
                    }

                    await _sessionRepository.UpdateAsync(lastDayOfSessions.id, lastDayOfSessions);
                    await Clients.Group("Admins").SendAsync("UsersUpdate");
                }
                else
                {
                    // New day
                    var newSession = new Session
                    {
                        day = georgianToday,
                        CurrentDaySessions = new List<CurrentDaySession>
                {
                    new CurrentDaySession
                    {
                        userId = userId,
                        userName = user.fullname,
                        connectionId = Context.ConnectionId,
                        whenConnected = georgianNow.ToString("HH:mm:ss"),
                        whenDisconnected = string.Empty,
                        status = true
                    }
                }
                    };

                    await _sessionRepository.CreateAsync(newSession);
                    await Clients.Group("Admins").SendAsync("UsersUpdate");
                }
            }
            else
            {
                // First session ever
                var newSession = new Session
                {
                    day = georgianToday,
                    CurrentDaySessions = new List<CurrentDaySession>
            {
                new CurrentDaySession
                {
                    userId = userId,
                    userName = user.fullname,
                    connectionId = Context.ConnectionId,
                    whenConnected = georgianNow.ToString("HH:mm:ss"),
                    whenDisconnected = string.Empty,
                    status = true
                }
            }
                };

                await _sessionRepository.CreateAsync(newSession);
                await Clients.Group("Admins").SendAsync("UsersUpdate");
            }

            UserConnections[userId] = Context.ConnectionId;
            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;

            Console.WriteLine($"User Connected: {userId}, ConnectionId: {Context.ConnectionId}");
            await base.OnConnectedAsync();
        }
        // Called when a client disconnects
        public override async Task OnDisconnectedAsync(Exception? exception)
{
            var session = await GetSession();

            if (session != null)
            {
                session.ConnectionId = null;
                session.LastActivity = DateTime.UtcNow;
                session.LastHeartbeat = DateTime.UtcNow;

                await _redisExample.UpdateSession(
                    session.SessionId,
                    session
                );
            }

            var userId = await UserId();

            if (string.IsNullOrEmpty(userId))
            {
                await base.OnDisconnectedAsync(exception);
                return;
            }
   

    // Remove from trackers
    UserConnections.TryRemove(userId, out _);
    HeartbeatTracker.TryRemove(Context.ConnectionId, out _);

    var allSession = await _sessionRepository.GetAllAsync();
    var lastDayOfSessions = allSession?.LastOrDefault();

    if (lastDayOfSessions != null)
    {
        // მოძებნე კონკრეტული userId‑ის სესია
        var userSession = lastDayOfSessions.CurrentDaySessions
            .FirstOrDefault(x => x.userId == userId && x.connectionId == Context.ConnectionId);

        if (userSession != null)
        {
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgianTimeZone);

            userSession.whenDisconnected = georgianNow.ToString("HH:mm:ss");
            userSession.status = false;

            await _sessionRepository.UpdateAsync(lastDayOfSessions.id, lastDayOfSessions);
            await Clients.Group("Admins").SendAsync("UsersUpdate");
        }
    }

    Console.WriteLine($"User Disconnected: {userId}, ConnectionId: {Context.ConnectionId}");
            await base.OnDisconnectedAsync(exception);
}


        public static void RemoveConnection(string connectionId)
        {
            HeartbeatTracker.TryRemove(connectionId, out _);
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
            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;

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
        public async Task<SessionInfo?> GetSession()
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
