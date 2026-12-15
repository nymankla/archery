using Archery.Mobile.Core;
using Archery.Mobile.Core.ViewModels;

namespace Archery.Mobile.Views;

public partial class MemberDetailPage : ContentPage, IQueryAttributable
{
    private readonly MemberDetailViewModel _vm;
    private Guid? _memberId;

    public MemberDetailPage(MemberDetailViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        _memberId = query.GetGuid(Routes.MemberIdKey);

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        // Unguarded on purpose: coming back from the edit page should show the new values.
        if (_memberId is { } id)
        {
            await _vm.InitialiseAsync(id);
        }
    }
}
