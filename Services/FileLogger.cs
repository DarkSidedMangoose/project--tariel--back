namespace ASP.MongoDb.API.Services
{
    public class FileLogger
    {
        private readonly string _logDir;
        private readonly string _appName;
        private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1); // async lock

        public FileLogger(IConfiguration configuration, string appName)
        {
            _logDir = configuration["LogDirectory"];
            _appName = appName;
        }

        public async Task WriteLogAsync(string level, string message, string apiName)
        {
            // საქართველოს დროის ზონა
            var georgiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Georgian Standard Time");
            var georgiaTime = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, georgiaTimeZone);

            // ფაილის path საქართველოს დროით
            var logPath = Path.Combine(_logDir, _appName, $"app-{georgiaTime:yyyy-MM-dd}.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);

            await _semaphore.WaitAsync(); // async lock
            try
            {
                using var fs = new FileStream(
                    logPath,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite // ფაილის გაზიარება
                );

                using var writer = new StreamWriter(fs);
                await writer.WriteLineAsync($"{georgiaTime:o} | {level} | {message} | {apiName}");
            }
            finally
            {
                _semaphore.Release(); // lock გათავისუფლება
            }
        }
    }
}
