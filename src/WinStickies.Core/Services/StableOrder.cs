namespace WinStickies.Core.Services;

/// <summary>
/// Keeps list items where the user last saw them, even when their sort key changes.
/// </summary>
public static class StableOrder
{
    /// <summary>
    /// Returns <paramref name="items"/> in the remembered order, with unknown items first in their given
    /// order, and remembers the result in <paramref name="order"/>.
    /// </summary>
    public static List<T> Keep<T>(IEnumerable<T> items, Func<T, string> id, List<string> order)
    {
        var rank = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < order.Count; i++)
        {
            rank[order[i]] = i;
        }

        // OrderBy is stable, so the unknown items keep their relative order.
        var result = items.OrderBy(item => rank.GetValueOrDefault(id(item), -1)).ToList();
        order.Clear();
        order.AddRange(result.Select(id));
        return result;
    }
}
