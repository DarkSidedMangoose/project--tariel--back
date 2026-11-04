using Microsoft.Extensions.Caching.Distributed;

namespace ASP.MongoDb.API.Services
{
    public class RedisExample
    {
        private readonly IDistributedCache _cache;

        public RedisExample(IDistributedCache cache)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        }

        // Create a session for a user
       public async Task CreateSessionAsync(string userId, string sessionId, TimeSpan? expiration = null)
        {
            if(string.IsNullOrEmpty(userId))
                throw new ArgumentNullException(nameof(userId));

            if (string.IsNullOrEmpty(sessionId))
                throw new ArgumentNullException(nameof(sessionId));

            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiration ?? TimeSpan.FromMinutes(30)
            };

            await _cache.SetStringAsync(sessionId, userId, options);
            Console.WriteLine($"Session created for user {userId} with session ID {sessionId}");

        }

        public async Task<string?> GetUserIdBySessionToken(string sessionToken)
        {
            if(string.IsNullOrEmpty(sessionToken))
            {
                throw new ArgumentNullException(nameof(sessionToken));
            }

            return await _cache.GetStringAsync($"session:{sessionToken}"); 

        }

        public async Task RemoveSessionAsync(string sessionToken)
        {
            if (string.IsNullOrEmpty(sessionToken))
                throw new ArgumentNullException(nameof(sessionToken));

            // თუ შენ sessionToken-ს ინახავ "session:{token}" ფორმატით,
            // მაშინ აქაც იგივე key უნდა გამოიყენო
            await _cache.RemoveAsync($"session:{sessionToken}");
            Console.WriteLine($"Session removed for token {sessionToken}");
        }


        public async Task<int> IncrementAsync(string key, TimeSpan? expiry = null)
        {
            var current = await _cache.GetStringAsync(key);
            int count = string.IsNullOrEmpty(current) ? 0 : int.Parse(current);
            count++;

            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = expiry ?? TimeSpan.FromMinutes(1)
            };

            await _cache.SetStringAsync(key, count.ToString(), options);
            return count;
        }

        public async Task<bool> ExistsAsync(string key)
        {
            var value = await _cache.GetStringAsync(key);
            return !string.IsNullOrEmpty(value);
        }

        public async Task SetLockoutAsync(string username, TimeSpan duration)
        {
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = duration
            };
            await _cache.SetStringAsync($"lockout:{username}", "true", options);
        }

    }

}


