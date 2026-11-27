using StackExchange.Redis;

namespace AccountsLambda.Redis
{
    public sealed class RedisOptions
    {
        public string Host { get; init; } = default!;
        public int Port { get; init; }
        public string? Password { get; init; }
        public string Username { get; init; } = default!;
        public bool Ssl { get; init; } = true;
        public int ConnectTimeoutMs { get; init; } = 5000;
        public int SyncTimeoutMs { get; init; } = 5000;
    }
}
