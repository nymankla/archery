using Archery.Mobile.Core;
using Archery.Mobile.Core.ViewModels;

namespace Archery.Mobile.Views;

public partial class ParticipantRegisterPage : ContentPage, IQueryAttributable
{
    private readonly ParticipantRegisterViewModel _vm;
    private Guid? _competitionId;
    private bool _initialised;

    public ParticipantRegisterPage(ParticipantRegisterViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        _competitionId = query.GetGuid(Routes.CompetitionIdKey);

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_initialised || _competitionId is not { } id)
        {
            return;
        }

        _initialised = true;
        await _vm.InitialiseAsync(id);
    }

    private void OnMemberClicked(object? sender, EventArgs e) => _vm.Kind = ParticipantKind.Member;

    private void OnGuestClicked(object? sender, EventArgs e) => _vm.Kind = ParticipantKind.External;
}
