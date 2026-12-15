# aspire.Web

- `Auth/`: OIDC code flow + cookie session. `TokenRefreshService` refreshes tokens, `MemoryCacheTicketStore`
  keeps cookies small, `WebArcheryTokenProvider` supplies the token to `ArcheryApiClient`. Data-protection keys
  persist to `.dp-keys` so sessions survive restarts.
- Every API call from a page, loading included, goes through `.TryAsync()` (`ApiCalls.cs`) and shows the
  returned `ApiError`; an unhandled exception kills the circuit. A call with a value returns the union
  `ApiResult<T>` (`Fetched<T>` or `ApiError`): `loadError = result.OnSuccess(v => rows = v ?? []);`. `<LoadFailure What="the members"
  Error="loadError" OnRetry="Reload" />` is for failed loads, `<ErrorAlert @bind-Error=...>` the page banner,
  `<ConfirmDialog @ref="confirm" Owner="this" />` + `confirm.Show(msg, action)` the delete prompt.
- `ArcheryApiClient` has its own resilience handler (`ApiClientResilience.cs`, replacing the one from
  `AddServiceDefaults`): reads give up after 3 s an attempt and 7 s in all, because every page loads twice
  (prerender, then the live session); writes keep the standard 10 s / 30 s and aren't retried.
- Config: `Keycloak:Realm`, `Keycloak:ClientId`, `Keycloak:ClientSecret`;
  `AuthSession:RefreshMinutes` / `IdleTimeoutMinutes` / `CookieExpirationMinutes` (validated on start);
  `ApiClient:ReadAttemptTimeout` / `ReadTotalTimeout` / `ReadRetryDelay`.
