namespace Tnzi.AI.Search;

/// <summary>
/// A stable position in a ranked result list: the last row of a page, by (score, update time, id), all descending.
/// The next page is the rows that sort after it, so rows that tie on score never repeat or go missing between pages.
/// </summary>
/// <param name="Score">The row's score, rounded to six decimals (the same rounding the ranking query applies).</param>
/// <param name="UpdatedAt">The row's update time (UTC): among equal scores, the most recently updated comes first.</param>
/// <param name="Id">The row's id: the final tie-break.</param>
public sealed record SearchCursor(decimal Score, DateTime UpdatedAt, Guid Id)
{
    /// <summary>An opaque, URL-safe token for this position.</summary>
    public string Encode()
    {
        var raw = string.Create(CultureInfo.InvariantCulture,
            $"{Score:0.######}|{UpdatedAt.ToUniversalTime().Ticks}|{Id:N}");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Reads a token made by <see cref="Encode"/>; false for anything else.</summary>
    public static bool TryDecode(string? token, out SearchCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200)
        {
            return false;
        }

        try
        {
            var base64 = token.Replace('-', '+').Replace('_', '/');
            base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(base64)).Split('|');
            if (parts.Length != 3
                || !decimal.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var score)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks
                || !Guid.TryParseExact(parts[2], "N", out var id))
            {
                return false;
            }

            cursor = new SearchCursor(score, new DateTime(ticks, DateTimeKind.Utc), id);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Whether a row at (<paramref name="score"/>, <paramref name="updatedAt"/>, <paramref name="id"/>) comes after this position.</summary>
    public bool IsBefore(decimal score, DateTime updatedAt, Guid id)
    {
        if (score != Score)
        {
            return score < Score;
        }

        if (updatedAt != UpdatedAt)
        {
            return updatedAt < UpdatedAt;
        }

        return id.CompareTo(Id) < 0;
    }
}
