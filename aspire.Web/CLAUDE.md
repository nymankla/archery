# aspire.Web

- `Auth/`: OIDC code flow + cookie session. `TokenRefreshService` refreshes tokens, `MemoryCacheTicketStore`
  keeps cookies small, `WebArcheryTokenProvider` supplies the token to `ArcheryApiClient`. Data-protection keys
  persist to `.dp-keys` so sessions survive restarts.
- Every API call from a page, loading included, goes through `.TryAsync()` (`ApiCalls.cs`) and shows the
  returned `ApiError`; an unhandled exception kills the circuit. A call with a value returns the union
  `ApiResult<T>` (`Fetched<T>` or `ApiError`). A page keeps loaded data in a `LoadState<T>` union (`Loading`,
  `Loaded<T>`, `Stale<T>` = refresh failed but data stays shown, `ApiError`): start at `new Loading()`, update with
  `rows = rows.After(await call.TryAsync())` (list calls never return null), render with `rows is Loading` / `rows.Data is { } all`, and
  `<LoadFailure What="the members" Error="rows.Error" OnRetry="Reload" />`. `<ErrorAlert @bind-Error=...>` is the page banner,
  `<ConfirmDialog @ref="confirm" Owner="this" />` + `confirm.Show(msg, action)` the delete prompt.
  An export button calls `pageError = await FileDownloader.DownloadAsync(Api.Export...Async(...))`, which saves the file.
- `ArcheryApiClient` has its own resilience handler (`ApiClientResilience.cs`, replacing the one from
  `AddServiceDefaults`): reads give up after 3 s an attempt and 7 s in all, because every page loads twice
  (prerender, then the live session); writes keep the standard 10 s / 30 s and aren't retried.
- Config: `Keycloak:Realm`, `Keycloak:ClientId`, `Keycloak:ClientSecret`;
  `AuthSession:RefreshMinutes` / `IdleTimeoutMinutes` / `CookieExpirationMinutes` (validated on start);
  `ApiClient:ReadAttemptTimeout` / `ReadTotalTimeout` / `ReadRetryDelay`.
