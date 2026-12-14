namespace Archery.Mobile.Core.Tests;

public class MemberSortTests
{
    [Theory]
    [InlineData(MemberSort.Name, "Name")]
    [InlineData(MemberSort.JoinDateNewest, "Joined (newest first)")]
    [InlineData(MemberSort.JoinDateOldest, "Joined (oldest first)")]
    [InlineData(MemberSort.BowClass, "Bow class")]
    [InlineData((MemberSort)99, "99")]
    public void ToDisplayString_NamesTheOrder(MemberSort sort, string expected)
        => Assert.Equal(expected, sort.ToDisplayString());
}
