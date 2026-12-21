using ASP.MongoDb.API.Entities;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;
using System.Text.Json;
using static ASP.MongoDb.API.Controllers.AuthController;

namespace ASP.MongoDb.API.Services
{
    public class RedisExample
    {
        private readonly IDistributedCache _cache;
        private readonly IConnectionMultiplexer _redis;
        private readonly IDatabase _database;

        public RedisExample(IDistributedCache cache,IConnectionMultiplexer redis, IDatabase database)
        {
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _redis = redis ?? throw new ArgumentNullException(nameof(redis));
            _database = database ?? throw new ArgumentNullException(nameof(database));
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

        public async Task RemoveMfaAsync(string mfaHash)
        {
            if (string.IsNullOrEmpty(mfaHash))
                throw new ArgumentNullException(nameof(mfaHash));

            
            await _cache.RemoveAsync($"mfa:{mfaHash}");
            Console.WriteLine($"Mfa removed for {mfaHash}");
        }

        
             public async Task RemoveCooldownAsync(string mfaHash)
        {
            if (string.IsNullOrEmpty(mfaHash))
                throw new ArgumentNullException(nameof(mfaHash));


            await _cache.RemoveAsync($"cooldown:{mfaHash}");
            Console.WriteLine($"Mfa removed for {mfaHash}");
        }

        //cooldown შექმნის და შემოწმების თუ არსებობს მაგის ფუნქცია
        public async Task<bool> CreateCooldownAsync(string sessionId)
        {
            var cooldownKey = $"cooldown:{sessionId}";

            return await _database.StringSetAsync(
                cooldownKey,
                "1",
                TimeSpan.FromMinutes(2),
                When.NotExists
            );
        }





        public async Task<int> TryResendMfaAsync(
            string hashedSessionId,
            string newHashedOtp,
            int remainingAttempts)
        {
            var redisKey = $"mfa:{hashedSessionId}";
            var cooldownKey = $"cooldown:{hashedSessionId}";

            // 3 წუთის შემდეგი დრო .NET Ticks ფორმატში
            long absoluteExpirationTicks =
                DateTimeOffset.UtcNow.AddMinutes(3).Ticks;

            const string script = @"
        -- 1. Check cooldown first
        if redis.call('EXISTS', KEYS[2]) == 1 then
            return 0
        end

        -- 2. Check MFA session
        if redis.call('EXISTS', KEYS[1]) == 0 then
            return -1
        end

        -- 3. Check Hash type
        local keyType = redis.call('TYPE', KEYS[1]).ok

        if keyType ~= 'hash' then
            return -2
        end

        -- 4. Get actual IDistributedCache data
        local mfaData = redis.call('HGET', KEYS[1], 'data')

        if not mfaData then
            return -3
        end

        -- 5. Decode JSON
        local data = cjson.decode(mfaData)

        -- 6. Update actual JSON properties
        data.HashedOtp = ARGV[1]
        data.RemainingAttempts = tonumber(ARGV[2])

        -- 7. Save updated JSON into data field
        redis.call(
            'HSET',
            KEYS[1],
            'data',
            cjson.encode(data)
        )

        -- 8. Update absolute expiration metadata
        redis.call(
            'HSET',
            KEYS[1],
            'absexp',
            ARGV[3]
        )

        -- 9. Remove old fields created by previous script
        redis.call(
            'HDEL',
            KEYS[1],
            'HashedOtp',
            'RemainingAttempts'
        )

        -- 10. Set Redis expiration to 3 minutes
        redis.call('EXPIRE', KEYS[1], 180)

        -- 11. Create cooldown for 2 minutes
        redis.call(
            'SET',
            KEYS[2],
            '1',
            'EX',
            120
        )

        return 1
    ";

            var result = await _database.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            redisKey,
            cooldownKey
                },
                new RedisValue[]
                {
            newHashedOtp,
            remainingAttempts,
            absoluteExpirationTicks
                }
            );

            return (int)result;
        }


        //გაგება cooldown კიდევ რამდენ წამს გრძელდება.
        public async Task<TimeSpan?> GetCooldownTtlAsync(string sessionId)
        {
            var cooldownKey = $"cooldown:{sessionId}";

            return await _database.KeyTimeToLiveAsync(cooldownKey);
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


        //mfa კოდის არასწორად შემთხვევაში ვაკლებთ -1 კოდის მცდელობების რაოდენობას, ხოლო თუ 0-ს გაუტოლდა მაშინ საერთოდ ვშლით რედისიდან

        public async Task<int> DecrementMfaAttemptsAsync(string hashedSessionId)
        {
            var db = _redis.GetDatabase();

            const string script = @"
        local json = redis.call('HGET', KEYS[1], 'data')

        if not json then
            return -1
        end

        local mfa = cjson.decode(json)

        if not mfa.RemainingAttempts then
            return -1
        end

        local attempts = tonumber(mfa.RemainingAttempts)

        if attempts <= 1 then
            redis.call('DEL', KEYS[1])
            redis.call('DEL', KEYS[2])
            return 0
        end

        mfa.RemainingAttempts = attempts - 1

        redis.call(
            'HSET',
            KEYS[1],
            'data',
            cjson.encode(mfa)
        )

        return mfa.RemainingAttempts
    ";

            var result = await db.ScriptEvaluateAsync(
                script,
                new RedisKey[]
                {
            $"mfa:{hashedSessionId}",
            $"cooldown:{hashedSessionId}"
                }
            );

            return (int)result;
        }

        //ჰაშედ otp-ის წამოღება
        public async Task<string?> GetMfaOtpHashAsync(string hashedSessionId)
        {
            var db = _redis.GetDatabase();

            var json = await db.HashGetAsync(
                $"mfa:{hashedSessionId}",
                "data"
            );

            if (json.IsNullOrEmpty)
                return null;

            var mfaData = JsonSerializer.Deserialize<MfaSessionData>(
                json.ToString()
            );

            return mfaData?.HashedOtp;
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


        public async Task<int> RevokeAllUserSessionsAsync(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                throw new ArgumentException(
                    "UserId აუცილებელია",
                    nameof(userId)
                );

            var sessions = await GetAllSessionsAsync();

            var userSessions = sessions
                .Where(s => s.UserId == userId && s.IsActive)
                .ToList();

            int revokedCount = 0;

            foreach (var session in userSessions)
            {
                if (string.IsNullOrEmpty(session.SessionId))
                    continue;

                var revoked =
                    await DeactivateSessionAsync(session.SessionId);

                if (revoked)
                    revokedCount++;
            }

            return revokedCount;
        }
        public async Task<List<string>> GetUserConnectionIdsAsync(string userId)
        {
            var sessions = await GetAllSessionsAsync();

            return sessions
                .Where(s =>
                    s.UserId == userId &&
                    s.IsActive &&
                    !string.IsNullOrEmpty(s.ConnectionId))
                .Select(s => s.ConnectionId!)
                .Distinct()
                .ToList();
        }

    }





}


