# Market Search service

Searches the asset list stored in MongoDB Atlas (`WS_Monday_Markets.AssetList`) by symbol or company name.

## Endpoint

`GET /api/v1/assets/search` (bearer token required, same Auth0 token as the other services)

Full contract: [docs/market-search-api.openapi.json](../docs/market-search-api.openapi.json), served by Swagger UI at
`/swagger` when running locally in Development. It is hand-written; `OpenApiSpecTests` fail if its query parameters,
limits or `Asset` fields drift from the controller and model.

| Query | Required | Notes |
|---|---|---|
| `q` | yes | Text to search for, 1-50 characters |
| `limit` | no | 1-50, default 20 |
| `asset_class` | no | e.g. `us_equity`, `crypto`, `us_option` |
| `exchange` | no | e.g. `NASDAQ`, `NYSE` |
| `status` | no | e.g. `active` |
| `tradable` | no | `true` / `false` |

Results come back in this order: first the assets whose **symbol starts with** `q` (any case), sorted by symbol, so an
exact symbol is always first. Then, up to `limit`, the assets whose **name contains** `q` (any case), sorted by name.
Regex characters in `q` are matched literally.

```
GET /api/v1/assets/search?q=apple&limit=5&asset_class=us_equity
200 [ { "id": "...", "class": "us_equity", "exchange": "NASDAQ", "symbol": "AAPL", "name": "Apple Inc. Common Stock",
        "status": "active", "tradable": true, "marginable": true, "shortable": true, "borrow_status": "easy_to_borrow",
        "fractionable": true, "attributes": [] } ]
```

Records use Alpaca's asset field names (`id`, `class`, `exchange`, `symbol`, `name`, `status`, `tradable`, ...). Mongo's
`_id` and any other stored fields are not returned. A field missing from a record comes back as `null`.

Errors use the shared problem-details shape (`errorCode`, `traceId`, `requestId`):
* 400 `bad_request`: `q` or `limit` is invalid. `detail` says which.
* 401 `unauthorized` / `invalid_token`.
* 503 `service_unavailable`: the database is unreachable or the credentials are missing or invalid. The cause is logged only.

## Connection

The connection string is built once per Lambda container, and one `MongoClient` (with its connection pool) is reused
across invocations. Credentials are resolved in this order:

1. `MongoAtlas:ConnectionString` in configuration, used as is.
2. `MongoAtlas:Username` + `Password` + `Host` in configuration.
3. The Secrets Manager secret `MongoAtlas:SecretName`, which holds either of these shapes:

```json
{ "Username": "search_user", "Password": "...", "Host": "cluster0.xxxxx.mongodb.net" }
{ "ConnectionString": "mongodb+srv://..." }
```

From the parts, it builds
`mongodb+srv://<user>:<password>@<host>/?retryWrites=true&w=majority&appName=MarketSearchLambda`. The user and
password are URL-encoded, so characters like `@ : / %` work. The host may include `mongodb+srv://`, which is stripped.

Create the secret before the first deploy (the CDK stack sets `MongoAtlas__SecretName` and grants read access to it only):

```
aws secretsmanager create-secret --name MongoAtlasCredentials \
  --secret-string '{"Username":"<user>","Password":"<password>","Host":"<cluster host>"}'
```

Local development: `dotnet user-secrets` or env vars, e.g. `MongoAtlas__ConnectionString`.

### Configuration (`MongoAtlas` section)

| Key | Default | Notes |
|---|---|---|
| `DatabaseName` | `WS_Monday_Markets` | |
| `CollectionName` | `AssetList` | |
| `SecretName` | `MongoAtlasCredentials` (appsettings) | Set by the CDK stack too |
| `ConnectionString` / `Username` / `Password` / `Host` | none | Take priority over the secret |
| `Region` | `us-east-1` | Secrets Manager region |
| `TimeoutSeconds` | `10` | Server selection, connect and per-query limit; below the 29s API Gateway limit |
| `AppName` | `MarketSearchLambda` | Shown in Atlas connection metrics |

### Atlas setup

* **Database user:** a read-only user (`read` on `WS_Monday_Markets`) is enough.
* **Network access:** the Lambda is not in a VPC, so its outbound IP changes. Atlas must allow it, either with
  `0.0.0.0/0` on the access list (the user/password still protect the cluster) or with a VPC + NAT gateway (fixed
  Elastic IP) or PrivateLink. A blocked IP shows up as a 503 after `TimeoutSeconds`, logged as a `TimeoutException`.
* **Indexes:** create `{ symbol: 1 }`. The symbol prefix query uses it. The name search is a case-insensitive scan,
  which is fine at asset-list size.

## Deploy

`infra/src/Infra/MarketSearchLambdaStack.cs` deploys it as its own REST API (`MarketSearch_<env>`), and `deploy.yml`
publishes and deploys it with the other Lambdas.
