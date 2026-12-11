using eFinanzer.Features.GetFiscalYearOverview.Tasks.GetFiscalYearTotalAmounts;

namespace eFinanzer.Features.GetFiscalYearOverview;

public static class RegistrationExtensions
{
    public static IServiceCollection AddGetFiscalYearOverview(this IServiceCollection services)
    {
        services.AddScoped<IGetFiscalYearTotalAmountsTask, GetFiscalYearTotalAmountsTask>();

        return services;
    }
}
