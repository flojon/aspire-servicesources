using Aspire.Hosting.ServiceSources.Catalog;
using Aspire.Hosting.ServiceSources.ExternalAppHost;

namespace Aspire.Hosting.ServiceSources;

/// <summary>
/// Adds external-AppHost support to <c>AddService()</c>'s <c>"repository"</c> and <c>"path"</c> sources.
/// </summary>
public static class ExternalAppHostServiceSourcesBuilderExtensions
{
    /// <summary>
    /// Configures this code-declared service to run another AppHost as a child process, through a
    /// typed options handle instead of a raw dictionary. Sugar over <c>WithKind("apphost", …)</c>.
    /// </summary>
    /// <example>
    /// <code>
    /// catalog.AddService("orders")
    ///     .WithRepository("https://github.com/acme/orders")
    ///     .AsAppHost(o => o.WithProject("src/Orders.AppHost/Orders.AppHost.csproj").WithPort(5100));
    /// </code>
    /// </example>
    [AspireExport(RunSyncOnBackgroundThread = true)]
    public static ServiceDefinitionBuilder AsAppHost(
        this ServiceDefinitionBuilder builder, Action<ExternalAppHostKindOptionsBuilder> configure)
    {
        var options = new ExternalAppHostKindOptionsBuilder();
        configure(options);
        return builder.WithKind(ExternalAppHostLocalKind.KindName, options.Build());
    }
}
