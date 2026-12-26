using eFinanzer.Common.Integrations.Typst;
using eFinanzer.Common.Integrations.Typst.Errors;
using eFinanzer.Common.Results.Errors;
using eFinanzer.Common.Tasks.HandleFileStorage;
using eFinanzer.Common.Tasks.HandleFileStorage.Errors;

namespace eFinanzer.Common.Tasks.RenderPdf;

public interface IRenderPdfTask
{
    /// <summary>
    /// Renders a Typst template from the file storage to a PDF. The input is passed as JSON (camelCase), the
    /// template reads it with <c>#let data = json(bytes(sys.inputs.jsonInput))</c>. The directory of the template is
    /// the Typst project root, so the template can use files next to it (imports, images, fonts), but nothing outside.
    /// </summary>
    /// <param name="templatePath">Path of the <c>.typ</c> file relative to the file storage</param>
    /// <param name="additionalFiles">Files of the file storage outside the template directory the template may read:
    /// the path in the Typst project root, e.g. <c>logo.png</c> (read as <c>/logo.png</c>), mapped to the path
    /// relative to the file storage. They replace files of the template directory with the same path. With any, the
    /// template directory and these files are copied to a temporary project root, which is deleted afterwards.</param>
    /// <returns>The PDF, an <see cref="InvalidFilePathError"/>, a <see cref="NotFoundError"/> if the template or an
    /// additional file does not exist, a <see cref="FileStorageError"/> if copying failed, or an error of
    /// <see cref="ITypstRenderClient.CompilePdf"/></returns>
    Task<Result<byte[]>> Render<TInput>(string templatePath, TInput input,
        IReadOnlyDictionary<string, string>? additionalFiles, CancellationToken ct);
}

public class RenderPdfTask(
    IHandleFileStorageTask fileStorageTask,
    ITypstRenderClient typstRenderClient,
    ILogger<RenderPdfTask> logger
    ) : IRenderPdfTask
{
    private const string TemplateEntity = "Template";
    private const string FileEntity = "File";

    public async Task<Result<byte[]>> Render<TInput>(string templatePath, TInput input,
        IReadOnlyDictionary<string, string>? additionalFiles, CancellationToken ct)
    {
        var pathResult = fileStorageTask.GetAbsolutePath(templatePath);
        if (pathResult.IsError)
            return pathResult.Error;

        var absoluteTemplatePath = pathResult.Value;
        if (!File.Exists(absoluteTemplatePath))
            return new NotFoundError(TemplateEntity, templatePath);

        var templateDirectory = Path.GetDirectoryName(absoluteTemplatePath)!;
        if (additionalFiles is null || additionalFiles.Count == 0)
            return await typstRenderClient.CompilePdf(absoluteTemplatePath, templateDirectory, input, ct);

        var sourcesResult = ResolveAdditionalFiles(additionalFiles);
        if (sourcesResult.IsError)
            return sourcesResult.Error;

        var root = Directory.CreateTempSubdirectory("efinanzer-render-");
        try
        {
            var copyResult = CopyToRoot(templatePath, templateDirectory, sourcesResult.Value, root.FullName);
            if (copyResult.IsError)
                return copyResult.Error;

            var mainFile = Path.Combine(root.FullName, Path.GetFileName(absoluteTemplatePath));
            return await typstRenderClient.CompilePdf(mainFile, root.FullName, input, ct);
        }
        finally
        {
            TryDelete(root);
        }
    }

    /// <summary>
    /// Absolute source and target path below the root of every additional file
    /// </summary>
    private Result<List<(string Source, string RootPath)>> ResolveAdditionalFiles(
        IReadOnlyDictionary<string, string> additionalFiles)
    {
        var resolved = new List<(string, string)>();
        foreach (var (rootPath, storagePath) in additionalFiles)
        {
            // Fixed names chosen by the caller, checked anyway so a file can never be written outside the root
            if (string.IsNullOrWhiteSpace(rootPath) || Path.IsPathRooted(rootPath) ||
                rootPath.Split('/', '\\').Any(x => x is "" or "." or ".."))
                throw new ArgumentException($"'{rootPath}' is not a relative path below the project root",
                    nameof(additionalFiles));

            var sourceResult = fileStorageTask.GetAbsolutePath(storagePath);
            if (sourceResult.IsError)
                return sourceResult.Error;

            if (!File.Exists(sourceResult.Value))
                return new NotFoundError(FileEntity, storagePath);

            resolved.Add((sourceResult.Value, rootPath));
        }

        return resolved;
    }

    private Result CopyToRoot(string templatePath, string templateDirectory,
        List<(string Source, string RootPath)> additionalFiles, string root)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(templateDirectory, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(root, Path.GetRelativePath(templateDirectory, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }

            foreach (var (source, rootPath) in additionalFiles)
            {
                var target = Path.Combine(root, rootPath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
            }

            return Result.Ok();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "Copying the files to render {TemplatePath} failed", templatePath);
            return new FileStorageError(templatePath, exception.Message);
        }
    }

    private void TryDelete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Deleting the temporary render directory {Directory} failed", directory.FullName);
        }
    }
}
