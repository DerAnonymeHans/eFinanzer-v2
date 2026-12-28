using System.Net.Mime;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Features.ManageReceipts.Models;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;

public static class ReceiptFileValidation
{
    public const long MaxSizeInBytes = 10 * 1024 * 1024;

    public const long MaxTotalSizeInBytes = 50 * 1024 * 1024;

    /// <summary>
    /// Keep client_max_body_size in src/deploy/nginx.conf in sync
    /// </summary>
    public const long MaxRequestSizeInBytes = MaxTotalSizeInBytes + 2 * 1024 * 1024;

    private const string FilesField = "Files";

    public static readonly IReadOnlyDictionary<string, string> ContentTypesByExtension = new Dictionary<string, string>
    {
        [".pdf"] = MediaTypeNames.Application.Pdf,
        [".png"] = MediaTypeNames.Image.Png,
        [".jpg"] = MediaTypeNames.Image.Jpeg,
        [".jpeg"] = MediaTypeNames.Image.Jpeg,
    };

    public static string GetExtension(string fileName) => Path.GetExtension(fileName).ToLowerInvariant();

    /// <summary>
    /// Does not check whether the ids exist
    /// </summary>
    public static Result Validate(ReceiptFileInput[]? receiptFiles, IEnumerable<ReceiptFileInput[]?> positionFiles,
        IFormFileCollection uploads, bool allowExisting = true)
    {
        var usedUploads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lists = positionFiles
            .Select((files, i) => (Field: $"Positions[{i}].{FilesField}", Files: files))
            .Prepend((Field: FilesField, Files: receiptFiles));
        foreach (var (field, files) in lists)
        {
            if (files is null)
                return new InvalidInputError(field, "Files are required");

            var ids = new HashSet<int>();
            for (var i = 0; i < files.Length; i++)
            {
                if (!allowExisting && files[i]?.Id is not null)
                    return new InvalidInputError($"{field}[{i}]", "A new receipt has no existing files");

                var result = ValidateFile($"{field}[{i}]", files[i], uploads, ids, usedUploads);
                if (result.IsError)
                    return result;
            }
        }

        // Otherwise an uploaded file would get lost unnoticed
        if (uploads.Count != usedUploads.Count)
            return new InvalidInputError(FilesField, "Every uploaded file must be the content of a file of the receipt or a position");

        if (uploads.Sum(x => x.Length) > MaxTotalSizeInBytes)
            return new InvalidInputError(FilesField, $"The uploaded files must not be larger than {MaxTotalSizeInBytes / 1024 / 1024} MB in total");

        return Result.Ok();
    }

    private static Result ValidateFile(string field, ReceiptFileInput? file, IFormFileCollection uploads,
        HashSet<int> ids, HashSet<string> usedUploads)
    {
        if (file is null || (file.Id is null && file.Content is null))
            return new InvalidInputError(field, "A new file needs a content");

        if (file.Id is not null && !ids.Add(file.Id.Value))
            return new InvalidInputError(field, $"File {file.Id} is listed more than once");

        if (file.Content is null)
            return Result.Ok();

        var upload = uploads.GetFile(file.Content);
        if (upload is null)
            return new InvalidInputError(field, $"The form contains no file '{file.Content}'");

        if (!usedUploads.Add(file.Content))
            return new InvalidInputError(field, $"The uploaded file '{file.Content}' is used more than once");

        if (!ContentTypesByExtension.ContainsKey(GetExtension(upload.FileName)))
            return new InvalidInputError(field, "File must be a PDF, PNG or JPG file (.pdf, .png, .jpg or .jpeg)");

        if (upload.Length == 0)
            return new InvalidInputError(field, "File must not be empty");

        if (upload.Length > MaxSizeInBytes)
            return new InvalidInputError(field, $"File must not be larger than {MaxSizeInBytes / 1024 / 1024} MB");

        return Result.Ok();
    }
}
