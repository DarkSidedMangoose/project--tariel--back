using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.SignalIR;
using Microsoft.AspNetCore.SignalR;

public class HeartbeatService : BackgroundService
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IServiceScopeFactory _scopeFactory;

    public HeartbeatService(IHubContext<NotificationHub> hubContext, IServiceScopeFactory scopeFactory)
    {
        _hubContext = hubContext;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        //თავიდანვე Ping გავაგზავნოთ
        while (!stoppingToken.IsCancellationRequested)
        {
            Console.WriteLine("ping sent");
            await _hubContext.Clients.All.SendAsync("Ping");

            var now = DateTime.UtcNow;
            foreach (var kvp in NotificationHub.GetActiveConnections())
            {
                // Timeout 5 წუთი, რომ ზედმეტი false disconnect არ მოხდეს
                if ((now - kvp.Value) > TimeSpan.FromMinutes(5))
                {
                    using var scope = _scopeFactory.CreateScope();
                    var sessionRepo = scope.ServiceProvider.GetRequiredService<ISessionRepository>();

                    await MarkConnectionInactive(sessionRepo, kvp.Key);
                }
            }

            // შემდეგი Ping‑ამდე დაველოდოთ 1 წუთს
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }

    private async Task MarkConnectionInactive(ISessionRepository sessionRepository, string connectionId)
    {
        Console.WriteLine($"ConnectionIdInInactive = {connectionId}");

        var today = DateTime.UtcNow.Date;
        var allSession = await sessionRepository.GetAllAsync();
        var todaySession = allSession?.LastOrDefault(s => s.day.Date == today);

        if (todaySession != null)
        {
            foreach (var userSession in todaySession.CurrentDaySessions)
            {
                var sessionRecord = userSession.userSessions
                    .FirstOrDefault(s => s.connectionId == connectionId);

                if (sessionRecord != null)
                {
                    var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
                    var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgianTimeZone);

                    sessionRecord.status = false;
                    sessionRecord.whenDisconnected = georgianNow.ToString("HH:mm:ss");

                    Console.WriteLine($"Updating MongoDB for connection {connectionId}");

                    // ❗ HeartbeatTracker‑იდან წაშლა
                    NotificationHub.RemoveConnection(connectionId);

                    await sessionRepository.UpdateAsync(todaySession.id, todaySession);
                }
            }
        }
    }
}
