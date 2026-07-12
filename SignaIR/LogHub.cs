//using Microsoft.AspNetCore.SignalR;
//using System.Collections.Concurrent;

//namespace ASP.MongoDb.API.SignalIR
//{
//    public class LogHub : Hub
//    {
//        private static readonly ConcurrentDictionary<string, DateTime> HeartbeatTracker = new();

//        public override async Task OnConnectedAsync()
//        {
//            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;
//            await base.OnConnectedAsync();
//        }

//        public override async Task OnDisconnectedAsync(Exception? exception)
//        {
//            Console.WriteLine($"Context.ConnectionId::::::::::: {Context.ConnectionId}");
//            HeartbeatTracker.TryRemove(Context.ConnectionId, out _);
//            await base.OnDisconnectedAsync(exception);
//        }

//        public Task Pong()
//        {
//            HeartbeatTracker[Context.ConnectionId] = DateTime.UtcNow;
//            return Task.CompletedTask;
//        }

//        public static IReadOnlyDictionary<string, DateTime> GetActiveConnections()
//        {
//            return HeartbeatTracker;
//        }
//    }
//}
