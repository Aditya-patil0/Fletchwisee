namespace JobAlert.Api.Admin;

/// <summary>One page of a list, with the number of rows in all pages.</summary>
public record Page<T>(IReadOnlyList<T> Items, int Total);

public static class Paging
{
    public const int MaxPageSize = 100;

    /// <summary>The escape character <see cref="Like"/> uses. Pass it to ILike, so the escaping works whatever the provider does by default.</summary>
    public const string EscapeChar = "\\";

    /// <summary>Clamps the page numbers a client sent, so a bad value gives the first page rather than an error.</summary>
    public static (int Skip, int Take) Range(int? page, int? pageSize)
    {
        var size = Math.Clamp(pageSize ?? 25, 1, MaxPageSize);
        return ((Math.Max(page ?? 1, 1) - 1) * size, size);
    }

    /// <summary>Escapes % and _ so a search text is matched as typed in an ILIKE.</summary>
    public static string Like(string text) =>
        "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
