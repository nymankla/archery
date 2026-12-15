namespace aspire.Web;

/// <summary>
/// A value a table can sort by. Only these types convert to it, so a column of any other type fails the build
/// instead of failing when someone clicks its header. A missing value (null) sorts first.
/// </summary>
public union SortKey(string, bool, int, decimal, DateOnly, Enum)
{
    // Nullable values aren't case types, so they convert here: null becomes the missing key.
    public static implicit operator SortKey(int? value) => value is { } number ? new SortKey(number) : default;
    public static implicit operator SortKey(decimal? value) => value is { } amount ? new SortKey(amount) : default;
    public static implicit operator SortKey(DateOnly? value) => value is { } date ? new SortKey(date) : default;

    /// <summary>Text, compared ignoring case; null is the missing key.</summary>
    public static SortKey Text(string? value) => value is null ? default : new SortKey(value);

    /// <summary>Orders two keys of the same column: missing first, text ignoring case.</summary>
    public static int Compare(SortKey a, SortKey b)
    {
        if (a.Value is null)
        {
            return b.Value is null ? 0 : -1;
        }

        return b.Value is null ? 1 : CompareValues(a, b);
    }

    private static int CompareValues(SortKey a, SortKey b) => (a, b) switch
    {
        (string x, string y) => string.Compare(x, y, StringComparison.OrdinalIgnoreCase),
        (bool x, bool y) => x.CompareTo(y),
        (int x, int y) => x.CompareTo(y),
        (decimal x, decimal y) => x.CompareTo(y),
        (DateOnly x, DateOnly y) => x.CompareTo(y),
        (Enum x, Enum y) => x.CompareTo(y),
        _ => throw new InvalidOperationException($"Can't compare {a.Value?.GetType().Name} with {b.Value?.GetType().Name}.")
    };
}
