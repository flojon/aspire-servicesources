using System.Runtime.CompilerServices;
using System.Text;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.ServiceSources.Messages;
using Microsoft.Extensions.Logging;

namespace Aspire.Hosting.ServiceSources.Sources;

/// <summary>
/// Lets a container consume a <c>"url"</c>-sourced service: DCP has no resource to plumb container
/// networking through, so the shape annotations that make it try are removed and the consumer's
/// environment and argument callbacks are wrapped to emit the URL as a literal instead.
/// </summary>
/// <remarks>
/// Runs, in run mode only, from the guard's <c>BeforeStartEvent</c> handler, so an annotation that a
/// later handler adds escapes it. Wrapping runs the original callback untouched and only then rewrites
/// values referring to the facade, so other packages' values (and secrets) pass through.
/// <para>
/// A connection string built from the facade's endpoint is replaced by its rewritten expression: DCP
/// resolves the expression for the container network, where the facade has no address.
/// </para>
/// <para>
/// A throw inside a callback DCP evaluates is a silent <c>FailedToStart</c>, so the wrappers never
/// throw. A value that cannot be turned into a literal is instead found beforehand: the original
/// callbacks are run once into a scratch context and what they produced is checked, so the
/// refusal is raised from <c>BeforeStartEvent</c>, where it reaches the developer.
/// </para>
/// <para>
/// The dry run is limited to containers the AppHost pointed at a facade, and only calls the
/// callbacks the AppHost wrote (so they run once more than DCP alone would run them). It resolves nothing itself: a value is
/// inspected, never asked for its value, so a foreign provider (a parameter secret, a connection
/// string) is not resolved by this package. A callback that resolves something on its own would have
/// done so at real evaluation anyway. A callback that fails, or does not finish within a bounded
/// time, during the dry run is skipped: it is the AppHost's own code and fails (or waits) the same
/// way when DCP evaluates it, and a value it never produced cannot be checked, so what it would have
/// added falls back to the log-and-leave path in the wrapper.
/// </para>
/// </remarks>
internal static class UrlContainerReferenceRewrite
{
    private const string ReferenceRelationship = "Reference";

    /// <summary>Wrappers this class created, so a repeated pre-flight does not wrap one again.</summary>
    private static readonly ConditionalWeakTable<IResourceAnnotation, object> Wrappers = new();

    private static readonly object Marker = new();

    /// <summary>Keys already warned about per container, since every wrapper re-scans the whole environment.</summary>
    private static readonly ConditionalWeakTable<ContainerResource, System.Collections.Concurrent.ConcurrentDictionary<string, byte>> Warned = new();

    /// <summary>How long one callback may take during the dry run before it is given up on.</summary>
    internal static readonly TimeSpan DefaultDryRunTimeout = TimeSpan.FromSeconds(5);

    /// <exception cref="ServiceSourcesConfigurationException">
    /// A value the consumer's callbacks produce refers to a facade in a form that has no literal.
    /// </exception>
    public static async Task ApplyAsync(
        ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades, ILogger logger,
        IServiceProvider services, TimeSpan? dryRunTimeout = null)
    {
        // Only a container the AppHost pointed at a facade (WithReference, WaitFor, an endpoint reference)
        // is dry-run. Since the wrappers cover every container, running everyone's callbacks would repeat
        // their side effects and spend the timeout on containers that have nothing to do with a url
        // service. A container that reaches the service only inside an opaque callback is still
        // rewritten, but an unrewritable value there is logged by the wrapper, not refused up front.
        if (consumer.Annotations.Any(annotation => TargetsAFacade(annotation, facades)))
        {
            await RefuseWhatCannotBeRewrittenAsync(consumer, facades, services, dryRunTimeout ?? DefaultDryRunTimeout)
                .ConfigureAwait(false);
        }

        var shape = consumer.Annotations
            .Where(annotation => TargetsAFacade(annotation, facades))
            .ToArray();

        foreach (var annotation in shape)
        {
            consumer.Annotations.Remove(annotation);
        }

        foreach (var original in consumer.Annotations.OfType<EnvironmentCallbackAnnotation>().ToArray())
        {
            if (Wrappers.TryGetValue(original, out _))
            {
                continue;
            }

            var wrapper = new EnvironmentCallbackAnnotation(async context =>
            {
                await original.Callback(context).ConfigureAwait(false);
                Rewrite(consumer, facades, logger, context.EnvironmentVariables);
            });

            Replace(consumer, original, wrapper);
        }

        foreach (var original in consumer.Annotations.OfType<CommandLineArgsCallbackAnnotation>().ToArray())
        {
            if (Wrappers.TryGetValue(original, out _))
            {
                continue;
            }

            var wrapper = new CommandLineArgsCallbackAnnotation(async context =>
            {
                await original.Callback(context).ConfigureAwait(false);
                Rewrite(consumer, facades, logger, context.Args);
            });

            Replace(consumer, original, wrapper);
        }
    }

    /// <summary>
    /// Runs the callbacks not yet wrapped into scratch contexts, as DCP would, and throws for the first
    /// value that refers to a facade in a form <see cref="RewriteValue"/> has no answer for.
    /// </summary>
    private static async Task RefuseWhatCannotBeRewrittenAsync(
        ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades, IServiceProvider services,
        TimeSpan timeout)
    {
        var environmentCallbacks = consumer.Annotations.OfType<EnvironmentCallbackAnnotation>()
            .Where(annotation => !Wrappers.TryGetValue(annotation, out _))
            .ToArray();
        var argsCallbacks = consumer.Annotations.OfType<CommandLineArgsCallbackAnnotation>()
            .Where(annotation => !Wrappers.TryGetValue(annotation, out _))
            .ToArray();

        var executionContext = new DistributedApplicationExecutionContext(
            new DistributedApplicationExecutionContextOptions(DistributedApplicationOperation.Run) { Services = services });

        if (environmentCallbacks.Length > 0)
        {
            // One token per kind: a timeout in one must not hand the other an already-cancelled token. Not
            // disposed, because an abandoned callback may still hold it; with no timer or linked source
            // there is nothing for a disposal to release.
            var cancellation = new CancellationTokenSource();
            var context = new EnvironmentCallbackContext(executionContext, consumer, cancellationToken: cancellation.Token);

            if (await RunAsync(environmentCallbacks.Select(a => (Func<Task>)(() => a.Callback(context))), timeout, cancellation)
                    .ConfigureAwait(false))
            {
                var produced = context.EnvironmentVariables.ToArray();
                Refuse(consumer, facades, produced.Select(entry => (entry.Key, entry.Value)));
            }
        }

        if (argsCallbacks.Length > 0)
        {
            var cancellation = new CancellationTokenSource();
            var context = new CommandLineArgsCallbackContext([], consumer, cancellationToken: cancellation.Token)
            {
                // Without this the default context throws for a callback that reads Services, and that
                // callback's arguments would be skipped for a reason of ours.
                ExecutionContext = executionContext,
            };

            if (await RunAsync(argsCallbacks.Select(a => (Func<Task>)(() => a.Callback(context))), timeout, cancellation)
                    .ConfigureAwait(false))
            {
                var produced = context.Args.ToArray();
                Refuse(consumer, facades, produced.Select((value, i) => ($"argument {i}", value)));
            }
        }
    }

    /// <summary>
    /// Awaits each callback in order, skipping one that throws. False if one outlived
    /// <paramref name="timeout"/>: it may still be writing to the context, so nothing it holds is read.
    /// </summary>
    private static async Task<bool> RunAsync(
        IEnumerable<Func<Task>> callbacks, TimeSpan timeout, CancellationTokenSource cancellation)
    {
        foreach (var callback in callbacks)
        {
            try
            {
                // Started on the pool, not called here: a callback that blocks before its first await
                // would otherwise hold this thread, and the timeout below would never be reached.
                await Task.Run(callback).WaitAsync(timeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                await cancellation.CancelAsync().ConfigureAwait(false);
                return false;
            }
            catch (Exception)
            {
                // The AppHost's own callback failed; it fails the same way when DCP runs it.
            }
        }

        return true;
    }

    private static void Refuse(
        ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades,
        IEnumerable<(string Key, object Value)> produced)
    {
        foreach (var (key, value) in produced)
        {
            if (FacadeOf(value, facades) is not { } facade)
            {
                continue;
            }

            try
            {
                _ = RewriteValue(value, facades);
            }
            catch (CannotRewriteException cannot)
            {
                // The URL is deliberately not in the message: only the consumer, the key and the service.
                throw ServiceSourcesConfigurationException.For(
                    $"Container '{Raw.Escaped(consumer.Name)}' uses service '{new Name(facade.Name)}', whose source is " +
                    $"'url', in '{new Name(key)}', as {cannot.Reason}. A container is handed a 'url'-sourced " +
                    $"service as a literal, and this form has none, so the container would fail to start without " +
                    $"saying why. Use the endpoint itself, or one of its Url, Scheme, Host, Port, TargetPort or " +
                    $"HostAndPort properties, in a plain interpolated expression instead, or " +
                    $"{Raw.Literal(OutOfBandSourceAdvice.SwitchSource)}.");
            }
        }
    }

    private static void Replace(IResource consumer, IResourceAnnotation original, IResourceAnnotation wrapper)
    {
        var index = consumer.Annotations.IndexOf(original);
        consumer.Annotations.Remove(original);
        consumer.Annotations.Insert(index, wrapper);
        Wrappers.Add(wrapper, Marker);
    }

    private static bool TargetsAFacade(IResourceAnnotation annotation, IReadOnlyCollection<ServiceResource> facades) =>
        annotation switch
        {
            EndpointReferenceAnnotation reference => facades.Contains(reference.Resource),
            ResourceRelationshipAnnotation relationship
                when string.Equals(relationship.Type, ReferenceRelationship, StringComparison.Ordinal)
                => facades.Contains(relationship.Resource),
            _ => false,
        };

    private static void Rewrite(
        ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades, ILogger logger,
        Dictionary<string, object> environment)
    {
        foreach (var key in environment.Keys.ToArray())
        {
            if (TryRewrite(environment[key], consumer, facades, logger, key, out var rewritten))
            {
                environment[key] = rewritten;
            }
        }
    }

    private static void Rewrite(
        ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades, ILogger logger, IList<object> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (TryRewrite(args[i], consumer, facades, logger, $"argument {i}", out var rewritten))
            {
                args[i] = rewritten;
            }
        }
    }

    private static bool TryRewrite(
        object value, ContainerResource consumer, IReadOnlyCollection<ServiceResource> facades, ILogger logger,
        string key, out object rewritten)
    {
        rewritten = value;

        try
        {
            if (FacadeOf(value, facades) is not { } facade)
            {
                return false;
            }

            try
            {
                rewritten = RewriteValue(value, facades);
                return true;
            }
            catch (CannotRewriteException)
            {
                // The URL is deliberately not in the message: only the key and the service name.
                // Reached only for a value the dry run did not see (a callback that varies between runs, or
                // one the dry run skipped), so it is left alone rather than thrown from a callback DCP runs.
                if (!FirstWarning(consumer, $"literal\0{facade.Name}\0{key}"))
                {
                    return false;
                }

                ServiceSourcesLog.Warning(logger,
                    $"Container '{Raw.Escaped(consumer.Name)}' uses service '{new Name(facade.Name)}', whose source is 'url', " +
                    $"in '{new Name(key)}' in a form this package cannot turn into a literal, so it is left as " +
                    $"Aspire produced it and the container may fail to start.");
                return false;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!FirstWarning(consumer, $"failed\0{key}"))
            {
                return false;
            }

            ServiceSourcesLog.Warning(logger, exception,
                $"Container '{Raw.Escaped(consumer.Name)}': rewriting '{new Name(key)}' for a 'url'-sourced service failed, " +
                $"so it is left as Aspire produced it.");
            return false;
        }
    }

    private static bool FirstWarning(ContainerResource consumer, string key) =>
        Warned.GetOrCreateValue(consumer).TryAdd(key, 0);

    /// <summary>
    /// How deep <see cref="FacadeOf"/> follows nested expressions. Real connection strings nest a few
    /// levels; a resource whose expression refers back to itself would otherwise recurse until the process
    /// dies, and this search runs over every container's values, not only those that use a url service.
    /// </summary>
    private const int MaxSearchDepth = 32;

    /// <summary>
    /// The facade <paramref name="value"/> refers to (searching nested expressions), or null. Null as well
    /// when it cannot tell: a value that belongs to no url service is none of this package's business, so a
    /// foreign resource whose expression throws, or nests too deeply, is left alone and not reported.
    /// </summary>
    private static ServiceResource? FacadeOf(object? value, IReadOnlyCollection<ServiceResource> facades, int depth = 0)
    {
        if (depth > MaxSearchDepth)
        {
            return null;
        }

        var next = depth + 1;

        return value switch
        {
            EndpointReference reference => facades.FirstOrDefault(f => ReferenceEquals(f, reference.Resource)),
            EndpointReferenceExpression property => FacadeOf(property.Endpoint, facades, next),
            ConnectionStringReference connectionString => FacadeOf(connectionString.Resource, facades, next),
            IResourceWithConnectionString resource => FacadeOf(ExpressionOf(resource), facades, next),
            ReferenceExpression expression => expression.ValueProviders
                    .Select(provider => FacadeOf(provider, facades, next))
                    .FirstOrDefault(facade => facade is not null)
                ?? FacadeOf(expression.Condition, facades, next)
                ?? (expression.IsConditional
                    ? FacadeOf(expression.WhenTrue, facades, next) ?? FacadeOf(expression.WhenFalse, facades, next)
                    : null),
            _ => null,
        };
    }

    private static ReferenceExpression? ExpressionOf(IResourceWithConnectionString resource)
    {
        try
        {
            return resource.ConnectionStringExpression;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private static object RewriteValue(object value, IReadOnlyCollection<ServiceResource> facades) => value switch
    {
        EndpointReference reference => UrlFacadeLiteral.Literal(EndpointOf(reference, facades)),
        EndpointReferenceExpression property => UrlFacadeLiteral.TryProperty(
            EndpointOf(property.Endpoint, facades), property.Property, out var text)
            ? text
            : throw new CannotRewriteException(Raw.Compose(
                $"the '{new Name(property.Property.ToString())}' endpoint property, which has no literal form")),
        ConnectionStringReference connectionString => RewriteValue(connectionString.Resource, facades),
        IResourceWithConnectionString resource => RewriteValue(resource.ConnectionStringExpression, facades),
        ReferenceExpression { IsConditional: false } expression => RewriteExpression(expression, facades),
        ReferenceExpression => throw new CannotRewriteException(Raw.Literal("a conditional expression")),
        _ => throw new CannotRewriteException(Raw.Literal("a value of a kind this package does not recognise")),
    };

    private static EndpointAnnotation EndpointOf(EndpointReference reference, IReadOnlyCollection<ServiceResource> facades)
    {
        var facade = facades.FirstOrDefault(f => ReferenceEquals(f, reference.Resource))
            ?? throw new CannotRewriteException(Raw.Literal("an endpoint the service does not have"));

        return facade.Annotations.OfType<EndpointAnnotation>()
            .FirstOrDefault(e => string.Equals(e.Name, reference.EndpointName, StringComparison.OrdinalIgnoreCase))
            ?? throw new CannotRewriteException(Raw.Literal("an endpoint the service does not have"));
    }

    /// <summary>
    /// A string when no provider is left, otherwise a new expression in which only the facade's providers
    /// became text. Foreign providers stay providers: resolving one here would use the host network's
    /// value for a container and turn a parameter secret into plaintext.
    /// </summary>
    private static object RewriteExpression(ReferenceExpression expression, IReadOnlyCollection<ServiceResource> facades)
    {
        var parts = new List<(string? Text, IValueProvider? Provider, string? Format)>();
        var format = expression.Format;
        var literal = new StringBuilder();

        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];

            if ((c == '{' || c == '}') && i + 1 < format.Length && format[i + 1] == c)
            {
                literal.Append(c);
                i++;
            }
            else if (c == '{')
            {
                var end = format.IndexOf('}', i);
                if (end < 0 || !int.TryParse(format.AsSpan(i + 1, end - i - 1), out var index)
                    || index < 0 || index >= expression.ValueProviders.Count)
                {
                    throw new CannotRewriteException(Raw.Literal("an expression it cannot read"));
                }

                Flush(parts, literal);
                var provider = expression.ValueProviders[index];
                var stringFormat = index < expression.StringFormats.Count ? expression.StringFormats[index] : null;

                if (FacadeOf(provider, facades) is null)
                {
                    parts.Add((null, provider, stringFormat));
                }
                else if (!string.IsNullOrEmpty(stringFormat))
                {
                    throw new CannotRewriteException(Raw.Literal("a format specifier on the service's endpoint"));
                }
                else
                {
                    var rewritten = RewriteValue(provider, facades);
                    parts.Add(rewritten is string text ? (text, null, null) : (null, (IValueProvider)rewritten, null));
                }

                i = end;
            }
            else
            {
                literal.Append(c);
            }
        }

        Flush(parts, literal);

        if (parts.All(part => part.Provider is null))
        {
            return string.Concat(parts.Select(part => part.Text));
        }

        var builder = new ReferenceExpressionBuilder();
        foreach (var (text, provider, stringFormat) in parts)
        {
            if (provider is null)
            {
                builder.AppendLiteral(text!.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));
            }
            else
            {
                builder.AppendValueProvider(provider, stringFormat);
            }
        }

        return builder.Build();
    }

    private static void Flush(List<(string? Text, IValueProvider? Provider, string? Format)> parts, StringBuilder literal)
    {
        if (literal.Length > 0)
        {
            parts.Add((literal.ToString(), null, null));
            literal.Clear();
        }
    }

    private sealed class CannotRewriteException(Raw reason) : Exception
    {
        /// <summary>What the value is, as the tail of "...as {reason}".</summary>
        public Raw Reason { get; } = reason;
    }
}
