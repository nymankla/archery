namespace Archery.Mobile.Core;

/// <summary>
/// Sort orders offered on the member list. A phone has no column headers to click, so the web
/// app's SortState/SortableHeader pairing does not carry over; a small enum bound to a menu is
/// the equivalent.
/// </summary>
public enum MemberSort
{
    Name,
    JoinDateNewest,
    JoinDateOldest,
    BowClass
}
