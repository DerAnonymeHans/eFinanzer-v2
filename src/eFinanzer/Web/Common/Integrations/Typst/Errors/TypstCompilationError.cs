namespace eFinanzer.Common.Integrations.Typst.Errors;

/// <summary>
/// Typst rejected the document, e.g. because of a syntax error in the template or data it did not expect
/// </summary>
/// <param name="Diagnostics">Error output of Typst</param>
public record TypstCompilationError(string MainFile, string Diagnostics)
    : Error($"Compiling '{Path.GetFileName(MainFile)}' with Typst failed: {Diagnostics}");
