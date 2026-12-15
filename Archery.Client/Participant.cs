namespace Archery.Client;

/// <summary>
/// Who a registration, result or training attendance belongs to: a club member or a guest.
/// </summary>
/// <remarks>
/// The wire types and the database keep this as two nullable ids, exactly one of them set (the SingleParticipant
/// check constraints). Read the pair through <see cref="ParticipantIds.ToParticipant"/> and write it back with
/// <see cref="MemberId"/> / <see cref="ExternalParticipantId"/>, so "neither" and "both" never reach the code between.
/// Not a wire type: JSON keeps the two ids.
/// </remarks>
public union Participant(MemberParticipant, GuestParticipant)
{
    public ParticipantKind Kind => this is MemberParticipant ? ParticipantKind.Member : ParticipantKind.External;

    public Guid Id => this switch
    {
        MemberParticipant(var id) => id,
        GuestParticipant(var id) => id,
        _ => throw Empty()
    };

    /// <summary>The value for a <c>MemberId</c> field: the id for a member, else null.</summary>
    public Guid? MemberId => this is MemberParticipant(var id) ? id : null;

    /// <summary>The value for an <c>ExternalParticipantId</c> field: the id for a guest, else null.</summary>
    public Guid? ExternalParticipantId => this is GuestParticipant(var id) ? id : null;

    /// <summary>The participant the two ids name, or null when both or neither are set.</summary>
    public static Participant? FromIds(Guid? memberId, Guid? externalParticipantId) => (memberId, externalParticipantId) switch
    {
        ({ } id, null) => new MemberParticipant(id),
        (null, { } id) => new GuestParticipant(id),
        _ => null
    };

    /// <summary>The participant of <paramref name="kind"/> with <paramref name="id"/>.</summary>
    public static Participant Of(ParticipantKind kind, Guid id)
        => kind == ParticipantKind.Member ? new MemberParticipant(id) : new GuestParticipant(id);

    /// <summary>The <paramref name="kind"/> of participant a form chose, read from that kind's id; null if none is picked.</summary>
    /// <remarks>A form keeps both pickers' values while the user switches kind; only the chosen kind's id counts.</remarks>
    public static Participant? Picked(ParticipantKind kind, Guid? memberId, Guid? externalParticipantId) => kind switch
    {
        ParticipantKind.Member when memberId is { } id => new MemberParticipant(id),
        ParticipantKind.External when externalParticipantId is { } id => new GuestParticipant(id),
        _ => null
    };

    internal static InvalidOperationException Empty() => new("A Participant holds neither a member nor a guest (default struct).");
}

/// <summary>A club member, by member id.</summary>
public sealed record MemberParticipant(Guid Id);

/// <summary>A guest, by external participant id.</summary>
public sealed record GuestParticipant(Guid Id);

/// <summary>A row that names its participant by the two ids.</summary>
public interface IHasParticipantIds
{
    Guid? MemberId { get; }
    Guid? ExternalParticipantId { get; }
}

public static class ParticipantIds
{
    /// <summary>The row's participant. Rows from the API or the database always name exactly one.</summary>
    /// <exception cref="InvalidOperationException">The row names both or neither.</exception>
    public static Participant ToParticipant(this IHasParticipantIds row)
        => Participant.FromIds(row.MemberId, row.ExternalParticipantId)
           ?? throw new InvalidOperationException("Exactly one of MemberId or ExternalParticipantId must be set.");

    /// <summary>The member ids among <paramref name="rows"/>.</summary>
    public static IEnumerable<Guid> MemberIds(this IEnumerable<IHasParticipantIds> rows)
        => rows.Select(ToParticipant).Where(p => p is MemberParticipant).Select(p => p.Id);

    /// <summary>The guest (external participant) ids among <paramref name="rows"/>.</summary>
    public static IEnumerable<Guid> GuestIds(this IEnumerable<IHasParticipantIds> rows)
        => rows.Select(ToParticipant).Where(p => p is GuestParticipant).Select(p => p.Id);
}
