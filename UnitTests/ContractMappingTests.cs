using Archery.Data.Models;
using aspire.ApiService.Contracts;
using Wire = Archery.Client;

namespace UnitTests;

public class ContractMappingTests
{
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly Guid OtherId = Guid.NewGuid();
    private static readonly DateOnly DayOne = new(2025, 1, 2);
    private static readonly DateOnly DayTwo = new(2025, 3, 4);

    private static Wire.Member WireMember() => new()
    {
        Id = Id,
        FirstName = "Anna",
        LastName = "Berg",
        Address = "Storgatan 1",
        Phone = "070",
        Email = "anna@example.se",
        Personnummer = "199001010017",
        DateOfBirth = DayOne,
        JoinDate = DayTwo,
        IsActive = false,
        PreferredBowClass = BowClass.Barebow
    };

    private static void AssertSameMember(Wire.Member expected, Wire.Member actual)
    {
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.FirstName, actual.FirstName);
        Assert.Equal(expected.LastName, actual.LastName);
        Assert.Equal(expected.Address, actual.Address);
        Assert.Equal(expected.Phone, actual.Phone);
        Assert.Equal(expected.Email, actual.Email);
        Assert.Equal(expected.Personnummer, actual.Personnummer);
        Assert.Equal(expected.DateOfBirth, actual.DateOfBirth);
        Assert.Equal(expected.JoinDate, actual.JoinDate);
        Assert.Equal(expected.IsActive, actual.IsActive);
        Assert.Equal(expected.PreferredBowClass, actual.PreferredBowClass);
    }

    [Fact]
    public void Member_SurvivesARoundTrip()
    {
        var wire = WireMember();

        AssertSameMember(wire, wire.ToEntity().ToContract());
    }

    [Fact]
    public void MembershipFee_SurvivesARoundTrip()
    {
        var wire = new Wire.MembershipFee
        {
            Id = Id,
            MemberId = OtherId,
            Year = 2025,
            Amount = 500.50m,
            DueDate = DayOne,
            PaidDate = DayTwo,
            Status = FeeStatus.Partial
        };

        var back = wire.ToEntity().ToContract();

        Assert.Equal(wire.Id, back.Id);
        Assert.Equal(wire.MemberId, back.MemberId);
        Assert.Equal(wire.Year, back.Year);
        Assert.Equal(wire.Amount, back.Amount);
        Assert.Equal(wire.DueDate, back.DueDate);
        Assert.Equal(wire.PaidDate, back.PaidDate);
        Assert.Equal(wire.Status, back.Status);
    }

    [Fact]
    public void Competition_SurvivesARoundTrip()
    {
        var wire = new Wire.Competition
        {
            Id = Id,
            Name = "Club Open",
            Date = DayOne,
            Location = "Lund",
            RoundType = "WA720",
            Type = CompetitionType.Field,
            Description = "Annual"
        };

        var back = wire.ToEntity().ToContract();

        Assert.Equal(wire.Id, back.Id);
        Assert.Equal(wire.Name, back.Name);
        Assert.Equal(wire.Date, back.Date);
        Assert.Equal(wire.Location, back.Location);
        Assert.Equal(wire.RoundType, back.RoundType);
        Assert.Equal(wire.Type, back.Type);
        Assert.Equal(wire.Description, back.Description);
    }

    [Fact]
    public void ExternalParticipant_SurvivesARoundTrip()
    {
        var wire = new Wire.ExternalParticipant
        {
            Id = Id,
            FirstName = "Bo",
            LastName = "Dahl",
            Phone = "070",
            Email = "bo@example.se",
            ClubAffiliation = "Lunds BK"
        };

        var back = wire.ToEntity().ToContract();

        Assert.Equal(wire.Id, back.Id);
        Assert.Equal(wire.FirstName, back.FirstName);
        Assert.Equal(wire.LastName, back.LastName);
        Assert.Equal(wire.Phone, back.Phone);
        Assert.Equal(wire.Email, back.Email);
        Assert.Equal(wire.ClubAffiliation, back.ClubAffiliation);
    }

    [Fact]
    public void CompetitionParticipant_SurvivesARoundTrip()
    {
        var wire = new Wire.CompetitionParticipant
        {
            Id = Id,
            CompetitionId = OtherId,
            MemberId = Id,
            ExternalParticipantId = OtherId,
            BowClass = BowClass.Compound,
            AgeClass = AgeClass.Junior,
            Gender = Gender.NonBinary
        };

        var back = wire.ToEntity().ToContract();

        Assert.Equal(wire.Id, back.Id);
        Assert.Equal(wire.CompetitionId, back.CompetitionId);
        Assert.Equal(wire.MemberId, back.MemberId);
        Assert.Equal(wire.ExternalParticipantId, back.ExternalParticipantId);
        Assert.Equal(wire.BowClass, back.BowClass);
        Assert.Equal(wire.AgeClass, back.AgeClass);
        Assert.Equal(wire.Gender, back.Gender);
    }

    [Fact]
    public void CompetitionResult_SurvivesARoundTrip()
    {
        var wire = new Wire.CompetitionResult
        {
            Id = Id,
            CompetitionId = OtherId,
            MemberId = Id,
            ExternalParticipantId = OtherId,
            BowClass = BowClass.Traditional,
            AgeClass = AgeClass.Master,
            Gender = Gender.Female,
            TotalScore = 650,
            XCount = 12,
            Placement = 3,
            IsDisqualified = true,
            Notes = "Note"
        };

        var back = wire.ToEntity().ToContract();

        Assert.Equal(wire.Id, back.Id);
        Assert.Equal(wire.CompetitionId, back.CompetitionId);
        Assert.Equal(wire.MemberId, back.MemberId);
        Assert.Equal(wire.ExternalParticipantId, back.ExternalParticipantId);
        Assert.Equal(wire.BowClass, back.BowClass);
        Assert.Equal(wire.AgeClass, back.AgeClass);
        Assert.Equal(wire.Gender, back.Gender);
        Assert.Equal(wire.TotalScore, back.TotalScore);
        Assert.Equal(wire.XCount, back.XCount);
        Assert.Equal(wire.Placement, back.Placement);
        Assert.Equal(wire.IsDisqualified, back.IsDisqualified);
        Assert.Equal(wire.Notes, back.Notes);
    }

    // The reason ContractMapping exists: a posted navigation must never reach EF.
    [Fact]
    public void ToEntity_DropsPostedNavigations()
    {
        var result = new Wire.CompetitionResult { Member = WireMember(), ExternalParticipant = new Wire.ExternalParticipant { FirstName = "Bo" } }.ToEntity();
        var participant = new Wire.CompetitionParticipant { Member = WireMember(), ExternalParticipant = new Wire.ExternalParticipant { FirstName = "Bo" } }.ToEntity();

        Assert.Null(result.Member);
        Assert.Null(result.ExternalParticipant);
        Assert.Null(participant.Member);
        Assert.Null(participant.ExternalParticipant);
    }

    [Fact]
    public void ToContract_IncludesLoadedParticipants()
    {
        var member = new Member { FirstName = "Anna" };
        var guest = new ExternalParticipant { FirstName = "Bo" };

        var result = new CompetitionResult { Member = member, ExternalParticipant = guest }.ToContract();
        var participant = new CompetitionParticipant { Member = member, ExternalParticipant = guest }.ToContract();

        Assert.Equal("Anna", result.Member?.FirstName);
        Assert.Equal("Bo", result.ExternalParticipant?.FirstName);
        Assert.Equal("Anna", participant.Member?.FirstName);
        Assert.Equal("Bo", participant.ExternalParticipant?.FirstName);
    }

    [Fact]
    public void ToContract_LeavesUnloadedParticipantsNull()
    {
        var result = new CompetitionResult().ToContract();
        var participant = new CompetitionParticipant().ToContract();

        Assert.Null(result.Member);
        Assert.Null(result.ExternalParticipant);
        Assert.Null(participant.Member);
        Assert.Null(participant.ExternalParticipant);
    }
}
