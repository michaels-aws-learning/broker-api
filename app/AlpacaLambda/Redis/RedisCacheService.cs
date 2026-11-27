using System.Text.Json;
using StackExchange.Redis;

namespace AccountsLambda.Redis
{
    public sealed class RedisCacheService : ICacheService
    {
        private readonly IDatabase _db;
        private readonly ISubscriber _subscriber;
        private static readonly TimeSpan CircuitOpenDuration = TimeSpan.FromSeconds(30);
        private static readonly RedisCircuitState _circuit = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public RedisCacheService(RedisConnectionFactory factory)
        {
            _db = factory.GetDatabase();
            _subscriber = factory.GetSubscriber();
        }

        public async Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? ttl = null)
        {
            if (_circuit.IsOpen)
                return;

            try
            {
                var payload = JsonSerializer.Serialize(value, JsonOptions);

                await _db.StringSetAsync(
                    key,
                    payload,
                    ttl,
                    When.Always,
                    CommandFlags.FireAndForget);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Redis SET failed, bypassing cache: {ex.Message}");

                _circuit.DisabledUntilUtc =
                    DateTime.UtcNow.Add(CircuitOpenDuration);
            }
        }

        public async Task<T?> GetAsync<T>(string key)
        {
            if (_circuit.IsOpen)
                return default;

            try
            {
                var value = await _db.StringGetAsync(key);

                if (!value.HasValue)
                    return default;

                return JsonSerializer.Deserialize<T>((string)value!, JsonOptions);
            }
            catch (Exception ex)
            {
                _circuit.DisabledUntilUtc =
                    DateTime.UtcNow.Add(CircuitOpenDuration);

                return default;
            }
        }

        public Task<bool> RemoveAsync(string key)
            => _db.KeyDeleteAsync(key);

        public async Task PublishAsync(string channel, string message)
        {
            if (_circuit.IsOpen)
                return;

            try
            {
                await _subscriber.PublishAsync(RedisChannel.Literal(channel), message);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Redis PUBLISH failed: {ex.Message}");
                _circuit.DisabledUntilUtc = DateTime.UtcNow.Add(CircuitOpenDuration);
            }
        }

        public async Task SubscribeAsync(string channel, Action<string> handler, CancellationToken ct = default)
        {
            var redisChannel = RedisChannel.Literal(channel);
            var queue = await _subscriber.SubscribeAsync(redisChannel);

            queue.OnMessage(msg =>
            {
                if (msg.Message.HasValue)
                    handler(msg.Message!);
            });

            // Block until the client disconnects, then unsubscribe
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException) { }
            finally
            {
                await queue.UnsubscribeAsync();
            }
        }

        public async Task AddToSetAsync(string key, string value)
        {
            if (_circuit.IsOpen) return;
            try
            {
                await _db.SetAddAsync(key, value);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Redis SADD failed: {ex.Message}");
                _circuit.DisabledUntilUtc = DateTime.UtcNow.Add(CircuitOpenDuration);
            }
        }

        public async Task RemoveFromSetAsync(string key, string value)
        {
            if (_circuit.IsOpen) return;
            try
            {
                await _db.SetRemoveAsync(key, value);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Redis SREM failed: {ex.Message}");
                _circuit.DisabledUntilUtc = DateTime.UtcNow.Add(CircuitOpenDuration);
            }
        }

        public async Task<List<string>> GetSetMembersAsync(string key)
        {
            if (_circuit.IsOpen) return new List<string>();
            try
            {
                var members = await _db.SetMembersAsync(key);
                return members.Select(m => m.ToString()).ToList();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Redis SMEMBERS failed: {ex.Message}");
                _circuit.DisabledUntilUtc = DateTime.UtcNow.Add(CircuitOpenDuration);
                return new List<string>();
            }
        }
    }
}
