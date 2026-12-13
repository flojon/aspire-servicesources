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

    /// <summary>
    /// When this service should be used as already running rather than started: its <c>mode</c> is
    /// <c>attach</c>, or <c>auto</c> and something already accepts connections on its host and port.
    /// Asked by the source before it pays for a checkout, because an attached AppHost needs none.
    /// </summary>
    /// <returns>The address to use, or <see langword="null"/> to run the AppHost.</returns>
    internal static Uri? AttachTarget(string serviceName, object? rawConfig, Func<string, int, bool>? isListening = null)
    {
        var options = ExternalAppHostKindOptions.Parse(serviceName, rawConfig);
        var attach = options.Mode switch
        {
            ExternalAppHostMode.Attach => true,
            ExternalAppHostMode.Auto => (isListening ?? IsListening)(options.Host, options.Port),
            _ => false,
        };

        return attach ? new UriBuilder(options.Scheme, options.Host, options.Port).Uri : null;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IDistributedApplicationBuilder, Dictionary<string, string>> Owners = new();

    /// <summary>
    /// Settles whether this service shares an AppHost process another service of this builder already
    /// owns: the same project file, launch profile, arguments and environment, in the same checkout
    /// directory (which services of one shared repository have in common). The first service to ask
    /// owns the process and gets <see langword="null"/>; each later one gets the address the owner
    /// serves its own port on, to be used as already running.
    /// </summary>
    /// <remarks>
    /// Pure bookkeeping over <paramref name="repoRoot"/>, which is only ever used as a path — it is
    /// the same string before and after the clone, so the deferred and eager paths agree on the key.
    /// </remarks>
    internal static Uri? TryShare(
        IDistributedApplicationBuilder builder, string serviceName, string repoRoot, object? rawConfig)
    {
        var options = ExternalAppHostKindOptions.Parse(serviceName, rawConfig);
        var key = string.Join(
            '\0',
            Path.GetFullPath(Path.Combine(repoRoot, options.Project)),
            options.LaunchProfile ?? "",
            string.Join('\u0001', options.Args),
            string.Join('\u0001', options.Env.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"{e.Key}={e.Value}")));

        var owners = Owners.GetValue(builder, static _ => new Dictionary<string, string>());
        lock (owners)
        {
            if (!owners.TryGetValue(key, out var owner) || string.Equals(owner, serviceName, StringComparison.Ordinal))
            {
                owners[key] = serviceName;
                return null;
            }
        }

        return new UriBuilder(options.Scheme, "localhost", options.Port).Uri;
    }

    private static bool IsListening(string host, int port)
    {
        try
        {
            using var client = new System.Net.Sockets.TcpClient();
            return client.ConnectAsync(host, port).Wait(TimeSpan.FromMilliseconds(500)) && client.Connected;
        }
        catch (Exception)
        {
            return false;
        }
    }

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
        if (options.Mode == ExternalAppHostMode.Attach)
        {
            // The source answers an attached service from AttachTarget before it gets here.
            throw new InvalidOperationException(
                $"Service '{serviceName}': an apphost in attach mode starts nothing, so there is no resource for the handler to build.");
        }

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
