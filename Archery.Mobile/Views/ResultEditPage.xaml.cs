using Archery.Mobile.Core;
using Archery.Mobile.Core.ViewModels;

namespace Archery.Mobile.Views;

public partial class ResultEditPage : ContentPage, IQueryAttributable
{
    private readonly ResultEditViewModel _vm;
    private Guid? _competitionId;
    private Guid? _resultId;
    private Guid? _fromParticipantId;
    private bool _initialised;

    public ResultEditPage(ResultEditViewModel vm)
    {
        InitializeComponent();
        BindingContext = _vm = vm;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _competitionId = query.GetGuid(Routes.CompetitionIdKey);
        _resultId = query.GetGuid(Routes.ResultIdKey);
        // Set when opened from a registration, to pre-fill that archer and their classes.
        _fromParticipantId = query.GetGuid(Routes.FromParticipantIdKey);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_initialised || _competitionId is not { } id)
        {
            return;
        }

        _initialised = true;
        await _vm.InitialiseAsync(id, _resultId, _fromParticipantId);
    }

    private void OnMemberClicked(object? sender, EventArgs e) => _vm.Kind = ParticipantKind.Member;

    private void OnGuestClicked(object? sender, EventArgs e) => _vm.Kind = ParticipantKind.External;
}
