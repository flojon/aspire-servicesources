using Aspire.Hosting.ServiceSources.Messages;
using Aspire.Hosting.ServiceSources.Sources;

namespace Aspire.Hosting.ServiceSources.ExternalAppHost;

/// <summary>
/// The <c>apphost:</c> block of a service's <c>servicesources.yaml</c> entry — how to run another
/// AppHost, checked out by the <c>"repository"</c> or <c>"path"</c> source, as a child process of this
/// one. Deserialized from the opaque per-kind config block by <see cref="LocalKindConfig.Parse{T}"/>;
/// validated by <see cref="Parse"/>, which is what callers should use.
/// </summary>
internal sealed class ExternalAppHostKindOptions
{
    /// <summary>
    /// <c>run</c> (default) starts the other AppHost; <c>attach</c> never does and just uses whatever
    /// serves <see cref="Host"/>:<see cref="Port"/>, with no checkout at all; <c>auto</c> attaches when
    /// something already accepts connections there when the AppHost composes, and runs it otherwise.
    /// </summary>
    public string? Mode { get; set; }

    /// <summary>The host an attached AppHost serves on. Defaults to <c>localhost</c>; only read when attaching.</summary>
    public string? Host { get; set; }

    /// <summary>
    /// The other AppHost's project file (<c>*.csproj</c>) or single-file AppHost (<c>*.cs</c>),
    /// relative to the checkout root. Required.
    /// </summary>
    public string? Project { get; set; }

    /// <summary>
    /// A launch profile of that AppHost to run with (<c>dotnet run --launch-profile</c>). Without one
    /// <c>dotnet run</c> picks the first profile, which is also what running it by hand does.
    /// </summary>
    public string? LaunchProfile { get; set; }

    /// <summary>Extra arguments passed to the other AppHost itself, after <c>--</c>.</summary>
    public string[]? Args { get; set; }

    /// <summary>
    /// Environment variables for the other AppHost's process — the way to give it a dashboard and
    /// resource-service port of its own when its launch profile would collide with this AppHost's.
    /// </summary>
    public Dictionary<string, string>? Env { get; set; }

    /// <summary>
    /// The port the other AppHost exposes the service on — the one endpoint of it that consumers of
    /// this service reach. The other AppHost has to bind it to a fixed port: this AppHost cannot
    /// discover an endpoint the other one's own orchestrator allocates.
    /// </summary>
    public int? Port { get; set; }

    /// <summary>The scheme served on <see cref="Port"/> — <c>http</c> or <c>https</c>. Defaults to <c>http</c>.</summary>
    public string? Scheme { get; set; }

    /// <exception cref="ServiceSourcesConfigurationException">
    /// The block is missing, malformed or contains an unknown property, names no project or one
    /// outside the checkout or of another kind than <c>.csproj</c>/<c>.cs</c>, omits
    /// <see cref="Port"/> or gives an out-of-range one, sets <see cref="Scheme"/> to anything but
    /// <c>http</c>/<c>https</c>, or names an environment variable with an empty name.
    /// </exception>
    public static ValidatedExternalAppHostOptions Parse(string serviceName, object? rawConfig)
    {
        var options = LocalKindConfig.Parse<ExternalAppHostKindOptions>(rawConfig, serviceName)
            ?? throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}' has kind 'apphost' but its 'apphost:' block is missing or empty. It must name the other AppHost and the port it serves the service on, e.g. 'project: src/Orders.AppHost/Orders.AppHost.csproj' and 'port: 5100'.");

        var mode = ValidateMode(serviceName, options.Mode);
        var host = string.IsNullOrWhiteSpace(options.Host) ? "localhost" : options.Host.Trim();

        // Attaching starts nothing, so there is no project to name.
        var (project, singleFile) = mode == ExternalAppHostMode.Attach && string.IsNullOrWhiteSpace(options.Project)
            ? ("", false)
            : ValidateProject(serviceName, options.Project);
        var port = ValidatePort(serviceName, options.Port);
        var scheme = ValidateScheme(serviceName, options.Scheme);
        var launchProfile = string.IsNullOrWhiteSpace(options.LaunchProfile) ? null : options.LaunchProfile.Trim();

        var env = ValidateEnv(serviceName, options.Env);

        return new ValidatedExternalAppHostOptions(project, singleFile, launchProfile, options.Args ?? [], env, port, scheme, mode, host);
    }

    private static ExternalAppHostMode ValidateMode(string serviceName, string? mode) =>
        mode?.Trim().ToLowerInvariant() switch
        {
            null or "" or "run" => ExternalAppHostMode.Run,
            "attach" => ExternalAppHostMode.Attach,
            "auto" => ExternalAppHostMode.Auto,
            _ => throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.mode value '{new Name(mode)}' is not supported — use 'run', 'attach' or 'auto'."),
        };

    private static (string Project, bool SingleFile) ValidateProject(string serviceName, string? project)
    {
        var trimmed = project?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': the 'apphost:' block has no 'project' entry. Set it to the other AppHost's project file (e.g. src/Orders.AppHost/Orders.AppHost.csproj) or single-file AppHost (e.g. apphost.cs), relative to the service's checkout.");
        }

        if (CheckoutRelativePath.IsAbsolute(trimmed))
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.project '{Raw.Escaped(trimmed)}' is an absolute path, but it must be relative to the root of the service's checkout. To run an AppHost somewhere else on disk, use the 'path' source ('path': {{ 'path': '...' }} in servicesources.local.json).");
        }

        if (CheckoutRelativePath.UnusableSegment(trimmed) is { } unusable)
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.project '{Raw.Escaped(trimmed)}' has a path segment '{new Name(unusable)}' — {CheckoutRelativePath.OnlyDotsAndSpacesRuleAndRemedy}");
        }

        if (CheckoutRelativePath.EscapesRoot(trimmed))
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.project '{Raw.Escaped(trimmed)}' points outside the service's checkout. It must stay within the repository.");
        }

        var extension = Path.GetExtension(trimmed);
        var singleFile = string.Equals(extension, ".cs", StringComparison.OrdinalIgnoreCase);
        if (!singleFile && !string.Equals(extension, ".csproj", StringComparison.OrdinalIgnoreCase))
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.project '{Raw.Escaped(trimmed)}' must name a .csproj project file or a single-file .cs AppHost.");
        }

        return (CheckoutRelativePath.NormalizeSeparators(trimmed), singleFile);
    }

    private static int ValidatePort(string serviceName, int? port)
    {
        if (port is null)
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': the 'apphost:' block has no 'port' entry. Set it to the fixed port the other AppHost serves the service on, so consumers referencing this service can reach it.");
        }

        if (port is < 1 or > 65535)
        {
            throw ServiceSourcesConfigurationException.For(
                $"Service '{new Name(serviceName)}': apphost.port value '{port}' is not a valid port (must be between 1 and 65535).");
        }

        return port.Value;
    }

    private static string ValidateScheme(string serviceName, string? scheme)
    {
        var trimmed = scheme?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return EndpointScheme.Http;
        }

        var normalized = trimmed.ToLowerInvariant();
        if (normalized is EndpointScheme.Http or EndpointScheme.Https)
        {
            return normalized;
        }

        throw ServiceSourcesConfigurationException.For(
            $"Service '{new Name(serviceName)}': apphost.scheme value '{new Name(scheme)}' is not supported — use '{Raw.Literal(EndpointScheme.Http)}' or '{Raw.Literal(EndpointScheme.Https)}'.");
    }

    private static IReadOnlyDictionary<string, string> ValidateEnv(string serviceName, Dictionary<string, string>? env)
    {
        if (env is null)
        {
            return new Dictionary<string, string>();
        }

        foreach (var name in env.Keys)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains('='))
            {
                throw ServiceSourcesConfigurationException.For(
                    $"Service '{new Name(serviceName)}': apphost.env has an entry named '{new Name(name)}', which is not a usable environment variable name.");
            }
        }

        return new Dictionary<string, string>(env, StringComparer.Ordinal);
    }
}

/// <summary>
/// An <see cref="ExternalAppHostKindOptions"/> block that has passed
/// <see cref="ExternalAppHostKindOptions.Parse"/>, every default applied.
/// </summary>
internal sealed record ValidatedExternalAppHostOptions(
    string Project,
    bool SingleFile,
    string? LaunchProfile,
    string[] Args,
    IReadOnlyDictionary<string, string> Env,
    int Port,
    string Scheme,
    ExternalAppHostMode Mode,
    string Host);

internal enum ExternalAppHostMode
{
    Run,
    Attach,
    Auto,
}
