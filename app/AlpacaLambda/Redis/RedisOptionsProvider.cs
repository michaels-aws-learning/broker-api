using Mallient.Common.Secrets;
using AccountsLambda.Secrets;

namespace AccountsLambda.Redis
{
    public class RedisOptionsProvider : IRedisOptionsProvider
    {
        private readonly IServiceProvider _serviceProvider;
        private RedisOptions? _cached;

        public RedisOptionsProvider(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public RedisOptions Get()
        {
            if (_cached != null)
                return _cached;

            using var scope = _serviceProvider.CreateScope();
            var secrets = scope.ServiceProvider
                .GetRequiredService<ISecretsProvider<RedisOptions>>();

            _cached = secrets.GetAsync().GetAwaiter().GetResult();
            return _cached;
        }
    }
}
