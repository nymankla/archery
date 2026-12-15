using aspire.Web.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;

namespace aspire.Web.Tests.Auth;

public sealed class MemoryCacheTicketStoreTests : IDisposable
{
    private sealed class Clock : Microsoft.Extensions.Internal.ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }

    private readonly Clock _clock = new();
    private readonly MemoryCache _cache;
    private readonly MemoryCacheTicketStore _store;

    public MemoryCacheTicketStoreTests()
    {
        _cache = new MemoryCache(new MemoryCacheOptions { Clock = _clock });
        _store = new MemoryCacheTicketStore(_cache);
    }

    public void Dispose() => _cache.Dispose();

    private static AuthenticationTicket Ticket(DateTimeOffset? expires = null) =>
        new(FakeAuthentication.User, new AuthenticationProperties { ExpiresUtc = expires }, "Cookies");

    [Fact]
    public async Task Ticket_CanBeReadRenewedAndRemoved()
    {
        var first = Ticket();
        var key = await _store.StoreAsync(first);
        Assert.NotEqual(key, await _store.StoreAsync(Ticket()));
        Assert.Same(first, await _store.RetrieveAsync(key));

        var renewed = Ticket();
        await _store.RenewAsync(key, renewed);
        Assert.Same(renewed, await _store.RetrieveAsync(key));

        await _store.RemoveAsync(key);
        Assert.Null(await _store.RetrieveAsync(key));
    }

    [Fact]
    public async Task Ticket_IsGoneWhenItExpires()
    {
        var key = await _store.StoreAsync(Ticket(_clock.UtcNow.AddMinutes(30)));

        _clock.UtcNow += TimeSpan.FromMinutes(29);
        Assert.NotNull(await _store.RetrieveAsync(key));

        _clock.UtcNow += TimeSpan.FromMinutes(2);
        Assert.Null(await _store.RetrieveAsync(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-5)]
    public async Task TicketWithoutAUsableExpiry_LastsEightHours(int? expiresInMinutes)
    {
        var key = await _store.StoreAsync(Ticket(expiresInMinutes is { } minutes ? _clock.UtcNow.AddMinutes(minutes) : null));

        _clock.UtcNow += TimeSpan.FromHours(7.9);
        Assert.NotNull(await _store.RetrieveAsync(key));

        _clock.UtcNow += TimeSpan.FromHours(0.2);
        Assert.Null(await _store.RetrieveAsync(key));
    }
}
