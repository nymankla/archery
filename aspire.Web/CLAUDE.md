# aspire.Web

- `Auth/`: OIDC code flow + cookie session. `TokenRefreshService` refreshes tokens, `MemoryCacheTicketStore`
  keeps cookies small, `WebArcheryTokenProvider` supplies the token to `ArcheryApiClient`. Data-protection keys
  persist to `.dp-keys` so sessions survive restarts.
- Every API call from a page, loading included, goes through `.TryAsync()` (`ApiCalls.cs`) and shows the
  returned `ApiError`; an unhandled exception kills the circuit. `<LoadFailure What="the members"
  Error="loadError" OnRetry="Reload" />` is for failed loads, `<ErrorAlert @bind-Error=...>` the page banner,
  `<ConfirmDialog @ref="confirm" Owner="this" />` + `confirm.Show(msg, action)` the delete prompt.
- Config: `Keycloak:Realm`, `Keycloak:ClientId`, `Keycloak:ClientSecret`;
  `AuthSession:RefreshMinutes` / `IdleTimeoutMinutes` / `CookieExpirationMinutes` (validated on start).
