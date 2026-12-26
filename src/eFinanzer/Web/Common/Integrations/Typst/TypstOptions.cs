using System.ComponentModel.DataAnnotations;

namespace eFinanzer.Common.Integrations.Typst;

/// <summary>
/// Configuration section <c>Typst</c>. The executable path belongs into the secrets file, because it differs per
/// machine (e.g. <c>typst</c> on the PATH locally, <c>/usr/local/bin/typst</c> in the docker image).
/// </summary>
public class TypstOptions
{
    public const string SectionName = "Typst";

    /// <summary>
    /// Path to the Typst CLI, or just <c>typst</c> if it is on the PATH
    /// </summary>
    [Required]
    public string ExecutablePath { get; set; } = null!;

    /// <summary>
    /// A compilation running longer is killed
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Compilations running at the same time. Further ones wait, so a burst of requests cannot exhaust the CPU.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int MaxConcurrency { get; set; } = 4;
}
