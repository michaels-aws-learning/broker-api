using Mallient.Common.Secrets;
using AccountsLambda.Types;

namespace AccountsLambda.Secrets
{
    public class PersonaSecretsProvider : ISecretsProvider<PersonaSecrets>
    {
        private readonly GetSecrets<PersonaSecrets> _secrets;
        public PersonaSecretsProvider()
        {
            _secrets = new GetSecrets<PersonaSecrets>();
        }
        public Task<PersonaSecrets> GetAsync()
            => _secrets.GetSecret("PersonaSecrets", "us-east-1");
    }
}
