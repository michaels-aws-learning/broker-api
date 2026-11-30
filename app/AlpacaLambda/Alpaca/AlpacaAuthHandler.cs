using Mallient.Common.Alpaca;

namespace AlpacaLambda.Alpaca;

/// <summary>Adds the Broker API bearer token to every request. See <see cref="AlpacaBearerAuthHandler"/>.</summary>
public sealed class AlpacaAuthHandler(IAlpacaTokenProvider tokens) : AlpacaBearerAuthHandler(tokens);
