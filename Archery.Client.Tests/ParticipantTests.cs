namespace Archery.Client.Tests;

public class ParticipantTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    [Fact]
    public void FromIds_NamesTheOneThatIsSet()
    {
        var member = Participant.FromIds(Id, null);
        var guest = Participant.FromIds(null, Id);

        Assert.Equal(new MemberParticipant(Id), member?.Value);
        Assert.Equal(new GuestParticipant(Id), guest?.Value);
    }

    [Fact]
    public void FromIds_RejectsBothAndNeither()
    {
        Assert.Null(Participant.FromIds(Id, Other));
        Assert.Null(Participant.FromIds(null, null));
    }

    [Fact]
    public void AMember_WritesBackOnlyTheMemberId()
    {
        Participant member = new MemberParticipant(Id);

        Assert.Equal((Id, (Guid?)null), (member.MemberId, member.ExternalParticipantId));
        Assert.Equal(ParticipantKind.Member, member.Kind);
        Assert.Equal(Id, member.Id);
    }

    [Fact]
    public void AGuest_WritesBackOnlyTheExternalParticipantId()
    {
        Participant guest = new GuestParticipant(Id);

        Assert.Equal(((Guid?)null, Id), (guest.MemberId, guest.ExternalParticipantId));
        Assert.Equal(ParticipantKind.External, guest.Kind);
        Assert.Equal(Id, guest.Id);
    }

    [Fact]
    public void Of_BuildsTheGivenKind()
    {
        Assert.Equal(new MemberParticipant(Id), Participant.Of(ParticipantKind.Member, Id).Value);
        Assert.Equal(new GuestParticipant(Id), Participant.Of(ParticipantKind.External, Id).Value);
    }

    // A form keeps both pickers' values while the user switches; only the chosen kind counts.
    [Theory]
    [InlineData(ParticipantKind.Member, true)]
    [InlineData(ParticipantKind.External, false)]
    public void Picked_ReadsOnlyTheChosenKindsId(ParticipantKind kind, bool isMember)
    {
        var picked = Participant.Picked(kind, Id, Other);

        Assert.Equal(isMember ? Id : Other, picked?.Id);
        Assert.Equal(kind, picked?.Kind);
    }

    [Fact]
    public void Picked_IsNullWhenTheChosenKindHasNoPick()
    {
        Assert.Null(Participant.Picked(ParticipantKind.Member, null, Other));
        Assert.Null(Participant.Picked(ParticipantKind.External, Id, null));
    }

    [Fact]
    public void AMemberAndAGuestWithTheSameId_AreDifferent() =>
        Assert.NotEqual(Participant.Of(ParticipantKind.Member, Id), Participant.Of(ParticipantKind.External, Id));

    [Fact]
    public void AnEmptyParticipant_HasNoId() => Assert.Throws<InvalidOperationException>(() => default(Participant).Id);

    [Fact]
    public void ToParticipant_ReadsARowsIds() =>
        Assert.Equal(new GuestParticipant(Id), new CompetitionResult { ExternalParticipantId = Id }.ToParticipant().Value);

    [Fact]
    public void ToParticipant_RejectsARowThatBreaksTheRule() =>
        Assert.Throws<InvalidOperationException>(() => new CompetitionParticipant().ToParticipant());

    [Fact]
    public void MemberIdsAndGuestIds_SplitRows()
    {
        TrainingAttendeeInfo[] rows = [new() { MemberId = Id }, new() { ExternalParticipantId = Other }, new() { MemberId = Other }];

        Assert.Equal([Id, Other], rows.MemberIds());
        Assert.Equal([Other], rows.GuestIds());
    }
}
