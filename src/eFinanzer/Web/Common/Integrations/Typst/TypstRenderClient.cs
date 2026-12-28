using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using eFinanzer.Common.Integrations.Typst.Errors;
using Microsoft.Extensions.Options;

namespace eFinanzer.Common.Integrations.Typst;

public interface ITypstRenderClient
{
    /// <summary>
    /// Compiles the Typst file to a PDF
    /// </summary>
    /// <param name="mainFilePath">Absolute path of the Typst file to compile</param>
    /// <param name="rootDirectory">Absolute path of the Typst project root. It has to contain the main file. Typst
    /// cannot read files outside of it, so imports and assets have to be below it too.</param>
    /// <param name="input">Serialized to JSON (camelCase, enums as strings) and passed as the single input
    /// <see cref="TypstRenderClient.JsonInputKey"/>. Read in Typst with
    /// <c>#let data = json(bytes(sys.inputs.jsonInput))</c>.</param>
    /// <returns>The PDF, a <see cref="TypstCompilationError"/> if Typst rejected the document or a
    /// <see cref="TypstTimeoutError"/></returns>
    Task<Result<byte[]>> CompilePdf<TInput>(string mainFilePath, string rootDirectory, TInput input,
        CancellationToken ct);
}

/// <summary>
/// Runs the Typst CLI at <see cref="TypstOptions.ExecutablePath"/> as a child process. A singleton, so
/// <see cref="TypstOptions.MaxConcurrency"/> applies to the whole app.
/// </summary>
/// <remarks>
/// The input is passed on the command line, which is limited to about 32 KB on Windows and 128 KB per argument on
/// Linux. If documents ever get larger, the input has to be written to a file below the root directory instead.
/// </remarks>
public sealed class TypstRenderClient(IOptions<TypstOptions> options, ILogger<TypstRenderClient> logger)
    : ITypstRenderClient, IDisposable
{
    public const string JsonInputKey = "jsonInput";
    public const string ReceiptSigningKeySetting = "ReceiptSigning:PrivateKey";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly TypstOptions _options = options.Value;
    private readonly SemaphoreSlim _concurrencyGate = new(options.Value.MaxConcurrency);

    public async Task<Result<byte[]>> CompilePdf<TInput>(string mainFilePath, string rootDirectory, TInput input,
        CancellationToken ct)
    {
        var jsonInput = JsonSerializer.Serialize(input, JsonOptions);

        await _concurrencyGate.WaitAsync(ct);
        try
        {
            return await RunTypst(mainFilePath, rootDirectory, jsonInput, ct);
        }
        finally
        {
            _concurrencyGate.Release();
        }
    }

    private async Task<Result<byte[]>> RunTypst(string mainFilePath, string rootDirectory, string jsonInput,
        CancellationToken ct)
    {
        var startInfo = new ProcessStartInfo(_options.ExecutablePath)
        {
            WorkingDirectory = rootDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // ArgumentList escapes every argument, so paths with spaces and the JSON input arrive unchanged.
        // "-" writes the PDF to stdout, so no output file has to be cleaned up.
        string[] arguments =
        [
            "compile", mainFilePath, "-",
            "--format", "pdf",
            "--root", rootDirectory,
            "--diagnostic-format", "short",
            "--input", $"{JsonInputKey}={jsonInput}",
        ];
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        RemoveSigningKey(startInfo.Environment);

        Process process;
        try
        {
            process = Process.Start(startInfo)
                      ?? throw new InvalidOperationException("Typst process could not be started");
        }
        catch (Win32Exception exception)
        {
            // A configuration problem, not a problem of the document
            throw new InvalidOperationException(
                $"Typst could not be started from '{_options.ExecutablePath}'. Check '{TypstOptions.SectionName}:ExecutablePath'.",
                exception);
        }

        using (process)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(_options.Timeout);

            using var pdf = new MemoryStream();
            // Both streams are read at the same time, otherwise Typst blocks as soon as the buffer of the unread one
            // is full. Stdout is copied as bytes, decoding it as text would corrupt the PDF.
            var stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(pdf, timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);

            try
            {
                await Task.WhenAll(stdoutTask, stderrTask, process.WaitForExitAsync(timeout.Token));
            }
            catch (OperationCanceledException)
            {
                // Cancelling the wait does not stop the process
                TryKill(process);
                if (ct.IsCancellationRequested)
                    throw;

                logger.LogError("Typst did not compile {MainFile} within {Timeout}", mainFilePath, _options.Timeout);
                return new TypstTimeoutError(mainFilePath, _options.Timeout);
            }

            var diagnostics = (await stderrTask).Trim();
            if (process.ExitCode != 0)
            {
                logger.LogError("Typst failed to compile {MainFile} with exit code {ExitCode}: {Diagnostics}",
                    mainFilePath, process.ExitCode, diagnostics);
                return new TypstCompilationError(mainFilePath, diagnostics);
            }

            if (diagnostics.Length > 0)
                logger.LogWarning("Typst compiled {MainFile} with warnings: {Diagnostics}", mainFilePath, diagnostics);

            return pdf.ToArray();
        }
    }

    /// <summary>
    /// Child processes inherit the environment, but Typst must not know the receipt signing key
    /// </summary>
    public static void RemoveSigningKey(IDictionary<string, string?> environment)
    {
        // .NET reads configuration from the environment with any casing and either separator
        var names = environment.Keys
            .Where(x => x.Replace("__", ":").Equals(ReceiptSigningKeySetting, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in names)
            environment.Remove(name);
    }

    private void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited
        }
        catch (Win32Exception exception)
        {
            logger.LogWarning(exception, "Could not kill Typst process {ProcessId}", process.Id);
        }
    }

    public void Dispose() => _concurrencyGate.Dispose();
}
