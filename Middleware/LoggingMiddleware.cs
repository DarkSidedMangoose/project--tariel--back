using ASP.MongoDb.API.Repository;
using ASP.MongoDb.API.Services;
using static ASP.MongoDb.API.Controllers.TasksController;

namespace ASP.MongoDb.API.Middleware
{
    public class LoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly RedisExample _redisExample;
        private readonly FileLogger _fileLogger;


        public LoggingMiddleware(RequestDelegate next, RedisExample redisExample, IConfiguration configuration)
        {
            _next = next;
            _redisExample = redisExample;
          
            _fileLogger = new FileLogger(configuration, "middleware");
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var sessionToken = context.Request.Cookies["session-token"];
            var userId = "anonymous";

            if (!string.IsNullOrEmpty(sessionToken))
            {
                var hashedToken =
                    TokenHelper.HashedThings(sessionToken);

                var session =
                    await _redisExample
                        .GetSessionByToken(hashedToken);

                if (session != null &&
                    session.IsActive)
                {
                    userId = session.UserId;
                }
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


                await _fileLogger.WriteLogAsync("INFO", $"{userId}--{ip}--{path}--{ramStart}--{cpuStart}", "MiddleWare") ;

                await _next(context);

                stopwatch.Stop();
                var elapsedMs = stopwatch.ElapsedMilliseconds;

               
                var ramUsage = $"{proc.WorkingSet64 / 1024 / 1024} MB";
                

                var cpuEnd = proc.TotalProcessorTime;
                var cpuUsed = $"{(cpuEnd - cpuStart).TotalMilliseconds} ms";


                // წარმატებული დასრულების ლოგი
                await _fileLogger.WriteLogAsync("SUCCESS", $"{userId}--{ip}--{path}--{ramUsage}-{cpuUsed}", "MiddleWare");

            }
            catch (Exception ex)
            {
                // შეცდომის ლოგი
                await _fileLogger.WriteLogAsync("Error", $"{userId}--{ip}--{path}", "MiddleWare");

                throw; // ისევ გადააგდებს exception‑ს
            }
        }
    }
}
