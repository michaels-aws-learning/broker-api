using StackExchange.Redis;

namespace AccountsLambda.Redis
{
    public sealed class RedisConnectionFactory : IDisposable
    {
        private readonly Lazy<ConnectionMultiplexer> _connection;

        public RedisConnectionFactory(RedisOptions options)
        {
            _connection = new Lazy<ConnectionMultiplexer>(() =>
            {
                var config = new ConfigurationOptions
                {
                    EndPoints = { { options.Host, options.Port } },
                    Password = options.Password,
                    User = options.Username,
                };

                return ConnectionMultiplexer.Connect(config);
            });
        }

        public ConnectionMultiplexer Connection => _connection.Value;

        public IDatabase GetDatabase(int db = -1)
            => Connection.GetDatabase(db);

        public ISubscriber GetSubscriber()
            => Connection.GetSubscriber();

        public void Dispose()
        {
            if (_connection.IsValueCreated)
                _connection.Value.Dispose();
        }
    }
}
