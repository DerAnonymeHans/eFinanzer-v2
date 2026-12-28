using eFinanzer.Features.ManageReceipts.Tasks.CreateReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.DeleteReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipt;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceiptCorrespondents;
using eFinanzer.Features.ManageReceipts.Tasks.GetReceipts;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptDocuments;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptFiles;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;
using eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptTemplates;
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
        services.AddScoped<IGetReceiptCorrespondentsTask, GetReceiptCorrespondentsTask>();
        services.AddScoped<IUpdateReceiptTask, UpdateReceiptTask>();
        services.AddScoped<IDeleteReceiptTask, DeleteReceiptTask>();
        services.AddScoped<IManageReceiptFilesTask, ManageReceiptFilesTask>();
        services.AddScoped<IManageReceiptTemplatesTask, ManageReceiptTemplatesTask>();
        services.AddScoped<IManageReceiptSignaturesTask, ManageReceiptSignaturesTask>();
        services.AddScoped<IManageReceiptDocumentsTask, ManageReceiptDocumentsTask>();

        // Not validated on start, so the app still runs without a key until a receipt is signed
        services.AddOptions<ReceiptSigningOptions>()
            .BindConfiguration(ReceiptSigningOptions.SectionName);
        services.AddSingleton<IReceiptSigner, ReceiptSigner>();

        return services;
    }
}
