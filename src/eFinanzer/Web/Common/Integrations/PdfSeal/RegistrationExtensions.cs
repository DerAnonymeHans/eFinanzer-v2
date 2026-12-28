namespace eFinanzer.Common.Integrations.PdfSeal;

public static class RegistrationExtensions
{
    public static IServiceCollection AddPdfSeal(this IServiceCollection services)
    {
        // Not validated on start, so the app still runs without a certificate until a PDF has to be sealed
        services.AddOptions<PdfSealOptions>()
            .BindConfiguration(PdfSealOptions.SectionName);

        services.AddSingleton<IPdfSealer, PdfSealer>();

        return services;
    }
}
