namespace AccountsLambda.Secrets
{
    public interface ISecretsProvider<T>
    {
        Task<T> GetAsync();
    }
}
