using Amazon;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;

namespace AccountsLambda.Secrets
{
    public class GetSecrets<T>
    {
        public async Task<T> GetSecret(string secretName, string region)
        {
            IAmazonSecretsManager client = new AmazonSecretsManagerClient(RegionEndpoint.GetBySystemName(region));
            GetSecretValueRequest request = new GetSecretValueRequest
            {
                SecretId = secretName,
                VersionStage = "AWSCURRENT", // VersionStage defaults to AWSCURRENT if unspecified.
            };

            var response = await client.GetSecretValueAsync(request);

            string secret = response.SecretString;
            var dbSecret = Newtonsoft.Json.JsonConvert.DeserializeObject<T>(secret);

            return dbSecret;
        }
    }
}
