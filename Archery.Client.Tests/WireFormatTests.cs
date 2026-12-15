using System.Text.Json;
using System.Text.Json.Nodes;

namespace Archery.Client.Tests;

/// <summary>
/// Reads each payload with the source-generated context and writes it back. A renamed, retyped or dropped property
/// changes the output.
/// </summary>
public class WireFormatTests
{
    private const string Id = "11111111-2222-3333-4444-555555555555";

    private static readonly Dictionary<Type, string> Payloads = new()
    {
        [typeof(Member)] =
            $$"""
            {"id":"{{Id}}","firstName":"A","lastName":"B","address":"Road 1","phone":"070","email":"a@example.com",
             "personnummer":"199005170000","dateOfBirth":"1990-05-17","joinDate":"2020-01-02","isActive":false,
             "preferredBowClass":3}
            """,
        [typeof(MembershipFee)] =
            $$"""
            {"id":"{{Id}}","memberId":"{{Id}}","year":2026,"amount":450.5,"dueDate":"2026-04-30",
             "paidDate":"2026-04-01","status":2}
            """,
        [typeof(MemberFeeOverview)] =
            $$"""
            {"memberId":"{{Id}}","firstName":"A","lastName":"B","email":"a@example.com","feeId":"{{Id}}","status":1,
             "amount":450.5,"dueDate":"2026-04-30","paidDate":"2026-04-01","dateOfBirth":"1990-05-17"}
            """,
        [typeof(Competition)] =
            $$"""
            {"id":"{{Id}}","name":"Winter Cup","date":"2026-02-01","location":"Sundsvall","roundType":"WA 18m",
             "type":3,"description":"Indoor hall"}
            """,
        [typeof(CompetitionParticipant)] =
            $$"""
            {"id":"{{Id}}","competitionId":"{{Id}}","memberId":null,"member":null,"externalParticipantId":"{{Id}}",
             "externalParticipant":{"id":"{{Id}}","firstName":"G","lastName":"H","phone":"070",
               "email":"g@example.com","clubAffiliation":"Other club"},
             "bowClass":1,"ageClass":2,"gender":1}
            """,
        [typeof(CompetitionResult)] =
            $$"""
            {"id":"{{Id}}","competitionId":"{{Id}}","memberId":"{{Id}}","member":null,"externalParticipantId":null,
             "externalParticipant":null,"bowClass":1,"ageClass":2,"gender":1,"totalScore":560,"xCount":12,
             "placement":1,"isDisqualified":true,"notes":"Shoot-off"}
            """,
        [typeof(DashboardData)] =
            """
            {"members":{"totalActive":40,"totalInactive":3,"newThisYear":5},
             "fees":{"paid":30,"unpaid":6,"partial":2,"noFee":2,"totalCollected":13500.5,"totalOutstanding":3600,
               "collectionRatePct":79},
             "competitions":{"totalThisYear":4,"upcomingCount":1,
               "nextCompetition":{"name":"Winter Cup","date":"2026-02-01","location":"Sundsvall"}},
             "topScorers":[{"memberName":"A B","bowClass":1,"score":560,"competitionName":"Spring Open"}],
             "recentCompetitions":[{"name":"Spring Open","date":"2026-01-01","location":"Range","type":1,
               "participantCount":12}]}
            """,
        [typeof(TrainingSessionDetail)] =
            $$"""
            {"sessionId":"{{Id}}","date":"2026-03-09","notes":"Indoor","attendees":[
              {"attendanceId":"{{Id}}","memberId":"{{Id}}","memberFirstName":"A","memberLastName":"B",
               "memberPersonnummer":"199005170000","externalParticipantId":null,
               "externalParticipantFirstName":null,"externalParticipantLastName":null},
              {"attendanceId":"{{Id}}","memberId":null,"memberFirstName":null,"memberLastName":null,
               "memberPersonnummer":null,"externalParticipantId":"{{Id}}",
               "externalParticipantFirstName":"G","externalParticipantLastName":"H"}]}
            """
    };

    public static TheoryData<Type> PayloadTypes => [.. Payloads.Keys];

    [Theory]
    [MemberData(nameof(PayloadTypes))]
    public void Payload_SurvivesARoundTrip(Type type)
    {
        var json = Payloads[type];

        var value = JsonSerializer.Deserialize(json, type, ArcheryJsonContext.Default);
        var written = JsonSerializer.Serialize(value, type, ArcheryJsonContext.Default);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(written)), written);
    }

    private static readonly Member Anna = new() { FirstName = "Anna", LastName = "Berg" };
    private static readonly ExternalParticipant Gustav = new() { FirstName = "Gustav", LastName = "Holm" };

    [Fact]
    public void ParticipantName_IsTheMemberThenTheGuestThenUnknown()
    {
        Assert.Equal("Anna Berg", new CompetitionParticipant { Member = Anna, ExternalParticipant = Gustav }.ParticipantName);
        Assert.Equal("Gustav Holm", new CompetitionParticipant { ExternalParticipant = Gustav }.ParticipantName);
        Assert.Equal("Unknown", new CompetitionParticipant().ParticipantName);
    }

    [Fact]
    public void ResultParticipantName_IsTheMemberThenTheGuestThenUnknown()
    {
        Assert.Equal("Anna Berg", new CompetitionResult { Member = Anna, ExternalParticipant = Gustav }.ParticipantName);
        Assert.Equal("Gustav Holm", new CompetitionResult { ExternalParticipant = Gustav }.ParticipantName);
        Assert.Equal("Unknown", new CompetitionResult().ParticipantName);
    }

    [Fact]
    public void FeeOverview_FullNameJoinsFirstAndLast()
        => Assert.Equal("Anna Berg", new MemberFeeOverview { FirstName = "Anna", LastName = "Berg" }.FullName);
}
