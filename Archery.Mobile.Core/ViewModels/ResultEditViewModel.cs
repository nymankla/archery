using System.Globalization;
using Archery.Mobile.Core.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Archery.Mobile.Core.ViewModels;

/// <summary>
/// Records or edits one archer's score.
/// </summary>
/// <remarks>
/// The participant picker comes from <see cref="ParticipantFormViewModel"/>
/// (CK_CompetitionResult_SingleParticipant). Opened from a registration it is pre-filled with
/// that archer's bow class, age class and gender, so the scorer confirms rather than retypes
/// what was already entered at sign-on.
///
/// Numeric fields are bound as strings and parsed explicitly: the app runs under sv-SE, and an
/// Entry bound straight to an int silently discards anything the current culture cannot parse.
/// </remarks>
public sealed partial class ResultEditViewModel(
    IArcheryApiClient api,
    INavigationService navigation,
    ILogger<ResultEditViewModel> logger) : ParticipantFormViewModel(logger)
{
    private Guid _competitionId;
    private Guid? _resultId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(ScoreError))]
    [NotifyPropertyChangedFor(nameof(HasScoreError))]
    public partial string TotalScore { get; set; } = "0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(ScoreError))]
    [NotifyPropertyChangedFor(nameof(HasScoreError))]
    public partial string XCount { get; set; } = "0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(ScoreError))]
    [NotifyPropertyChangedFor(nameof(HasScoreError))]
    public partial string Placement { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDisqualified { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    /// <summary>False when editing an existing result: the archer cannot be swapped afterwards.</summary>
    [ObservableProperty]
    public partial bool CanChooseParticipant { get; set; } = true;

    protected override bool AllowsParticipantChange => CanChooseParticipant;

    public string? ScoreError
    {
        get
        {
            if (!TryParseInt(TotalScore, out var score) || score < 0)
            {
                return "Total score must be a whole number of 0 or more.";
            }

            if (!TryParseInt(XCount, out var xCount) || xCount < 0)
            {
                return "X count must be a whole number of 0 or more.";
            }

            if (xCount > score)
            {
                return "X count cannot be greater than the total score.";
            }

            if (!string.IsNullOrWhiteSpace(Placement)
                && (!TryParseInt(Placement, out var placement) || placement < 1))
            {
                return "Placement must be 1 or higher, or left blank.";
            }

            return null;
        }
    }

    public bool HasScoreError => ScoreError is not null;

    public override bool CanSave => Selected is not null && ScoreError is null;

    public async Task InitialiseAsync(
        Guid competitionId, Guid? resultId, Guid? fromParticipantId, CancellationToken ct = default)
    {
        _competitionId = competitionId;
        _resultId = resultId;
        Title = resultId is null ? "Add result" : "Edit result";

        await RunAsync(async token =>
        {
            var members = await api.GetMembersAsync(token);
            var externals = await api.GetExternalParticipantsAsync(token);

            SetOptions(members, externals);

            if (resultId is { } id)
            {
                await LoadExistingAsync(id, token);
            }
            else if (fromParticipantId is { } participantId)
            {
                await PrefillFromParticipantAsync(participantId, token);
            }
        }, ct);
    }

    private async Task LoadExistingAsync(Guid resultId, CancellationToken ct)
    {
        var results = await api.GetResultsByCompetitionAsync(_competitionId, ct);
        var result = results.FirstOrDefault(r => r.Id == resultId)
            ?? throw new InvalidOperationException("Result not found.");

        Apply(result.ToParticipant(), result.BowClass, result.AgeClass, result.Gender);

        TotalScore = result.TotalScore.ToString(CultureInfo.CurrentCulture);
        XCount = result.XCount.ToString(CultureInfo.CurrentCulture);
        Placement = result.Placement?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        IsDisqualified = result.IsDisqualified;
        Notes = result.Notes;

        // Changing who a recorded result belongs to is a different operation entirely; it would
        // also risk colliding with that archer's own result.
        CanChooseParticipant = false;
    }

    private async Task PrefillFromParticipantAsync(Guid participantId, CancellationToken ct)
    {
        var participants = await api.GetParticipantsByCompetitionAsync(_competitionId, ct);
        var participant = participants.FirstOrDefault(p => p.Id == participantId);

        if (participant is null)
        {
            return;
        }

        Apply(participant.ToParticipant(), participant.BowClass, participant.AgeClass, participant.Gender);
    }

    private void Apply(Participant who, BowClass bow, AgeClass age, Gender gender)
    {
        SelectParticipant(who);
        BowClass = bow;
        AgeClass = age;
        Gender = gender;
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        if (!CanSave || SelectedParticipant is not { } who)
        {
            return;
        }

        var result = ToResult(who);
        var saved = await RunAsync(token => _resultId is { } id
            ? api.UpdateResultAsync(id, result, token)
            : api.CreateResultAsync(result, token), ct);

        if (saved)
        {
            await navigation.GoBackAsync();
        }
    }

    private CompetitionResult ToResult(Participant who)
    {
        // CanSave already required both to parse (ScoreError is null).
        _ = TryParseInt(TotalScore, out var score);
        _ = TryParseInt(XCount, out var xCount);
        int? placement = TryParseInt(Placement, out var parsedPlacement) ? parsedPlacement : null;

        return new CompetitionResult
        {
            Id = _resultId ?? Guid.Empty,
            CompetitionId = _competitionId,
            MemberId = who.MemberId,
            ExternalParticipantId = who.ExternalParticipantId,
            BowClass = BowClass,
            AgeClass = AgeClass,
            Gender = Gender,
            TotalScore = score,
            XCount = xCount,
            Placement = placement,
            IsDisqualified = IsDisqualified,
            Notes = string.IsNullOrWhiteSpace(Notes) ? null : Notes.Trim()
        };
    }

    [RelayCommand]
    private Task CancelAsync() => navigation.GoBackAsync();

    /// <summary>
    /// Accepts the current culture and, failing that, the invariant one. Android keyboards vary
    /// in which separator they offer, and sv-SE makes that difference visible.
    /// </summary>
    private static bool TryParseInt(string? value, out int result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out result)
            || int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    }
}
