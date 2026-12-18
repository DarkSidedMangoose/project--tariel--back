using ASP.MongoDb.API.Entities;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;
using System.Text.Json;

namespace ASP.MongoDb.API.Services
{
    public class RedisExample
    {
        private readonly IDistributedCache _cache;
        private readonly IConnectionMultiplexer _redis;

        public RedisExample(IDistributedCache cache,IConnectionMultiplexer redis)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _redis = redis ?? throw new ArgumentNullException(nameof(redis));
        }

        // Create a session for a user

        public async Task<List<Session>> GetAllSessionsAsync()
        {
            var sessions = new List<Session>();

            var db = _redis.GetDatabase();

            var endpoint = _redis.GetEndPoints().First();
            var server = _redis.GetServer(endpoint);

            await foreach (var key in server.KeysAsync(
                database: db.Database,
                pattern: "session:*"))
            {
                var json = await _cache.GetStringAsync(key.ToString());

                if (string.IsNullOrEmpty(json))
                    continue;

                var session = JsonSerializer.Deserialize<Session>(json);

                if (session != null)
                {
                    sessions.Add(session);
                }
            }

            return sessions;
        }



        public async Task<Session?> GetSessionWithoutRefreshAsync(
    string sessionId)
        {
            var db = _redis.GetDatabase();

            var json = await db.HashGetAsync(
                $"session:{sessionId}",
                "data"
            );

            if (json.IsNullOrEmpty)
                return null;

            return JsonSerializer.Deserialize<Session>(
                json.ToString()
            );
        }



        public async Task<Session?> GetSessionByToken(string sessionToken)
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

            return JsonSerializer.Deserialize<Session>(json);
        }


        public async Task<bool> DeactivateSessionAsync(string sessionId)
        {
            var db = _redis.GetDatabase();

            const string script = @"
        local json = redis.call('HGET', KEYS[1], 'data')

        if not json then
            return 0
        end

        local session = cjson.decode(json)

        session.IsActive = false

        redis.call(
            'HSET',
            KEYS[1],
            'data',
            cjson.encode(session)
        )

        return 1
    ";

            var result = await db.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            $"session:{sessionId}"
                }
            );

            return (long)result == 1;
        }

        

        public async Task CreateSessionAsync(string userId, string sessionId, TimeSpan? expiration = null)
        {
            if(string.IsNullOrEmpty(userId))
                throw new ArgumentNullException(nameof(userId));

            if (string.IsNullOrEmpty(sessionId))
                throw new ArgumentNullException(nameof(sessionId));

            var options = new DistributedCacheEntryOptions
            {
                SlidingExpiration = TimeSpan.FromMinutes(30),

                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(8)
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

        //რედისის ატომური განახლება ლუას სკრიპტით (თუ ემთხვევა connectionId ძველ ConnectionId-ს და ხოარ გვაქვს race condition-ი)
        public async Task<bool> RemoveConnectionIfMatchesAsync(
    string sessionId,
    string connectionId)
        {
            var db = _redis.GetDatabase();

            const string script = @"
       local json = redis.call('HGET', KEYS[1], 'data')

        if not json then
            return 0
        end

        local session = cjson.decode(json)

        if session.ConnectionId ~= ARGV[1] then
            return 0
        end

        session.ConnectionId = cjson.null

        redis.call(
    'HSET',
    KEYS[1],
    'data',
    cjson.encode(session)
)

        return 1
    ";

            var result = await db.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            $"session:{sessionId}"
                },
                new RedisValue[]
                {
            connectionId
                }
            );

            return (long)result == 1;
        }
        //მსგავს ლუა სკიპტს ვიყენებთ onConnect-ში რათა race condition ავიცილოთ თავიდან.
        public async Task<bool> SetConnectionAsync(
      string sessionId,
      string connectionId,
      DateTime utcNow,
      string georgianTime)
        {
            var db = _redis.GetDatabase();

            const string script = @"
        local json = redis.call('HGET', KEYS[1], 'data')

        if not json then
            return 0
        end

        local session = cjson.decode(json)

        if session.IsActive ~= true then
            return 0
        end

        session.ConnectionId = ARGV[1]
        session.LastActivity = ARGV[2]
        session.LastActivityGeorgiaTime = ARGV[3]
        session.LastHeartbeat = ARGV[2]
        session.LastHeartBeatGeorgianTime = ARGV[3]

        redis.call(
            'HSET',
            KEYS[1],
            'data',
            cjson.encode(session)
        )

        return 1
    ";

            var result = await db.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            $"session:{sessionId}"
                },
                new RedisValue[]
                {
            connectionId,
            utcNow.ToString("O"),
            georgianTime
                }
            );

            return (long)result == 1;
        }
        public async Task<bool> UpdateHeartbeatAsync(
    string sessionId,
    string connectionId)
        {
            var db = _redis.GetDatabase();

            const string script = @"
        local json = redis.call('HGET', KEYS[1], 'data')

        if not json then
            return 0
        end

        local session = cjson.decode(json)

        if session.IsActive ~= true then
            return 0
        end

        if session.ConnectionId ~= ARGV[1] then
            return 0
        end

        session.LastHeartbeat = ARGV[2]

       redis.call(
    'HSET',
    KEYS[1],
    'data',
    cjson.encode(session)
)

        return 1
    ";

            var result = await db.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            $"session:{sessionId}"
                },
                new RedisValue[]
                {
            connectionId,
            DateTime.UtcNow.ToString("O")
                }
            );

            return (long)result == 1;
        }
    }


}


