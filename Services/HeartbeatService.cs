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
        // Ping ყოველ 30 წამში
        while (!stoppingToken.IsCancellationRequested)
        {
            Console.WriteLine("ping sent");
            await _hubContext.Clients.All.SendAsync("Ping");

            var now = DateTime.UtcNow;
            foreach (var kvp in NotificationHub.GetActiveConnections())
            {
                // Timeout 2 წუთი
                if ((now - kvp.Value) > TimeSpan.FromMinutes(2))
                {
                    using var scope = _scopeFactory.CreateScope();
                    var sessionRepo = scope.ServiceProvider.GetRequiredService<ISessionRepository>();

                    await MarkConnectionInactive(sessionRepo, kvp.Key);
                }
            }

            // შემდეგი Ping‑ამდე დაველოდოთ 30 წამს
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task MarkConnectionInactive(ISessionRepository sessionRepository, string connectionId)
    {
        Console.WriteLine($"ConnectionIdInInactive = {connectionId}");

        var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
        var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgianTimeZone);
        var todayGeorgianDate = georgianNow.Date;

        var allSession = await sessionRepository.GetAllAsync();
        var todaySession = allSession?.LastOrDefault(s =>
            TimeZoneInfo.ConvertTimeFromUtc(s.day, georgianTimeZone).Date == todayGeorgianDate);

        if (todaySession != null)
        {
            var userSession = todaySession.CurrentDaySessions
                .FirstOrDefault(s => s.connectionId == connectionId);

            if (userSession != null)
            {
                userSession.status = false;
                userSession.whenDisconnected = georgianNow.ToString("HH:mm:ss");

                Console.WriteLine($"Updating MongoDB for connection {connectionId}");

                NotificationHub.RemoveConnection(connectionId);

                await sessionRepository.UpdateAsync(todaySession.id, todaySession);

                // ❗ აქაც ვაგზავნით Admin ჯგუფში
                await _hubContext.Clients.Group("Admins").SendAsync("UsersUpdate");
            }
        }
    }
}
