using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.ServiceSources.ExternalAppHost;
using Aspire.Hosting.ServiceSources.Sources;
using Xunit;

namespace Aspire.Hosting.ServiceSources.Tests.ExternalAppHost;

[Trait("IO", "true")]
public class ExternalAppHostLocalKindTests
{
    private static Dictionary<object, object> Block(params (string Key, object Value)[] entries) =>
        entries.ToDictionary(e => (object)e.Key, e => e.Value);

    private static string RepoWith(params string[] files)
    {
        var root = TempDirectories.CreateSubdirectory().FullName;
        foreach (var file in files)
        {
            var path = Path.Combine(root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }

        return root;
    }

    private static IDistributedApplicationBuilder CreateBuilder() =>
        TestHelpers.CreateBuilder(TempDirectories.CreateSubdirectory().FullName);

    private static async Task<List<string?>> ArgsOf(ServiceExecutableResource resource)
    {
        var args = new List<object>();
        foreach (var annotation in resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await annotation.Callback(new CommandLineArgsCallbackContext(args));
        }

        return [.. args.Select(a => a.ToString())];
    }

    [Fact]
    public async Task Resolve_Project_RunsDotnetRunAgainstTheProjectFromItsDirectory()
    {
        var root = RepoWith("src/Orders.AppHost/Orders.AppHost.csproj");
        var builder = CreateBuilder();

        var resource = Assert.IsType<ServiceExecutableResource>(new ExternalAppHostLocalKind().Resolve(
            builder, "orders", root,
            Block(("project", "src/Orders.AppHost/Orders.AppHost.csproj"), ("port", 5100))).Resource);

        var project = Path.GetFullPath(Path.Combine(root, "src/Orders.AppHost/Orders.AppHost.csproj"));
        Assert.Equal("dotnet", resource.Command);
        Assert.Equal(Path.GetDirectoryName(project), Path.GetFullPath(resource.WorkingDirectory));
        Assert.Equal(["run", "--project", project], await ArgsOf(resource));
        Assert.Contains(builder.Resources, r => ReferenceEquals(r, resource));
    }

    [Fact]
    public async Task Resolve_SingleFileProfileArgsAndEnv_AreAllPassedOn()
    {
        var root = RepoWith("apphost.cs");

        var resource = Assert.IsType<ServiceExecutableResource>(new ExternalAppHostLocalKind().Resolve(
            CreateBuilder(), "orders", root,
            Block(
                ("project", "apphost.cs"),
                ("launchProfile", "http"),
                ("args", new List<object> { "--flag" }),
                ("env", new Dictionary<object, object> { ["ASPNETCORE_URLS"] = "http://localhost:15999" }),
                ("port", 5100))).Resource);

        var file = Path.GetFullPath(Path.Combine(root, "apphost.cs"));
        Assert.Equal(["run", "--file", file, "--launch-profile", "http", "--", "--flag"], await ArgsOf(resource));

        var env = new Dictionary<string, object>();
        var context = new EnvironmentCallbackContext(new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), env);
        foreach (var annotation in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await annotation.Callback(context);
        }

        Assert.Equal("http://localhost:15999", env["ASPNETCORE_URLS"]);
    }

    [Theory]
    [InlineData("http")]
    [InlineData("https")]
    public void Resolve_Port_BecomesTheSchemeNamedEndpoint(string scheme)
    {
        var root = RepoWith("a/A.csproj");

        var resource = new ExternalAppHostLocalKind().Resolve(
            CreateBuilder(), "orders", root, Block(("project", "a/A.csproj"), ("port", 5100), ("scheme", scheme))).Resource;

        var endpoint = Assert.Single(resource.Annotations.OfType<EndpointAnnotation>());
        Assert.Equal(scheme, endpoint.Name);
        Assert.Equal(scheme, endpoint.UriScheme);
        Assert.Equal(5100, endpoint.TargetPort);
    }

    [Fact]
    public void Validate_ProjectMissingFromTheCheckout_NamesIt()
    {
        var root = RepoWith();

        var ex = Assert.Throws<ServiceSourcesConfigurationException>(() =>
            new ExternalAppHostLocalKind().Validate("orders", root, Block(("project", "a/A.csproj"), ("port", 5100))));

        Assert.Contains("a/A.csproj", ex.Message);
        Assert.Contains("does not exist", ex.Message);
    }

    [Fact]
    public void ResolveDeferred_ColdCheckout_BuildsTheResourceAndDefersTheFileCheck()
    {
        var root = RepoWith();
        var kind = new ExternalAppHostLocalKind();
        var block = Block(("project", "a/A.csproj"), ("port", 5100));

        Assert.True(kind.SupportsDeferredCheckout(block));
        var deferred = kind.ResolveDeferred(CreateBuilder(), "orders", root, block);

        Assert.NotNull(deferred);
        Assert.Throws<ServiceSourcesConfigurationException>(() => deferred!.ValidateCheckout!());
    }

    [Theory]
    [InlineData("project", "", "no 'project'")]
    [InlineData("project", "/abs/A.csproj", "absolute path")]
    [InlineData("project", "../A.csproj", "outside")]
    [InlineData("project", "a/A.vbproj", ".csproj")]
    [InlineData("port", 0, "not a valid port")]
    [InlineData("port", 70000, "not a valid port")]
    [InlineData("scheme", "ftp", "not supported")]
    public void Parse_BadValue_IsRejectedWithAMessageNamingTheProblem(string key, object value, string expected)
    {
        var entries = new Dictionary<object, object> { ["project"] = "a/A.csproj", ["port"] = 5100 };
        entries[key] = value;

        var ex = Assert.Throws<ServiceSourcesConfigurationException>(() => ExternalAppHostKindOptions.Parse("orders", entries));

        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Parse_NoPort_IsRejected()
    {
        var ex = Assert.Throws<ServiceSourcesConfigurationException>(() =>
            ExternalAppHostKindOptions.Parse("orders", Block(("project", "a/A.csproj"))));

        Assert.Contains("no 'port'", ex.Message);
    }

    [Fact]
    public void Parse_UnknownProperty_IsRejectedAsATypo()
    {
        Assert.Throws<ServiceSourcesConfigurationException>(() =>
            ExternalAppHostKindOptions.Parse("orders", Block(("project", "a/A.csproj"), ("port", 5100), ("prot", 1))));
    }

    [Fact]
    public void Parse_MissingBlock_ExplainsWhatItNeeds()
    {
        var ex = Assert.Throws<ServiceSourcesConfigurationException>(() => ExternalAppHostKindOptions.Parse("orders", null));

        Assert.Contains("'apphost:' block is missing", ex.Message);
    }

    [Fact]
    public void Registry_ResolvesAppHostWithoutRegistration_AndSuggestsItForACasingSlip()
    {
        var registry = LocalKindRegistry.For(CreateBuilder());

        Assert.True(registry.TryGet("apphost", out _));
        Assert.False(registry.TryGet("AppHost", out _));
        Assert.Contains("apphost", registry.DescribeNearMatch("AppHost").ToString());
    }

    [Fact]
    public void AsAppHost_WritesTheApphostKindWithItsOptions()
    {
        var options = new ExternalAppHostKindOptionsBuilder()
            .WithProject("a/A.csproj").WithPort(5100).WithEnvironment("X", "1").Build();

        var validated = ExternalAppHostKindOptions.Parse("orders", options);

        Assert.Equal("a/A.csproj", validated.Project);
        Assert.Equal(5100, validated.Port);
        Assert.Equal("1", validated.Env["X"]);
    }

    [Fact]
    public void AttachTarget_RunMode_NeverAttaches_EvenWhenSomethingIsListening()
    {
        var block = Block(("project", "a/A.csproj"), ("port", 5100));

        Assert.Null(ExternalAppHostLocalKind.AttachTarget("orders", block, (_, _) => true));
    }

    [Fact]
    public void AttachTarget_AttachMode_NeedsNoProjectAndNeverProbes()
    {
        var target = ExternalAppHostLocalKind.AttachTarget(
            "orders", Block(("mode", "attach"), ("port", 5100), ("scheme", "https"), ("host", "orders.local")),
            (_, _) => throw new InvalidOperationException("must not probe"));

        Assert.Equal(new Uri("https://orders.local:5100"), target);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void AttachTarget_AutoMode_AttachesOnlyWhenSomethingIsListening(bool listening, bool attaches)
    {
        string? probed = null;
        var target = ExternalAppHostLocalKind.AttachTarget(
            "orders", Block(("mode", "auto"), ("project", "a/A.csproj"), ("port", 5100)),
            (host, port) => { probed = $"{host}:{port}"; return listening; });

        Assert.Equal("localhost:5100", probed);
        Assert.Equal(attaches, target is not null);
    }

    [Fact]
    public void Parse_UnknownMode_IsRejected()
    {
        var ex = Assert.Throws<ServiceSourcesConfigurationException>(() =>
            ExternalAppHostKindOptions.Parse("orders", Block(("mode", "sometimes"), ("project", "a/A.csproj"), ("port", 5100))));

        Assert.Contains("'run', 'attach' or 'auto'", ex.Message);
    }

    [Fact]
    public void Parse_RunModeStillRequiresAProject()
    {
        Assert.Throws<ServiceSourcesConfigurationException>(() =>
            ExternalAppHostKindOptions.Parse("orders", Block(("mode", "auto"), ("port", 5100))));
    }

    [Fact]
    public void Resolve_AttachMode_IsRefusedAtTheHandler_BecauseTheSourceAnswersIt()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ExternalAppHostLocalKind().Resolve(CreateBuilder(), "orders", RepoWith(), Block(("mode", "attach"), ("port", 5100))));
    }

    [Fact]
    public void TryShare_SameAppHostInTheSameCheckout_IsOwnedByTheFirstServiceOnly()
    {
        var builder = CreateBuilder();
        var root = RepoWith();

        Assert.Null(ExternalAppHostLocalKind.TryShare(
            builder, "orders", root, Block(("project", "a/A.csproj"), ("port", 5100))));

        var second = ExternalAppHostLocalKind.TryShare(
            builder, "billing", root, Block(("project", "a/A.csproj"), ("port", 5200), ("scheme", "https")));

        Assert.Equal(new Uri("https://localhost:5200"), second);
        // The owner asking again (the eager path after a deferred one) is still the owner.
        Assert.Null(ExternalAppHostLocalKind.TryShare(
            builder, "orders", root, Block(("project", "a/A.csproj"), ("port", 5100))));
    }

    [Theory]
    [InlineData("launchProfile", "https")]
    [InlineData("args", new[] { "--other" })]
    public void TryShare_DifferentLaunchSettings_AreSeparateProcesses(string key, object value)
    {
        var builder = CreateBuilder();
        var root = RepoWith();
        var first = Block(("project", "a/A.csproj"), ("port", 5100));
        var second = Block(("project", "a/A.csproj"), ("port", 5200), (key, value is string[] a ? a.Cast<object>().ToList() : value));

        Assert.Null(ExternalAppHostLocalKind.TryShare(builder, "orders", root, first));
        Assert.Null(ExternalAppHostLocalKind.TryShare(builder, "billing", root, second));
    }

    [Fact]
    public void TryShare_DifferentCheckoutOrBuilder_IsNotShared()
    {
        var block = Block(("project", "a/A.csproj"), ("port", 5100));
        var builder = CreateBuilder();

        Assert.Null(ExternalAppHostLocalKind.TryShare(builder, "orders", RepoWith(), block));
        Assert.Null(ExternalAppHostLocalKind.TryShare(builder, "billing", RepoWith(), block));
        Assert.Null(ExternalAppHostLocalKind.TryShare(CreateBuilder(), "orders", RepoWith(), block));
    }
}
