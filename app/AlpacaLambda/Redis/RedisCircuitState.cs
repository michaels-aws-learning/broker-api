namespace AccountsLambda.Redis
{
    public sealed class RedisCircuitState
    {
        public DateTime? DisabledUntilUtc { get; set; }

        public bool IsOpen =>
            DisabledUntilUtc.HasValue &&
            DisabledUntilUtc.Value > DateTime.UtcNow;
    }
}
