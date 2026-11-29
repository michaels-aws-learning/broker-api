using Amazon;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;

namespace Mallient.Common.Secrets
{
    public class GetSecrets<T>
    {
        public async Task<T> GetSecret(string secretName, string region)
        {
            using IAmazonSecretsManager client = new AmazonSecretsManagerClient(RegionEndpoint.GetBySystemName(region));
            GetSecretValueRequest request = new GetSecretValueRequest
            {
                SecretId = secretName,
                VersionStage = "AWSCURRENT", // VersionStage defaults to AWSCURRENT if unspecified.
            };

            var response = await client.GetSecretValueAsync(request);

            string secret = response.SecretString;
            if (string.IsNullOrWhiteSpace(secret))
                throw new InvalidOperationException($"Secret '{secretName}' has no string value.");

            var value = Newtonsoft.Json.JsonConvert.DeserializeObject<T>(secret);
            if (value == null)
                throw new InvalidOperationException($"Secret '{secretName}' could not be deserialized as {typeof(T).Name}.");

            return value;
        }
    }
}
