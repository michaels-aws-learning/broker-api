namespace Mallient.Common.Secrets
{
    public interface ISecretsProvider<T>
    {
        Task<T> GetAsync();
    }
}
