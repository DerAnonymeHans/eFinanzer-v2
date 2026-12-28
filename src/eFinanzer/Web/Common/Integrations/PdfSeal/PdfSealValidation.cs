namespace eFinanzer.Common.Integrations.PdfSeal;

/// <param name="Problem">Null if the seal is valid</param>
/// <param name="SealedAt">Only set if the seal is valid</param>
public record PdfSealValidation(PdfSealProblem? Problem, DateTimeOffset? SealedAt);

public enum PdfSealProblem
{
    /// <summary>
    /// The file is no PDF or has no seal
    /// </summary>
    NotSealed,

    /// <summary>
    /// Sealed or signed by someone else, possibly with a certificate of the same name
    /// </summary>
    UnknownCertificate,

    /// <summary>
    /// Changed after it was sealed, which includes anything added to it
    /// </summary>
    Altered,
}
