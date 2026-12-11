using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptReceivers;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;
using eFinanzer.Features.ManageReceipts.Tasks.UpdateReceipt;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eFinanzer.Features.ManageReceipts;

public static class RegistrationExtensions
{
    public static IServiceCollection AddManageReceipts(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ICreateReceiptTask, CreateReceiptTask>();
        services.AddScoped<IGetReceiptsTask, GetReceiptsTask>();
        services.AddScoped<IGetReceiptTask, GetReceiptTask>();
        services.AddScoped<IGetReceiptReceiversTask, GetReceiptReceiversTask>();
        services.AddScoped<IUpdateReceiptTask, UpdateReceiptTask>();
        services.AddScoped<IDeleteReceiptTask, DeleteReceiptTask>();

        return services;
    }
}
