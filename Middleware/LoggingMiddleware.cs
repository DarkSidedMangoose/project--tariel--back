using ASP.MongoDb.API.Services;
using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Middleware
{
    public class LoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly RedisExample _redisExample;


        public LoggingMiddleware(RequestDelegate next, RedisExample redisExample)
        {
            _next = next;
            _redisExample = redisExample;
        }

        public async Task InvokeAsync(HttpContext context, LogService logService)
        {
            var sessionToken = context.Request.Cookies["session-token"];
            var userId = "anonimous"; 
            if (sessionToken != null)
            {
            var hashedToken = TokenHelper.HashedThings(sessionToken);

             userId = await _redisExample.GetUserIdBySessionToken(hashedToken);
            }


            var ip = context.Connection.RemoteIpAddress?.ToString();
            var path = context.Request.Path.Value; // "/api/auth/login"

            // გაყოფა "/"
            var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);

            // ბოლო ორი სეგმენტის ამოღება
            var lastTwo = string.Join("/", segments.Skip(Math.Max(0, segments.Length - 2)));

            // prepend "/" რომ ფორმატი შენარჩუნდეს
            var result = "/" + lastTwo;



            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var proc = System.Diagnostics.Process.GetCurrentProcess();
            var cpuStartString = $"{proc.TotalProcessorTime} ms"; // დასაწყისში
            var cpuStart = proc.TotalProcessorTime; // დასაწყისში
            var ramStart = $"{proc.WorkingSet64 / 1024 / 1024} MB"; // RAM snapshot დასაწყისში
            try
            {
                // Request დაწყების ლოგი

                await logService.WriteLogAsync("RequestStart", userId, "-", $"{result}", ip, "Info", ramStart, cpuStartString);

                await _next(context);

                stopwatch.Stop();
                var elapsedMs = stopwatch.ElapsedMilliseconds;

               
                var ramUsage = $"{proc.WorkingSet64 / 1024 / 1024} MB";
                

                var cpuEnd = proc.TotalProcessorTime;
                var cpuUsed = $"{(cpuEnd - cpuStart).TotalMilliseconds} ms";


                // წარმატებული დასრულების ლოგი
                await logService.WriteLogAsync("RequestEnd", userId, "-", $"{result}-{elapsedMs}", ip, "Success",ramUsage, cpuUsed);
            }
            catch (Exception ex)
            {
                // შეცდომის ლოგი
                await logService.WriteLogAsync("RequestError", userId, "-", ex.Message, ip, "Error", null, null);
                throw; // ისევ გადააგდებს exception‑ს
            }
        }
    }
}
