using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using eFinanzer.Common.Database.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;

/// <summary>
/// Uploads keep their name in the storage. Downloads are named
/// <c>{accounting unit}_{fiscal year}_{receipt number}_Rechnung_{position}</c> for files of a
/// position, else <c>{accounting unit}_{fiscal year}_{receipt number}_{stored name}</c>
/// </summary>
public static partial class ReceiptFileNaming
{
    private const int StorageNameMaxLength = 100;

    /// <summary>
    /// Invalid on Windows or used as path separators
    /// </summary>
    private static readonly SearchValues<char> ForbiddenCharacters = SearchValues.Create("<>:\"/\\|?*");

    private const int EscapedMaxLength = 80;

    [GeneratedRegex("[^a-zA-Z0-9_-]+")]
    private static partial Regex ForbiddenCharactersRegex();

    /// <summary>
    /// The name of the upload, made safe to use in a path and unique among the used names
    /// </summary>
    public static string GetStorageName(string uploadName, IReadOnlyCollection<string> usedNames)
    {
        // macOS sends umlauts as a letter followed by the dots
        var safeName = string.Concat(uploadName.Normalize(NormalizationForm.FormC)
            .Select(c => char.IsControl(c) || ForbiddenCharacters.Contains(c) ? '-' : c));
        var name = Path.GetFileNameWithoutExtension(safeName).Trim(' ', '.');
        if (name.Length > StorageNameMaxLength)
            name = name[..StorageNameMaxLength];

        return MakeUnique(name.Length == 0 ? "Datei" : name, Path.GetExtension(safeName), usedNames);
    }

    /// <summary>
    /// Null if the receipt has no such file. Needs the files and positions loaded.
    /// </summary>
    public static string? GetDownloadName(Receipt receipt, string fileName)
    {
        var prefix = $"{receipt.AccountingUnitKey}_{receipt.FiscalYearKey}_{receipt.Number}";
        var receiptFiles = receipt.Files!
            .OrderBy(x => x.Id)
            .Select(x => (x.FileName, Name: $"{prefix}_{Escape(Path.GetFileNameWithoutExtension(x.FileName), "Datei")}"));
        var positionFiles = receipt.Positions!
            .OrderBy(x => x.Id)
            .SelectMany(position => position.Files!
                .OrderBy(x => x.Id)
                .Select(x => (x.FileName, Name: $"{prefix}_Rechnung_{Escape(position.Description, "Position")}")));

        // Duplicates are numbered in a fixed order, so each file always gets the same name
        var usedNames = new List<string>();
        foreach (var file in receiptFiles.Concat(positionFiles))
        {
            var downloadName = MakeUnique(file.Name, ReceiptFileValidation.GetExtension(file.FileName), usedNames);
            if (file.FileName == fileName)
                return downloadName;
            usedNames.Add(downloadName);
        }

        return null;
    }

    /// <summary>
    /// Appends a number if the name is used already, e.g. <c>_2</c>
    /// </summary>
    private static string MakeUnique(string name, string extension, IReadOnlyCollection<string> existingNames)
    {
        var fileName = name + extension;
        for (var i = 2; existingNames.Contains(fileName, StringComparer.OrdinalIgnoreCase); i++)
            fileName = $"{name}_{i}{extension}";
        return fileName;
    }

    /// <summary>
    /// Transliterates umlauts and replaces everything not allowed in file names by '-'
    /// </summary>
    private static string Escape(string value, string fallback)
    {
        // macOS sends umlauts as a letter followed by the dots
        var transliterated = value.Normalize(NormalizationForm.FormC)
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue")
            .Replace("Ä", "Ae").Replace("Ö", "Oe").Replace("Ü", "Ue")
            .Replace("ß", "ss").Replace("ẞ", "SS");
        var withoutAccents = string.Concat(transliterated.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

        var escaped = ForbiddenCharactersRegex().Replace(withoutAccents, "-").Trim('-', '_');
        if (escaped.Length > EscapedMaxLength)
            escaped = escaped[..EscapedMaxLength].TrimEnd('-', '_');
        return escaped.Length == 0 ? fallback : escaped;
    }
}
