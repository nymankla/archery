using System.Collections.ObjectModel;
using Archery.Mobile.Core.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Archery.Mobile.Core.ViewModels;

public sealed partial class MembersViewModel(
    IArcheryApiClient api,
    IAuthService auth,
    INavigationService navigation,
    IDialogService dialogs,
    ILogger<MembersViewModel> logger) : BaseViewModel(logger)
{
    /// <summary>Everything fetched, before filtering; <see cref="Members"/> is the visible slice.</summary>
    private readonly List<Member> _all = [];

    public ObservableCollection<Member> Members { get; } = [];

    public IReadOnlyList<MemberSort> SortOptions { get; } = Enum.GetValues<MemberSort>();

    /// <summary>Includes a null entry for "all", so the picker can clear the filter.</summary>
    public IReadOnlyList<BowClass?> BowClassOptions { get; } =
        [null, .. Enum.GetValues<BowClass>().Cast<BowClass?>()];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ActiveOnly { get; set; } = true;

    [ObservableProperty]
    public partial BowClass? BowClassFilter { get; set; }

    [ObservableProperty]
    public partial MemberSort Sort { get; set; } = MemberSort.Name;

    [ObservableProperty]
    public partial string CountSummary { get; set; } = string.Empty;

    public override Task OnAppearingAsync(CancellationToken ct = default)
    {
        Title = "Members";
        // Reload every time: another device, or the web app, may have changed the data while
        // this page was off screen.
        return LoadAsync(ct);
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        await RunAsync(async token =>
        {
            var members = await api.GetMembersAsync(token);
            _all.Clear();
            _all.AddRange(members);
            ApplyFilter();
        }, ct);
    }

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken ct)
    {
        IsRefreshing = true;
        await LoadAsync(ct);
    }

    [RelayCommand]
    private Task AddAsync() => navigation.GoToAsync(Routes.MemberEdit);

    [RelayCommand]
    private Task OpenAsync(Member? member) => member is null
        ? Task.CompletedTask
        : navigation.GoToAsync(Routes.MemberDetail,
            new Dictionary<string, object> { [Routes.MemberIdKey] = member.Id });

    [RelayCommand]
    private async Task DeleteAsync(Member? member, CancellationToken ct)
    {
        if (member is null)
        {
            return;
        }

        if (!await dialogs.ConfirmAsync("Delete member",
                $"Delete {member.FullName}? Their fees, competition results and training attendance are deleted too.",
                "Delete", "Cancel"))
        {
            return;
        }

        var deleted = await RunAsync(
            token => api.DeleteMemberAsync(member.Id, token), ct);

        if (deleted)
        {
            _all.Remove(member);
            ApplyFilter();
        }
    }

    [RelayCommand]
    private async Task SignOutAsync(CancellationToken ct)
    {
        if (!await dialogs.ConfirmAsync("Sign out", "Sign out of Archery Club?", "Sign out", "Cancel"))
        {
            return;
        }

        await auth.SignOutAsync(ct);
        _all.Clear();
        Members.Clear();
        await navigation.GoToRootAsync(Routes.Login);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnActiveOnlyChanged(bool value) => ApplyFilter();

    partial void OnBowClassFilterChanged(BowClass? value) => ApplyFilter();

    partial void OnSortChanged(MemberSort value) => ApplyFilter();

    /// <summary>Mirrors the filter composition on the web app's Members page.</summary>
    private void ApplyFilter()
    {
        Show(Members, Sorted(_all.Where(Matches)));

        CountSummary = Members.Count == _all.Count
            ? $"{_all.Count} members"
            : $"{Members.Count} of {_all.Count} members";
    }

    private bool Matches(Member member)
        => (!ActiveOnly || member.IsActive)
           && (BowClassFilter is not { } bowClass || member.PreferredBowClass == bowClass)
           && MatchesSearch(SearchText, member.FullName, member.Email);

    private IEnumerable<Member> Sorted(IEnumerable<Member> members) => Sort switch
    {
        MemberSort.JoinDateNewest => members.OrderByDescending(m => m.JoinDate),
        MemberSort.JoinDateOldest => members.OrderBy(m => m.JoinDate),
        MemberSort.BowClass => members.OrderBy(m => m.PreferredBowClass).ThenBy(m => m.FirstName),
        _ => members.OrderBy(m => m.FirstName).ThenBy(m => m.LastName)
    };
}
