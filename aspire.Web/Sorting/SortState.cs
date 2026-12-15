namespace aspire.Web;

/// <summary>
/// Tracks the active sort column and direction for a table and applies it to a sequence.
/// Register each sortable column with <see cref="Add"/>; the key is the string a
/// <c>SortableHeader</c> passes back on click.
/// </summary>
public sealed class SortState<T>
{
    private readonly Dictionary<string, Func<T, SortKey>> _columns = new(StringComparer.OrdinalIgnoreCase);

    public string? Column { get; private set; }
    public bool Ascending { get; private set; } = true;

    /// <summary>Registers a sortable column and its value selector; see <see cref="SortKey"/> for the types it takes.</summary>
    public SortState<T> Add(string key, Func<T, SortKey> selector)
    {
        _columns[key] = selector;
        return this;
    }

    /// <summary>As <see cref="Add(string, Func{T, SortKey})"/>, for a text column (compared ignoring case).</summary>
    public SortState<T> Add(string key, Func<T, string?> selector) => Add(key, item => SortKey.Text(selector(item)));

    /// <summary>As <see cref="Add(string, Func{T, SortKey})"/>, for an optional enum column (null sorts first).</summary>
    public SortState<T> Add<TEnum>(string key, Func<T, TEnum?> selector) where TEnum : struct, Enum
        => Add(key, item => selector(item) is { } value ? new SortKey(value) : default);

    /// <summary>Sets the initial sort applied before the user clicks anything.</summary>
    public SortState<T> Default(string key, bool ascending = true)
    {
        Column = key;
        Ascending = ascending;
        return this;
    }

    /// <summary>Clicking the active column flips direction; clicking another selects it ascending.</summary>
    public void Toggle(string key)
    {
        if (string.Equals(Column, key, StringComparison.OrdinalIgnoreCase))
        {
            Ascending = !Ascending;
        }
        else
        {
            Column = key;
            Ascending = true;
        }
    }

    /// <summary>Returns the source ordered by the active column, or unchanged if none is set.</summary>
    public List<T> Apply(IEnumerable<T> source)
    {
        if (Column is null || !_columns.TryGetValue(Column, out var selector))
        {
            return source.ToList();
        }

        var comparer = Comparer<SortKey>.Create(SortKey.Compare);
        return (Ascending
            ? source.OrderBy(selector, comparer)
            : source.OrderByDescending(selector, comparer)).ToList();
    }
}
