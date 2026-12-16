using ASP.MongoDb.API.Entities;
using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using ASP.MongoDb.API.SignalIR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using static ASP.MongoDb.API.Controllers.TasksController;

public class HeartbeatService : BackgroundService
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IServiceScopeFactory _scopeFactory;

    // Timeout — რამდენი ხანი თუ არ მოვიდა Pong, offline-ად ჩავთვალოთ
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromMinutes(2);

    // რამდენ ხანში ერთხელ გავაგზავნოთ Ping
    private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(30);

    public HeartbeatService(
        IHubContext<NotificationHub> hubContext,
        IServiceScopeFactory scopeFactory)
    {
        _hubContext = hubContext;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 1. ყველა კლიენტს ვუგზავნით Ping-ს
                Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss}] Ping sent to all clients");
                await _hubContext.Clients.All.SendAsync("Ping", cancellationToken: stoppingToken);

                // 2. ვამოწმებთ ვის აქვს ძველი LastHeartbeat
                await CheckInactiveSessionsAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"HeartbeatService error: {ex.Message}");
            }

            // 3. ველოდებით შემდეგ ციკლს
            await Task.Delay(PingInterval, stoppingToken);
        }
    }

    private async Task CheckInactiveSessionsAsync()
    {
        using var scope = _scopeFactory.CreateScope();

        var redisExample = scope.ServiceProvider
            .GetRequiredService<RedisExample>();
        var sessionRepository = scope.ServiceProvider.GetRequiredService<ISessionRepository>();

        var sessions = await redisExample.GetAllSessionsAsync();

        var georgianTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tbilisi");
        var utcNow = DateTime.UtcNow;
        var georgianNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, georgianTimeZone);
        var georgianToday = georgianNow.Date;

        var dayKey = georgianNow.ToString("yyyy-MM-dd");



        var time = georgianNow.ToString("HH:mm:ss");


        foreach (var session in sessions)
        {
            if(session.IsActive == false)
            {
                var mongoSession = await sessionRepository.GetBySessionIdAsync(session.SessionId);
                if(mongoSession != null)
                {
                    mongoSession.IsActive = false;
                    await sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                }
               
                await redisExample.RemoveSessionAsync(session.SessionId);
            }
            else
            {



            var timeDifference = utcNow - session.LastHeartbeat;
            if (session.ConnectionId == null &&
       timeDifference > HeartbeatTimeout)
            {

                    var mongoSession = await sessionRepository.GetBySessionIdAsync(session.SessionId);
                    if (mongoSession != null)
                    {
                        mongoSession.IsActive = false;
                        await sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                    }

                    await redisExample.RemoveSessionAsync(session.SessionId);
                } else if(timeDifference > HeartbeatTimeout)
            {
                    var mongoSession = await sessionRepository.GetBySessionIdAsync(session.SessionId);
                    if (mongoSession != null)
                    {
                        mongoSession.IsActive = false;
                        await sessionRepository.UpdateAsync(mongoSession.id, mongoSession);
                    }

                    await redisExample.RemoveSessionAsync(session.SessionId);

                }

            }


        }
    }

        }