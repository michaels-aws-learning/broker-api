using Mallient.Common.Secrets;
using AccountsLambda.Redis;

namespace AccountsLambda.Secrets
{
    public class RedisSecretsProvider : ISecretsProvider<RedisOptions>
    {
        private readonly GetSecrets<RedisOptions> _secrets;

        public RedisSecretsProvider()
        {
            _secrets = new GetSecrets<RedisOptions>();
        }

        public Task<RedisOptions> GetAsync()
            => _secrets.GetSecret("mallient-banking-redis", "us-east-1");
    }
}
