using System.Security.Cryptography;
using eFinanzer.Common.Database;
using eFinanzer.Common.Database.Models;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Errors;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles.Models;
using Microsoft.EntityFrameworkCore;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;

public interface IManageReceiptFilesTask
{
    /// <summary>
    /// Stores the files by their names, or none if one of them fails
    /// </summary>
    Task<Result> Store(string accountingUnitKey, string fiscalYearKey, string number,
        IReadOnlyDictionary<string, IFormFile> files, CancellationToken ct);

    /// <summary>
    /// Deletes the files from the storage. Failures are only logged.
    /// </summary>
    void Delete(string accountingUnitKey, string fiscalYearKey, string number, IEnumerable<string> fileNames);

    Task<Result<ReceiptFileContent>> Load(string accountingUnitKey, string fiscalYearKey, string number,
        string fileName, CancellationToken ct);

    /// <summary>
    /// Hashes for <see cref="IStoredFile.Sha256"/>
    /// </summary>
    Task<Dictionary<IFormFile, string>> ComputeHashes(IFormFileCollection uploads, CancellationToken ct);

    /// <summary>
    /// Fails if a file is missing in the storage or differs from its <see cref="IStoredFile.Sha256"/>
    /// </summary>
    Task<Result> VerifyHashes(string accountingUnitKey, string fiscalYearKey, string number,
        IEnumerable<IStoredFile> files, CancellationToken ct);

    /// <summary>
    /// Deletes all files of the receipt, but not their entries
    /// </summary>
    Result DeleteReceiptFolder(string accountingUnitKey, string fiscalYearKey, string number);
}

/// <summary>
/// Stores files in <c>accounting-units/{accounting unit}/fiscal-years/{fiscal year}/{receipt number}/</c>
/// </summary>
public class ManageReceiptFilesTask(
    EFinanzerDbContext context,
    IHandleFileStorageTask fileStorageTask,
    ILogger<ManageReceiptFilesTask> logger
    ) : IManageReceiptFilesTask
{
    public async Task<Result> Store(string accountingUnitKey, string fiscalYearKey, string number,
        IReadOnlyDictionary<string, IFormFile> files, CancellationToken ct)
    {
        var storedNames = new List<string>();
        try
        {
            foreach (var (fileName, file) in files)
            {
                var path = GetFilePath(accountingUnitKey, fiscalYearKey, number, fileName);
                await using var content = file.OpenReadStream();
                var result = await fileStorageTask.Save(path, content, ct);
                if (result.IsError)
                {
                    logger.LogError("Saving the receipt file {FilePath} failed: {Error}", path, result.Error);
                    Delete(accountingUnitKey, fiscalYearKey, number, storedNames);
                    return new SaveReceiptFileError(path, result.Error);
                }

                storedNames.Add(fileName);
            }
        }
        catch
        {
            Delete(accountingUnitKey, fiscalYearKey, number, storedNames);
            throw;
        }

        return Result.Ok();
    }

    public void Delete(string accountingUnitKey, string fiscalYearKey, string number, IEnumerable<string> fileNames)
    {
        foreach (var fileName in fileNames)
        {
            var path = GetFilePath(accountingUnitKey, fiscalYearKey, number, fileName);
            var result = fileStorageTask.Delete(path);
            if (result.IsError)
                logger.LogError("Deleting the receipt file {FilePath} failed: {Error}", path, result.Error);
        }
    }

    public async Task<Result<ReceiptFileContent>> Load(string accountingUnitKey, string fiscalYearKey, string number,
        string fileName, CancellationToken ct)
    {
        number = ReceiptValidation.NormalizeNumber(number);

        // Only names with an entry are safe to use in a path
        var exists = await context.Receipts
            .Where(x => x.AccountingUnitKey == accountingUnitKey && x.FiscalYearKey == fiscalYearKey && x.Number == number)
            .AnyAsync(x => x.Files!.Any(f => f.FileName == fileName) ||
                           x.Positions!.Any(p => p.Files!.Any(f => f.FileName == fileName)), ct);
        if (!exists)
            return new NotFoundError(nameof(ReceiptFile), $"{accountingUnitKey}/{fiscalYearKey}/{number}/{fileName}");

        var openResult = await Open(GetFilePath(accountingUnitKey, fiscalYearKey, number, fileName), ct);
        if (openResult.IsError)
            return openResult.Error;

        return new ReceiptFileContent(openResult.Value,
            ReceiptFileValidation.ContentTypesByExtension[ReceiptFileValidation.GetExtension(fileName)]);
    }

    public async Task<Dictionary<IFormFile, string>> ComputeHashes(IFormFileCollection uploads, CancellationToken ct)
    {
        var hashes = new Dictionary<IFormFile, string>();
        foreach (var upload in uploads)
        {
            await using var content = upload.OpenReadStream();
            hashes[upload] = await ComputeHash(content, ct);
        }

        return hashes;
    }

    public async Task<Result> VerifyHashes(string accountingUnitKey, string fiscalYearKey, string number,
        IEnumerable<IStoredFile> files, CancellationToken ct)
    {
        foreach (var file in files)
        {
            var path = GetFilePath(accountingUnitKey, fiscalYearKey, number, file.FileName);
            var openResult = await Open(path, ct);
            if (openResult.IsError)
                return openResult.Error;

            await using var content = openResult.Value;
            if (await ComputeHash(content, ct) != file.Sha256)
            {
                logger.LogError("The receipt file {FilePath} differs from its hash {Sha256}", path, file.Sha256);
                return new ReceiptFileAlteredError(path);
            }
        }

        return Result.Ok();
    }

    private static async Task<string> ComputeHash(Stream content, CancellationToken ct)
        => Convert.ToHexStringLower(await SHA256.HashDataAsync(content, ct));

    private async Task<Result<Stream>> Open(string path, CancellationToken ct)
    {
        var loadResult = await fileStorageTask.Load(path, ct);
        if (loadResult.IsError)
        {
            logger.LogError("Loading the receipt file {FilePath} failed: {Error}", path, loadResult.Error);
            return new LoadReceiptFileError(path, loadResult.Error);
        }

        return loadResult;
    }

    public Result DeleteReceiptFolder(string accountingUnitKey, string fiscalYearKey, string number)
    {
        var path = GetFolderPath(accountingUnitKey, fiscalYearKey, number);
        var result = fileStorageTask.DeleteDirectory(path);
        if (result.IsError)
        {
            logger.LogError("Deleting the receipt folder {FolderPath} failed: {Error}", path, result.Error);
            return new DeleteReceiptFileError(path, result.Error);
        }

        return Result.Ok();
    }

    private static string GetFolderPath(string accountingUnitKey, string fiscalYearKey, string number)
        => Path.Combine("accounting-units", accountingUnitKey, "fiscal-years", fiscalYearKey, number);

    private static string GetFilePath(string accountingUnitKey, string fiscalYearKey, string number, string fileName)
        => Path.Combine(GetFolderPath(accountingUnitKey, fiscalYearKey, number), fileName);
}
