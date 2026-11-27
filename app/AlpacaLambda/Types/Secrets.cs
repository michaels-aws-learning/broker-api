namespace AccountsLambda.Types
{
    public class Secrets
    {
    }

    public class PostgreSQLSecrets
    {
        public string Username { get; set; }
        public string Password { get; set; }
        public string Engine { get; set; }
        public string Port { get; set; }
        public string DbInstanceIdentifier { get; set; }
        public string Host { get; set; }
        public string Dbname { get; set; }
    }

    public class PersonaSecrets
    {
        public string ApiKey { get; set; } = default!;
    }
}
