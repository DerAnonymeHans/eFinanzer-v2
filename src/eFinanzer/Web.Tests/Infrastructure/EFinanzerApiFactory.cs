using eFinanzer.Common.Integrations.Keycloak.Clients.UserClient;
using eFinanzer.Common.Integrations.Keycloak.Constants;
using eFinanzer.Common.Integrations.PdfSeal;
using eFinanzer.Common.Integrations.Typst;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace eFinanzer.Tests.Infrastructure;

/// <summary>
/// Runs the app against the test database, with <see cref="TestAuthHandler"/> instead of Keycloak tokens and a
/// substituted Keycloak admin client and Typst renderer. Files are stored in a temporary directory, which is deleted on dispose.
/// </summary>
public class EFinanzerApiFactory(DatabaseFixture database) : WebApplicationFactory<Program>
{
    public IKeycloakUserClient KeycloakUserClient { get; } = Substitute.For<IKeycloakUserClient>();

    /// <summary>
    /// Substituted, so tests do not need the Typst CLI
    /// </summary>
    public ITypstRenderClient TypstRenderClient { get; } = Substitute.For<ITypstRenderClient>();

    public TemporaryDirectory FileStorage { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", database.ConnectionString);
        builder.UseSetting("FileStorage:BasePath", FileStorage.Path);
        builder.UseSetting("ReceiptSigning:PrivateKey", TestReceiptSigner.PrivateKey);

        builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(TestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

            services.RemoveAll<IKeycloakUserClient>();
            services.AddSingleton(KeycloakUserClient);

            services.RemoveAll<ITypstRenderClient>();
            services.AddSingleton(TypstRenderClient);

            // The secrets file of the developer may contain a certificate
            services.PostConfigure<PdfSealOptions>(x => (x.Certificate, x.FormerCertificates) = (null, []));
        });
    }

    /// <summary>
    /// Client authenticated as a user in the given groups
    /// </summary>
    public HttpClient CreateAuthorizedClient(params string[] groupPaths)
    {
        if (groupPaths.Length == 0)
        {
            // Any group is enough for a default authorized client
            groupPaths = [KeycloakGroups.AccountingUnitsGroup];
        }
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.GroupsHeader, string.Join(',', groupPaths));
        return client;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        FileStorage.Dispose();
    }

}
