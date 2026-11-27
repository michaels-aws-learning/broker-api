namespace AccountsLambda.Redis
{
    public interface ICacheService
    {
        Task SetAsync<T>(
            string key,
            T value,
            TimeSpan? ttl = null);
        Task<T?> GetAsync<T>(string key);
        Task<bool> RemoveAsync(string key);

        Task PublishAsync(string channel, string message);
        Task SubscribeAsync(string channel, Action<string> handler, CancellationToken ct = default);

        Task AddToSetAsync(string key, string value);
        Task RemoveFromSetAsync(string key, string value);
        Task<List<string>> GetSetMembersAsync(string key);
    }
}
