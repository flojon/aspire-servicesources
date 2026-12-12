namespace Aspire.Hosting.ServiceSources.ExternalAppHost;

/// <summary>
/// A fluent handle over a service's <c>apphost:</c> options — the typed alternative to passing a
/// dictionary to <c>WithKind("apphost", …)</c>. Writes into an internal
/// <see cref="ExternalAppHostKindOptions"/>, validated at resolve time like a yaml block.
/// </summary>
[AspireExport(ExposeMethods = true)]
public sealed class ExternalAppHostKindOptionsBuilder
{
    private readonly ExternalAppHostKindOptions _options = new();

    internal ExternalAppHostKindOptionsBuilder()
    {
    }

    /// <summary>"run" (default), "attach" (use an AppHost that is already running) or "auto" (attach when one is).</summary>
    public ExternalAppHostKindOptionsBuilder WithMode(string mode)
    {
        _options.Mode = mode;
        return this;
    }

    /// <summary>The host an attached AppHost serves on. Defaults to "localhost".</summary>
    public ExternalAppHostKindOptionsBuilder WithHost(string host)
    {
        _options.Host = host;
        return this;
    }

    /// <summary>The other AppHost's <c>.csproj</c> or single-file <c>.cs</c>, relative to the checkout root.</summary>
    public ExternalAppHostKindOptionsBuilder WithProject(string project)
    {
        _options.Project = project;
        return this;
    }

    /// <summary>The launch profile of the other AppHost to run with.</summary>
    public ExternalAppHostKindOptionsBuilder WithLaunchProfile(string launchProfile)
    {
        _options.LaunchProfile = launchProfile;
        return this;
    }

    /// <summary>Extra arguments for the other AppHost itself.</summary>
    public ExternalAppHostKindOptionsBuilder WithArgs(string[] args)
    {
        _options.Args = args;
        return this;
    }

    /// <summary>
    /// Sets an environment variable on the other AppHost's process, e.g. to move its dashboard off the
    /// port this AppHost's own dashboard uses.
    /// </summary>
    public ExternalAppHostKindOptionsBuilder WithEnvironment(string name, string value)
    {
        (_options.Env ??= new Dictionary<string, string>())[name] = value;
        return this;
    }

    /// <summary>The fixed port the other AppHost serves the service on.</summary>
    public ExternalAppHostKindOptionsBuilder WithPort(int port)
    {
        _options.Port = port;
        return this;
    }

    /// <summary>The scheme served on <see cref="WithPort(int)"/> — "http" or "https". Defaults to "http".</summary>
    public ExternalAppHostKindOptionsBuilder WithScheme(string scheme)
    {
        _options.Scheme = scheme;
        return this;
    }

    internal ExternalAppHostKindOptions Build() => _options;
}
