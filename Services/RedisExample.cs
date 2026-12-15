using Microsoft.Extensions.Caching.Distributed;
using System.Text.Json;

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

        public async Task<SessionInfo?> GetSessionByToken(string sessionToken)
        {
            if (string.IsNullOrEmpty(sessionToken))
            {
                throw new ArgumentNullException(nameof(sessionToken));
            }

            var json = await _cache.GetStringAsync($"session:{sessionToken}");

            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SessionInfo>(json);
        }

        public async Task UpdateSession(
            string sessionToken,
            SessionInfo session,
            TimeSpan? expiration = null)
            {
                var options = new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow =
                        expiration ?? TimeSpan.FromMinutes(30)
                };

                var json = JsonSerializer.Serialize(session);

                await _cache.SetStringAsync(
                    $"session:{sessionToken}",
                    json,
                    options);
        }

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
            var session = await GetSessionByToken(sessionToken);

            return session?.UserId;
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

        public async Task<bool> IsSessionActive(
        string hashedToken)
        {
            var session =
                await GetSessionByToken(hashedToken);

            return session != null &&
                   session.IsActive;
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


