using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.ServiceSources.Messages;
using Aspire.Hosting.ServiceSources.Sources;

namespace Aspire.Hosting.ServiceSources.ExternalAppHost;

/// <summary>
/// Runs another AppHost — one the <c>"repository"</c> or <c>"path"</c> source has put on disk — as a
/// child process of this one (<c>dotnet run</c>), and presents the one endpoint it serves as this
/// service. The other AppHost keeps its own orchestrator and dashboard; this AppHost owns only the
/// process, so stopping this one stops it.
/// </summary>
internal sealed class ExternalAppHostLocalKind : ILocalResourceKind
{
    /// <summary>The <c>kind:</c> value in <c>servicesources.yaml</c> this handler is registered for.</summary>
    public const string KindName = "apphost";

    public Type ResourceType => typeof(ServiceExecutableResource);

    /// <summary>
    /// The whole verdict on the <c>apphost:</c> block, the project path included: reported before the
    /// service has added anything, rather than as a <c>dotnet run</c> failure from a child process.
    /// </summary>
    public void Validate(string serviceName, string repoRoot, object? rawConfig) =>
        Plan(serviceName, repoRoot, rawConfig).RequireCheckout();

    public IResourceBuilder<IResourceWithServiceDiscovery> Resolve(
        IDistributedApplicationBuilder builder, string serviceName, string repoRoot, object? rawConfig) =>
        Plan(serviceName, repoRoot, rawConfig).Add(builder);

    /// <summary>
    /// Unconditional: <c>apphost.port</c> is required, so the resource and its endpoint are the same
    /// cold as warm, and nothing here reads the checkout or the config.
    /// </summary>
    public bool SupportsDeferredCheckout(object? rawConfig) => true;

    public DeferredLocalResource? ResolveDeferred(
        IDistributedApplicationBuilder builder, string serviceName, string repoRoot, object? rawConfig)
    {
        var plan = Plan(serviceName, repoRoot, rawConfig);

        return new DeferredLocalResource
        {
            Service = plan.Add(builder),
            ValidateCheckout = plan.RequireCheckout,
        };
    }

    // Free of filesystem access, so the same plan serves a warm checkout and a cold one.
    private static AppHostPlan Plan(string serviceName, string repoRoot, object? rawConfig)
    {
        var options = ExternalAppHostKindOptions.Parse(serviceName, rawConfig);
        var projectPath = Path.GetFullPath(Path.Combine(repoRoot, options.Project));

        return new AppHostPlan(serviceName, options, projectPath);
    }

    private sealed record AppHostPlan(string ServiceName, ValidatedExternalAppHostOptions Options, string ProjectPath)
    {
        public void RequireCheckout()
        {
            if (!File.Exists(ProjectPath))
            {
                throw ServiceSourcesConfigurationException.For(
                    $"Service '{new Name(ServiceName)}': apphost.project '{Raw.Escaped(Options.Project)}' resolves to '{Raw.Display(ProjectPath)}', which does not exist in the service's checkout.");
            }
        }

        public IResourceBuilder<IResourceWithServiceDiscovery> Add(IDistributedApplicationBuilder builder)
        {
            var workingDirectory = Path.GetDirectoryName(ProjectPath)!;

            var resource = builder.AddResource(new ServiceExecutableResource(ServiceName, "dotnet", workingDirectory))
                .WithArgs(context =>
                {
                    context.Args.Add("run");
                    context.Args.Add(Options.SingleFile ? "--file" : "--project");
                    context.Args.Add(ProjectPath);

                    if (Options.LaunchProfile is not null)
                    {
                        context.Args.Add("--launch-profile");
                        context.Args.Add(Options.LaunchProfile);
                    }

                    if (Options.Args.Length > 0)
                    {
                        context.Args.Add("--");
                        foreach (var arg in Options.Args)
                        {
                            context.Args.Add(arg);
                        }
                    }
                })
                .WithEndpoint(targetPort: Options.Port, scheme: Options.Scheme, name: Options.Scheme);

            foreach (var (name, value) in Options.Env)
            {
                resource.WithEnvironment(name, value);
            }

            return resource;
        }
    }
}
