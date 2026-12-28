namespace eFinanzer.Common.Integrations.PdfSeal.Errors;

/// <summary>
/// The certificate is missing or invalid
/// </summary>
public record PdfSealConfigurationError(string Reason) : Error($"PDFs can't be sealed: {Reason}");
