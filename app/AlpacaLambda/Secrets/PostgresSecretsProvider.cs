using Mallient.Common.Secrets;
using AccountsLambda.Types;

namespace AccountsLambda.Secrets
{
    public class PostgresSecretsProvider : ISecretsProvider<PostgreSQLSecrets>
    {
        private readonly GetSecrets<PostgreSQLSecrets> _secrets;

        public PostgresSecretsProvider()
        {
            _secrets = new GetSecrets<PostgreSQLSecrets>();
        }

        // TODO : Update to use proper secret name for specific environment
        public Task<PostgreSQLSecrets> GetAsync()
            => _secrets.GetSecret("MFDBCredentialsdev1FE5E52A-oO5TD0rP1dIW", "us-east-1");
    }
}
