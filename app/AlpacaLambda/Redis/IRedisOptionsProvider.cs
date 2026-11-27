namespace AccountsLambda.Redis
{
    public interface IRedisOptionsProvider
    {
        RedisOptions Get();
    }
}
