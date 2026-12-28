namespace eFinanzer.Common.Integrations.PdfSeal.Errors;

public record PdfSealError(string Reason) : Error($"The PDF could not be sealed: {Reason}");
