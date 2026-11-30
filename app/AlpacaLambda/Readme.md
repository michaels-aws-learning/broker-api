# Alpaca Broker API service

This Lambda exposes the [Alpaca Broker API](https://docs.alpaca.markets/reference/broker-api) to our apps.
Every Broker API operation is available at `/api` + the Alpaca path, for example:

| This service | Alpaca |
|---|---|
| `POST /api/v1/accounts` | `POST /v1/accounts` |
| `GET /api/v1/trading/accounts/{account_id}/orders?status=all` | `GET /v1/trading/accounts/{account_id}/orders?status=all` |
| `POST /api/v1/accounts/{account_id}/transfers` | `POST /v1/accounts/{account_id}/transfers` |

Request and response bodies, query strings, status codes and errors are Alpaca's own, so the
[Alpaca reference](https://docs.alpaca.markets/reference/broker-api) is the contract. The
`Idempotency-Key` request header is forwarded, and so are the `Location`, `X-Request-ID` and rate-limit
response headers.

### How it works

* `Controllers/BrokerControllerBase.cs` forwards the request to Alpaca and returns the response unchanged
  (the forwarding, error shape, `[TokenAuthorize]` and Secrets Manager code live in the shared `Mallient.Common` library).
  Every route is declared on purpose in a controller (Accounts, Trading, Funding, ...). That list is
  an allowlist: anything not declared returns 404.
* Every route requires a valid bearer token (`[TokenAuthorize]`). The caller's token is never sent to Alpaca.
* **Account scoping.** A route with an `{account_id}` segment only accepts an account id the token carries in the
  `https://mallient.com/account_id` claim (override with the `ACCOUNT_ID_CLAIM` env var; one id, a JSON array or a
  comma-separated list). Any other account, or a token with no account id, gets 403. List-all and firm-wide routes
  (`GET /v1/accounts`, activities, all-account positions, EOD reports, journals, instant funding, JIT funding,
  rebalancing, batch funding wallets, `GET /v1beta1/acats`, FPSL loans) are not exposed at all. The only routes
  without an `{account_id}` are general market/reference data, onboarding (`POST /v1/accounts`, `/v1/agreements`),
  OAuth and sandbox helpers; `AccountAuthorizationTests` fails if any other route is added without one.
* `Alpaca/` holds the typed `HttpClient`, which sends each request with an OAuth2 bearer token. `AlpacaTokenProvider` issues it from the Alpaca auth server (`client_credentials`), caches it, and renews it before it expires (using the refresh token when one is returned).
  Redirects are not followed: document downloads return Alpaca's 301 to a presigned URL.
* `AlpacaLambda.Tests/BrokerApiOperations.txt` lists the operations from Alpaca's OpenAPI spec (v1.1.1) that we expose.
  `BrokerRouteCoverageTests` fails if a route is missing, a route is extra, or a route has no authorization.
  When Alpaca adds endpoints, update that file from https://docs.alpaca.markets/openapi/broker-api.json and
  add the routes.

### API documentation / Postman

`docs/broker-api.openapi.json` is an OpenAPI 3.1 document for this service: all 105 exposed operations, with
Alpaca's request and response schemas and examples, `/api` paths, and bearer auth.

* **Postman:** Import → select the file → "Generate collection from imported APIs". Set the `baseUrl`
  collection variable (local default `https://localhost:59033`, or the API Gateway URL including the stage) and
  put your token in the collection's Authorization tab (Bearer Token).
* **Swagger UI:** run the app locally (`dotnet run` in `AlpacaLambda`, or F5 in Visual Studio) and open
  https://localhost:59033/swagger. Only available in the Development environment. The file also works in
  Redoc, Scalar or any Swagger UI 5+.
* **Regenerate** after Alpaca updates their spec:
  ```
  curl -o broker-api.json https://docs.alpaca.markets/openapi/broker-api.json
  cd docs && dotnet run gen-openapi.cs -- ../broker-api.json broker-api.openapi.json ../AlpacaLambda.Tests/BrokerApiOperations.txt
  ```
  To expose a new operation, add it to `BrokerApiOperations.txt` and a controller, then regenerate.

### Configuration (`AlpacaBroker` section)

| Key | Default | Notes |
|---|---|---|
| `BaseUrl` | `https://broker-api.sandbox.alpaca.markets` | Production: `https://broker-api.alpaca.markets` |
| `AuthUrl` | `https://authx.sandbox.alpaca.markets/v1` | OAuth2 token server. Production: `https://authx.alpaca.markets/v1` (must match `BaseUrl`) |
| `SecretName` | `AlpacaClientCredentials` | Secrets Manager secret JSON: `{ "ClientId": "...", "ClientSecret": "..." }` |
| `ClientId` / `ClientSecret` | none | Takes priority over the secret. Use for local dev via user-secrets or env vars `AlpacaBroker__ClientId` / `AlpacaBroker__ClientSecret` |
| `Region` | `us-east-1` | Secrets Manager region |
| `TimeoutSeconds` | `25` | Kept below the 29s API Gateway limit |

### Account creation and the Auth0 link

`POST /api/v1/accounts` is the one route that does more than forward:

1. It reads the caller's Auth0 user (the token's `sub`). If `app_metadata.alpaca_account_id` is already set it
   returns **409 `account_already_exists`** without calling Alpaca (one account per user).
2. It forwards the request to Alpaca. Alpaca errors come back as usual and nothing is saved.
3. On success it writes `app_metadata` on the Auth0 user and returns Alpaca's response unchanged:
   `alpaca_account_id` (Alpaca's `id`, the UUID used in every `{account_id}` route), `alpaca_account_number`
   and `onboarding_status: "complete"`. Other `app_metadata` keys are kept.
   If that write fails, the caller gets **502 `account_link_failed`** (the Alpaca account exists, so they should
   not retry) and an error is logged with both ids so the user can be fixed by hand in Auth0.

**Auth0 setup (one-time per tenant):**

* A Machine-to-Machine application authorized for the Auth0 Management API with the `read:users` and
  `update:users_app_metadata` scopes. Store its credentials in Secrets Manager as `Auth0ManagementCredentials`:
  `{ "ClientId": "...", "ClientSecret": "..." }` (or set `Auth0Management__ClientId` / `Auth0Management__ClientSecret` locally).
* A Post-Login Action that copies the account id into the access token, which is what the `{account_id}` check reads:
  ```js
  exports.onExecutePostLogin = async (event, api) => {
    const accountId = event.user.app_metadata && event.user.app_metadata.alpaca_account_id;
    if (accountId) api.accessToken.setCustomClaim('https://mallient.com/account_id', accountId);
  };
  ```
* After creating the account the app must get a **new** access token (for example `getAccessTokenSilently({ cacheMode: 'off' })`);
  the token used for the create call has no account id yet, so account routes return 403 until it is refreshed.

### Configuration (`Auth0Management` section)

| Key | Default | Notes |
|---|---|---|
| `Domain` | host of `AUTHORITY` | Auth0 tenant domain, e.g. `dev-xyz.us.auth0.com` |
| `SecretName` | `Auth0ManagementCredentials` | Secrets Manager secret JSON: `{ "ClientId": "...", "ClientSecret": "..." }` |
| `ClientId` / `ClientSecret` | none | Takes priority over the secret (local dev) |
| `Region` | `us-east-1` | Secrets Manager region |
| `TimeoutSeconds` | `10` | Per Management API call (2 retries) |

### Not exposed

* **SSE event streams** (`/v1/events/*`, `/v2/events/*`, `/v2beta1/events/*`). These are long-lived streams,
  and API Gateway with Lambda buffers responses and times out after 29s. Consume them from a long-running
  worker (for example ECS/Fargate) and publish what we need (for example over Redis pub/sub or to a queue).
* The Market Data API (`data.alpaca.markets`) is a separate host, served by `MarketDataLambda` (its own API Gateway).

### API Gateway notes

* `GET /api/v1beta1/logos/{symbol}` returns an image. Enable binary media types (`image/*`) on the API to serve it.

---

# ASP.NET Core Web API Serverless Application

This project shows how to run an ASP.NET Core Web API project as an AWS Lambda exposed through Amazon API Gateway. The NuGet package [Amazon.Lambda.AspNetCoreServer](https://www.nuget.org/packages/Amazon.Lambda.AspNetCoreServer) contains a Lambda function that is used to translate requests from API Gateway into the ASP.NET Core framework and then the responses from ASP.NET Core back to API Gateway.


For more information about how the Amazon.Lambda.AspNetCoreServer package works and how to extend its behavior view its [README](https://github.com/aws/aws-lambda-dotnet/blob/master/Libraries/src/Amazon.Lambda.AspNetCoreServer/README.md) file in GitHub.


### Configuring for API Gateway HTTP API ###

API Gateway supports the original REST API and the new HTTP API. In addition HTTP API supports 2 different
payload formats. When using the 2.0 format the base class of `LambdaEntryPoint` must be `Amazon.Lambda.AspNetCoreServer.APIGatewayHttpApiV2ProxyFunction`.
For the 1.0 payload format the base class is the same as REST API which is `Amazon.Lambda.AspNetCoreServer.APIGatewayProxyFunction`.
**Note:** when using the `AWS::Serverless::Function` CloudFormation resource with an event type of `HttpApi` the default payload
format is 2.0 so the base class of `LambdaEntryPoint` must be `Amazon.Lambda.AspNetCoreServer.APIGatewayHttpApiV2ProxyFunction`.


### Configuring for Application Load Balancer ###

To configure this project to handle requests from an Application Load Balancer instead of API Gateway change
the base class of `LambdaEntryPoint` from `Amazon.Lambda.AspNetCoreServer.APIGatewayProxyFunction` to 
`Amazon.Lambda.AspNetCoreServer.ApplicationLoadBalancerFunction`.

### Project Files ###

* serverless.template - an AWS CloudFormation Serverless Application Model template file for declaring your Serverless functions and other AWS resources
* aws-lambda-tools-defaults.json - default argument settings for use with Visual Studio and command line deployment tools for AWS
* LambdaEntryPoint.cs - class that derives from **Amazon.Lambda.AspNetCoreServer.APIGatewayProxyFunction**. The code in 
this file bootstraps the ASP.NET Core hosting framework. The Lambda function is defined in the base class.
Change the base class to **Amazon.Lambda.AspNetCoreServer.ApplicationLoadBalancerFunction** when using an 
Application Load Balancer.
* LocalEntryPoint.cs - for local development this contains the executable Main function which bootstraps the ASP.NET Core hosting framework with Kestrel, as for typical ASP.NET Core applications.
* Startup.cs - usual ASP.NET Core Startup class used to configure the services ASP.NET Core will use.
* appsettings.json - used for local development.
* Controllers\ValuesController - example Web API controller

You may also have a test project depending on the options selected.

## Here are some steps to follow from Visual Studio:

To deploy your Serverless application, right click the project in Solution Explorer and select *Publish to AWS Lambda*.

To view your deployed application open the Stack View window by double-clicking the stack name shown beneath the AWS CloudFormation node in the AWS Explorer tree. The Stack View also displays the root URL to your published application.

## Here are some steps to follow to get started from the command line:

Once you have edited your template and code you can deploy your application using the [Amazon.Lambda.Tools Global Tool](https://github.com/aws/aws-extensions-for-dotnet-cli#aws-lambda-amazonlambdatools) from the command line.

Install Amazon.Lambda.Tools Global Tools if not already installed.
```
    dotnet tool install -g Amazon.Lambda.Tools
```

If already installed check if new version is available.
```
    dotnet tool update -g Amazon.Lambda.Tools
```

Execute unit tests
```
    cd "AlpacaLambda/test/AlpacaLambda.Tests"
    dotnet test
```

Deploy application
```
    cd "AlpacaLambda/src/AlpacaLambda"
    dotnet lambda deploy-serverless
```
