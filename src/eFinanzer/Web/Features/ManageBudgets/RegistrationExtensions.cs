using eFinanzer.Features.ManageBudgets.Tasks.ApproveBudget;
using eFinanzer.Features.ManageBudgets.Tasks.CreateBudget;
using eFinanzer.Features.ManageBudgets.Tasks.DeleteBudget;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudget;
using eFinanzer.Features.ManageBudgets.Tasks.GetBudgets;
using eFinanzer.Features.ManageBudgets.Tasks.UpdateBudget;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eFinanzer.Features.ManageBudgets;

public static class RegistrationExtensions
{
    public static IServiceCollection AddManageBudgets(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IGetBudgetsTask, GetBudgetsTask>();
        services.AddScoped<IGetBudgetTask, GetBudgetTask>();
        services.AddScoped<ICreateBudgetTask, CreateBudgetTask>();
        services.AddScoped<IUpdateBudgetTask, UpdateBudgetTask>();
        services.AddScoped<IApproveBudgetTask, ApproveBudgetTask>();
        services.AddScoped<IDeleteBudgetTask, DeleteBudgetTask>();

        return services;
    }
}
