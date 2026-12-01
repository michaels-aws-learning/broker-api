# AssetSyncLambda

Nightly copy of the Alpaca Broker asset list into the MongoDB Atlas `WS_Monday_Markets.AssetList` collection that
MarketSearchLambda searches.

## What a run does

1. `GET /v1/assets?status=all&asset_class=…` for each class in `AlpacaBroker:AssetClasses` (default `us_equity`, `crypto`),
   authenticated with the Broker OAuth client credentials (`AlpacaClientCredentials` secret).
2. Loads the stored assets and matches them to Alpaca's by the Alpaca asset `id`.
3. For each Alpaca asset:
   - **not stored**: inserted, with `created_at` / `updated_at`;
   - **stored but any Alpaca field differs, was added or was removed**: replaced, keeping `created_at`;
   - **identical**: nothing is written.

   Stored assets that Alpaca no longer returns are left alone (with `status=all`, delisted assets still come back
   with `status: inactive`).
4. Logs every insert and update to CloudWatch, plus a summary:

   ```
   Asset added: AAPL (b0b6dd9d-…) class=us_equity exchange=NASDAQ status=active tradable=true
   Asset updated: AAPL (b0b6dd9d-…): tradable: true -> false; attributes: [] -> [has_options]
   Asset sync finished in 12.3s: 31250 fetched, 4 added, 17 updated, 31229 unchanged, 0 failed
   ```

   CloudWatch Logs Insights: `filter @message like /Asset (added|updated):/`.

If an asset class can't be fetched or any write fails, the other work is still done, then the invocation fails
(so the Lambda `Errors` metric shows it).

## Schedule and deployment

`infra/src/Infra/AssetSyncLambdaStack.cs`: EventBridge Scheduler, `cron(0 3 * * ? *)` in `America/New_York`
(follows daylight saving). The event payload is ignored, so the function can be run by hand from the console with `{}`.

The Lambda's outbound IPs must be on the Atlas network access list, as for MarketSearchLambda.

## Running locally

Set credentials through environment variables instead of Secrets Manager:
`AlpacaBroker__ClientId`, `AlpacaBroker__ClientSecret`, `MongoAtlas__ConnectionString`.
