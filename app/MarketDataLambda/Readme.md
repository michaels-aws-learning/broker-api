# Alpaca Market Data API service

This Lambda exposes the [Alpaca Market Data API](https://docs.alpaca.markets/reference/stockbars) to our apps.
Every operation is available at `/api` + the Alpaca path, for example:

| This service | Alpaca (`https://data.alpaca.markets`) |
|---|---|
| `GET /api/v2/stocks/bars?symbols=AAPL&timeframe=1Day` | `GET /v2/stocks/bars?symbols=AAPL&timeframe=1Day` |
| `GET /api/v3/stocks/euroctp/bars?sort=asc&page_size=1000` | `GET /v3/stocks/euroctp/bars?sort=asc&page_size=1000` |
| `GET /api/v1beta3/crypto/us/latest/quotes?symbols=BTC/USD` | `GET /v1beta3/crypto/us/latest/quotes?symbols=BTC/USD` |

Query strings, response bodies and status codes are Alpaca's own, so the
[Alpaca reference](https://docs.alpaca.markets/reference/stockbars) is the contract. Errors use the same
problem-details shape as AlpacaLambda (`errorCode`, `traceId`, `requestId`); errors from Alpaca also carry
Alpaca's message in `detail`/`brokerMessage`, plus `brokerCode`, `brokerStatus` and `brokerRequestId`.

### Exposed operations (48)

| Group | Controller | Paths |
|---|---|---|
| Stock | `StocksController` | `/v2/stocks/{bars,quotes,trades,auctions,snapshots}`, `.../latest`, `/v2/stocks/{symbol}/...`, `/v2/stocks/meta/*` |
| Stock v3 | `StocksV3Controller` | `/v3/stocks/{feed}/{bars,quotes,trades,snapshots}`, `/v3/stocks/{feed}/latest/*` |
| Option | `OptionsController` | `/v1beta1/options/*` (bars, trades, latest, snapshots, chain, meta) |
| Crypto | `CryptoController` | `/v1beta3/crypto/{loc}/*` |
| Fixed income | `FixedIncomeController` | `/v1beta1/fixed_income/latest/{prices,quotes}` |
| Logos | `LogosController` | `/v1beta1/logos/{symbol}` (image) |
| Screener | `ScreenerController` | `/v1beta1/screener/stocks/most-actives`, `/v1beta1/screener/{market_type}/movers` |
| News | `NewsController` | `/v1beta1/news` |
| Corporate actions | `CorporateActionsController` | `/v1/corporate-actions` |

The full list is `MarketDataLambda.Tests/MarketDataApiOperations.txt`, generated from Alpaca's spec
(https://docs.alpaca.markets/openapi/market-data-api.json). `MarketDataRouteCoverageTests` fails if a route is
missing, extra, or has no authorization. When Alpaca adds endpoints, refresh that file and add the routes.

### How it works

* Every route requires a valid bearer token (`[TokenAuthorize]`). The caller's token is never sent to Alpaca.
* Request headers forwarded to Alpaca: `Accept` and `End-User-Id` (optional UUID that lets Alpaca report usage
  per end user; not used for auth). Everything else, including `Authorization`, is dropped.
* Alpaca auth depends on `AuthScheme` (it must match the kind of credentials you have):
  * `OAuth` (Broker API OAuth2 client credentials, what our sandbox Broker account and AlpacaLambda use): the shared
    `Mallient.Common.Alpaca.AlpacaOAuthTokenProvider` exchanges the client ID/secret at `AuthUrl` for an access token
    (cached, renewed before expiry), and `AlpacaBearerAuthHandler` sends `Authorization: Bearer <token>`. A 401 drops
    the token and retries once with a fresh one.
  * `Basic` (legacy Broker key/secret): `Authorization: Basic base64(key:secret)`.
  * `Headers` (Trading API keys): `APCA-API-KEY-ID` / `APCA-API-SECRET-KEY`.
* Forwarding, error mapping, authorization and secret loading come from the shared `Mallient.Common` library
  (also used by AlpacaLambda).

### API documentation / Postman

`docs/market-data-api.openapi.json` is an OpenAPI 3.1 document for this service: all 48 operations, with
Alpaca's parameters, response schemas and examples, `/api` paths, and bearer auth (Alpaca's API-key schemes are removed).

* **Postman:** Import → select the file → "Generate collection from imported APIs". Set the `baseUrl`
  collection variable (local default `https://localhost:59035`, or the MarketData API Gateway URL including the stage) and
  put your token in the collection's Authorization tab (Bearer Token). The token must be an Auth0 access token
  requested with the API's audience (see `AUDIENCE`); an encrypted (JWE) token is rejected.
* **Swagger UI:** run the app locally (`dotnet run` in `MarketDataLambda`, or F5 in Visual Studio) and open
  https://localhost:59035/swagger. Only available in the Development environment.
* **Regenerate** after Alpaca updates their spec:
  ```
  curl -o market-data-api.json https://docs.alpaca.markets/openapi/market-data-api.json
  cd docs && dotnet run gen-market-data-openapi.cs -- ../market-data-api.json market-data-api.openapi.json
  ```
  Then update `MarketDataLambda.Tests/MarketDataApiOperations.txt` and the controllers for any new operations.
* **Our own endpoints** (not Alpaca's, e.g. `GET /api/v1/news/google`) are documented in
  `docs/market-data-own-endpoints.openapi.json` (paths, schemas, tags) and merged in by the generator on every full
  regeneration. After editing that file, re-apply it without downloading Alpaca's spec:
  ```
  cd docs && dotnet run gen-market-data-openapi.cs -- --own-endpoints-only market-data-api.openapi.json
  ```
  Never edit `market-data-api.openapi.json` by hand. `GoogleNewsOpenApiTests` fail if the documented parameters,
  limits or response fields drift from the controller and models.

### Configuration (`AlpacaMarketData` section)

| Key | Default | Notes |
|---|---|---|
| `BaseUrl` | `https://data.alpaca.markets` | `https://data.sandbox.alpaca.markets` is for Broker API sandbox credentials (set in `appsettings.json`) |
| `AuthScheme` | `Headers` | `OAuth` for Broker OAuth2 client credentials (set in `appsettings.json`), `Basic` for legacy Broker key/secret, `Headers` for Trading API keys |
| `AuthUrl` | `https://authx.alpaca.markets/v1` | OAuth2 token server for `OAuth`. Must match `BaseUrl`: sandbox is `https://authx.sandbox.alpaca.markets/v1` (set in `appsettings.json`) |
| `SecretName` | `AlpacaMarketDataCredentials` | Secrets Manager secret JSON: `{ "ClientId": "...", "ClientSecret": "..." }` for `OAuth`, `{ "ApiKeyId": "...", "ApiSecretKey": "..." }` otherwise. Set by the CDK stack too |
| `ClientId` / `ClientSecret` | none | `OAuth` only. Takes priority over the secret. Local dev: user-secrets or env vars `AlpacaMarketData__ClientId` / `AlpacaMarketData__ClientSecret` |
| `ApiKeyId` / `ApiSecretKey` | none | `Basic` / `Headers` only. Takes priority over the secret. Local dev: env vars `AlpacaMarketData__ApiKeyId` / `AlpacaMarketData__ApiSecretKey` |
| `Region` | `us-east-1` | Secrets Manager region |
| `TimeoutSeconds` | `25` | Kept below the 29s API Gateway limit |

Create the secret before the first deploy:

```
aws secretsmanager create-secret --name AlpacaMarketDataCredentials \
  --secret-string '{"ClientId":"<client id>","ClientSecret":"<client secret>"}'
```

### Not exposed

* **SSE stream** `/v1beta1/events/corporate-actions`. API Gateway with Lambda buffers responses and times out
  after 29s; consume it from a long-running worker instead.
* **WebSocket streaming** (`stream.data.alpaca.markets`) is a separate service.

### Logos (binary)

The API is deployed with `image/*` as a binary media type. API Gateway only returns the image as binary
when the request's `Accept` header matches, so fetch logos with `Accept: image/png` (or `image/*`).
Because the route needs a bearer token, use `fetch` + `URL.createObjectURL(blob)` rather than a bare `<img src>`.

### Configuration (`GoogleNews` section)

Used by `GET /api/v1/news/google` (symbol search), `/api/v1/news/google/top` and `/api/v1/news/google/topics/{topic}`. Defaults are in `appsettings.json`. The CDK stack (`MarketDataLambdaStack`) also sets
each one on the function as `GoogleNews__<Key>`, which overrides `appsettings.json`, so the deployed values show in the
Lambda console. Override one per deploy with CDK context, e.g. `--context googleNews:CacheMinutes=10`.

| Key | Default | Notes |
|---|---|---|
| `BaseUrl` | `https://news.google.com/rss` | RSS root: top stories at the root, `/search`, `/headlines/section/topic/{TOPIC}` |
| `QueryFormat` | `{0} stock` | Search text per symbol; `{0}` is the symbol |
| `Language` | `en-US` | `hl` |
| `Country` | `US` | `gl` |
| `Edition` | `US:en` | `ceid` |
| `TimeoutSeconds` | `10` | Per feed request |
| `CacheMinutes` | `5` | Per-symbol feed cache in each Lambda container; `0` disables |
