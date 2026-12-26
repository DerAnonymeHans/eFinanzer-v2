namespace eFinanzer.Common.Integrations.Typst.Errors;

/// <summary>
/// Typst did not finish within <see cref="TypstOptions.Timeout"/> and was killed
/// </summary>
public record TypstTimeoutError(string MainFile, TimeSpan Timeout)
    : Error($"Compiling '{Path.GetFileName(MainFile)}' with Typst did not finish within {Timeout.TotalSeconds} seconds");
