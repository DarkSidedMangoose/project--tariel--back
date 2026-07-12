using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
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

        public NotificationHub(IDistributedCache cache, IUserRepository userRepository, ISessionRepository sessionRepository)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _userRepository = userRepository;
            _sessionRepository = sessionRepository;
        }

        // Called when a client connects
        public override async Task OnConnectedAsync()
        {
            var userId = await UserId();
            if (userId == null) return;

            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return;

            if (user.role != null && user.role == "Admin")
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, "Admins");
            }

            var allSession = await _sessionRepository.GetAllAsync();
            var lastDayOfSessions = allSession?.LastOrDefault();

            DateTime utcNow = DateTime.UtcNow;
            var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
            var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);

            var newUserSessionRecord = new CurrentDaySessionForUser
            {
                Date = georgianNow,
                whenConnected = georgianNow.ToString("HH:mm:ss"),
                whenDisconnected = string.Empty,
                status = true,
                connectionId = Context.ConnectionId
            };

            if (lastDayOfSessions != null && utcNow.Date == lastDayOfSessions.day.Date)
            {
                var userSession = lastDayOfSessions.CurrentDaySessions
                    .FirstOrDefault(x => x.userId == userId);

                if (userSession != null)
                {
                    userSession.userSessions.Add(newUserSessionRecord);
                }
                else
                {
                    var newUserSession = new CurrentDaySession
                    {
                        userId = userId,
                        userSessions = new List<CurrentDaySessionForUser> { newUserSessionRecord }
                    };
                    lastDayOfSessions.CurrentDaySessions.Add(newUserSession);
                }

                await _sessionRepository.UpdateAsync(lastDayOfSessions.id, lastDayOfSessions);
            }
            else
            {
                var newSession = new Session
                {
                    day = utcNow.Date,
                    CurrentDaySessions = new List<CurrentDaySession>
                    {
                        new CurrentDaySession
                        {
                            userId = userId,
                            userSessions = new List<CurrentDaySessionForUser> { newUserSessionRecord }
                        }
                    }
                };

                await _sessionRepository.CreateAsync(newSession);
            }

            UserConnections[userId] = Context.ConnectionId;
            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;

            Console.WriteLine($"User Connected: {userId}, ConnectionId: {Context.ConnectionId}");
            await base.OnConnectedAsync();
        }

        // Called when a client disconnects
        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = await UserId();
            if (string.IsNullOrEmpty(userId))
            {
                Console.WriteLine("User ID could not be retrieved during disconnection.");
                await base.OnDisconnectedAsync(exception);
                return;
            }

            UserConnections.TryRemove(userId, out _);
            HeartbeatTracker.TryRemove(Context.ConnectionId, out _);

            var allSession = await _sessionRepository.GetAllAsync();
            var lastDayOfSessions = allSession?.LastOrDefault();

            if (lastDayOfSessions != null)
            {
                var userSession = lastDayOfSessions.CurrentDaySessions
                    .FirstOrDefault(x => x.userId == userId);

                if (userSession != null)
                {
                    var sessionRecord = userSession.userSessions
                        .FirstOrDefault(s => s.connectionId == Context.ConnectionId);

                    if (sessionRecord != null)
                    {
                        var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
                        var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgianTimeZone);

                        sessionRecord.whenDisconnected = georgianNow.ToString("HH:mm:ss");
                        sessionRecord.status = false;

                        await _sessionRepository.UpdateAsync(lastDayOfSessions.id, lastDayOfSessions);
                    }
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
        public Task Pong()
        {
            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;
            Console.WriteLine($"Pong received from {Context.ConnectionId}");
            return Task.CompletedTask;
        }

        // Expose active connections for HeartbeatService
        public static IReadOnlyDictionary<string, DateTime> GetActiveConnections()
        {
            return HeartbeatTracker;
        }

        // Resolve userId from session-token
        public async Task<string?> UserId()
        {
            var sessionToken = Context.GetHttpContext()?.Request.Cookies["session-token"];
            if (string.IsNullOrEmpty(sessionToken)) return null;

            var inputHash = TokenHelper.HashedThings(sessionToken);
            var userId = await _cache.GetStringAsync($"session:{inputHash}");
            return string.IsNullOrEmpty(userId) ? null : userId;
        }
    }
}
