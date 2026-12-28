using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eFinanzer.Common.Integrations.Typst;

public static class RegistrationExtensions
{
    public static IServiceCollection AddTypst(this IServiceCollection services)
    {
        // Not validated on start, so the app still runs on machines without Typst until a PDF is rendered
        services.AddOptions<TypstOptions>()
            .BindConfiguration(TypstOptions.SectionName)
            .ValidateDataAnnotations();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITypstRenderClient, TypstRenderClient>();

        return services;
    }
}
