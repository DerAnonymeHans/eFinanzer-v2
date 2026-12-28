using System.Buffers;
using System.Text;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;

/// <summary>
/// Uploads keep their name in the storage. The names of downloads are up to the frontend.
/// </summary>
public static class ReceiptFileNaming
{
    private const int StorageNameMaxLength = 100;

    /// <summary>
    /// Invalid on Windows or used as path separators
    /// </summary>
    private static readonly SearchValues<char> ForbiddenCharacters = SearchValues.Create("<>:\"/\\|?*");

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
    /// Appends a number if the name is used already, e.g. <c>_2</c>
    /// </summary>
    private static string MakeUnique(string name, string extension, IReadOnlyCollection<string> existingNames)
    {
        var fileName = name + extension;
        for (var i = 2; existingNames.Contains(fileName, StringComparer.OrdinalIgnoreCase); i++)
            fileName = $"{name}_{i}{extension}";
        return fileName;
    }
}
