namespace eFinanzer.Features.ManageReceipts;

/// <summary>
/// Patterns for case-insensitive substring searches with <c>EF.Functions.ILike</c>
/// </summary>
public static class SearchPattern
{
    public const string EscapeCharacter = @"\";

    /// <summary>
    /// Pattern matching texts that contain the term, with the wildcards of the term escaped
    /// </summary>
    public static string Contains(string term)
    {
        var escaped = term.Trim()
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter)
            .Replace("%", EscapeCharacter + "%")
            .Replace("_", EscapeCharacter + "_");
        return $"%{escaped}%";
    }
}
