using AngleSharp.Dom;
using Microsoft.AspNetCore.Components;

namespace aspire.Web.Tests;

/// <summary>Finds elements the way a user does: by the text on them.</summary>
public static class MarkupExtensions
{
    /// <summary>The visible text, with one space between words and between elements.</summary>
    public static string Text(this IElement element) =>
        string.Join(' ', element.GetDescendants().OfType<IText>()
            .SelectMany(t => t.Data.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    public static IElement Button<T>(this IRenderedComponent<T> cut, string text) where T : IComponent =>
        Assert.Single(cut.FindAll("button"), b => b.Text() == text);

    public static IElement Button(this IElement scope, string text) =>
        Assert.Single(scope.QuerySelectorAll("button"), b => b.Text() == text);

    public static bool HasButton(this IElement scope, string text) =>
        scope.QuerySelectorAll("button").Any(b => b.Text() == text);

    /// <summary>The input, select or textarea right after the label with this text.</summary>
    public static IElement Field<T>(this IRenderedComponent<T> cut, string label) where T : IComponent =>
        Assert.Single(cut.FindAll("label.form-label"), l => l.Text() == label).NextElementSibling!;

    /// <summary>The table row containing this text.</summary>
    public static IElement Row<T>(this IRenderedComponent<T> cut, string text) where T : IComponent =>
        Assert.Single(cut.FindAll("tbody tr"), r => r.Text().Contains(text, StringComparison.Ordinal));

    /// <summary>The text of the nth cell of every table row, top to bottom.</summary>
    public static string[] Column<T>(this IRenderedComponent<T> cut, int index) where T : IComponent =>
        [.. cut.FindAll("tbody tr").Select(r => r.Children[index].Text())];

    /// <summary>Picks a value or leaves a field after typing it.</summary>
    public static Task SetAsync(this IElement element, object? value) => element.ChangeAsync(new ChangeEventArgs { Value = value });

    /// <summary>Types in a field that reacts to every keystroke.</summary>
    public static Task TypeAsync(this IElement element, string value) => element.InputAsync(new ChangeEventArgs { Value = value });

    public static Task SortByAsync<T>(this IRenderedComponent<T> cut, string title) where T : IComponent =>
        Assert.Single(cut.FindAll("th[role=columnheader]"), h => h.Text().StartsWith(title + " ", StringComparison.Ordinal)).ClickAsync();

    /// <summary>The dropdown offering this choice.</summary>
    public static IElement Filter<T>(this IRenderedComponent<T> cut, string option) where T : IComponent =>
        Assert.Single(cut.FindAll("select"), s => s.QuerySelectorAll("option").Any(o => o.Text() == option));

    /// <summary>The open confirmation dialog.</summary>
    public static IElement Dialog<T>(this IRenderedComponent<T> cut) where T : IComponent => cut.Find(".modal");

    public static string Alert<T>(this IRenderedComponent<T> cut) where T : IComponent => cut.Find(".alert-danger").Text();
}
