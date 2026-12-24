using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace TerseSharp.Server;

internal static class ToolCall
{
    public static async Task<int> RunAsync(
        string tool,
        string? workspace,
        string? json,
        TextReader input,
        TextWriter output,
        TextWriter timing,
        CancellationToken cancellationToken)
    {
        var streams = new CallStreams(output, timing);

        try
        {
            var text = await CallArguments.ResolveAsync(json, input, cancellationToken).ConfigureAwait(false);

            if (!text.IsOk)
                return await streams.RefuseAsync(text.Error!, cancellationToken).ConfigureAwait(false);

            return tool is CallBatch.Name
                ? await BatchedAsync(workspace, text.Value, streams, cancellationToken).ConfigureAwait(false)
                : await CalledAsync(tool, workspace, text.Value, streams, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return await streams.RefuseAsync(Errors.Internal(Unwrapped(exception)), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static Exception Unwrapped(Exception exception) =>
        exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;

    private static async Task<int> CalledAsync(string tool, string? workspace, string? json, CallStreams streams, CancellationToken cancellationToken)
    {
        var methods = CallBinding.Methods();

        if (!methods.ContainsKey(tool))
            return await streams.RefuseAsync(Unknown(tool, methods), cancellationToken).ConfigureAwait(false);

        var arguments = CallBinding.Parsed(json);

        if (!arguments.IsOk)
            return await streams.RefuseAsync(arguments.Error!, cancellationToken).ConfigureAwait(false);

        await using var session = await CallSession.OpenAsync(cancellationToken).ConfigureAwait(false);

        await session.LoadAsync(workspace, cancellationToken).ConfigureAwait(false);

        return await AnsweredAsync(session, methods, new(tool, arguments.Value!), streams, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> BatchedAsync(string? workspace, string? json, CallStreams streams, CancellationToken cancellationToken)
    {
        var calls = CallBatch.Parsed(json);

        if (!calls.IsOk)
            return await streams.RefuseAsync(calls.Error!, cancellationToken).ConfigureAwait(false);

        await using var session = await CallSession.OpenAsync(cancellationToken).ConfigureAwait(false);

        await session.LoadAsync(workspace, cancellationToken).ConfigureAwait(false);

        return await EachAsync(session, calls.Value!, streams, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> EachAsync(CallSession session, RequestedCall[] calls, CallStreams streams, CancellationToken cancellationToken)
    {
        var methods = CallBinding.Methods();
        var exit = 0;

        for (var index = 0; index < calls.Length; index++)
        {
            await streams.Output.WriteLineAsync(CallBatch.Heading(index, calls.Length, calls[index].Tool).AsMemory(), cancellationToken).ConfigureAwait(false);

            try
            {
                exit |= await AnsweredAsync(session, methods, calls[index], streams with { FailsOnError = true }, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                exit = await streams.RefuseAsync(Errors.Internal(Unwrapped(exception)), CancellationToken.None).ConfigureAwait(false);
            }
        }

        return exit;
    }

    private static async Task<int> AnsweredAsync(
        CallSession session,
        Dictionary<string, MethodInfo> methods,
        RequestedCall call,
        CallStreams streams,
        CancellationToken cancellationToken)
    {
        if (!methods.TryGetValue(call.Tool, out var method))
            return await streams.RefuseAsync(Unknown(call.Tool, methods), cancellationToken).ConfigureAwait(false);

        ParameterAliases.Apply(call.Tool, call.Arguments);

        var renamed = NearMiss.Bind(session.Described(call.Tool), call.Arguments);
        var bound = CallBinding.Bind(method, call.Arguments, cancellationToken);

        if (!bound.IsOk)
            return await streams.RefuseAsync(bound.Error!, cancellationToken).ConfigureAwait(false);

        await session.AdvertiseAsync(cancellationToken).ConfigureAwait(false);

        var answer = await InvokedAsync(session, method, bound.Value!).ConfigureAwait(false);

        return await streams.AnswerAsync(renamed is null ? answer : answer with { Text = TrailingNote.Separated(answer.Text, renamed) }, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<CallAnswer> InvokedAsync(CallSession session, MethodInfo method, object?[] arguments)
    {
        var instance = ActivatorUtilities.CreateInstance(session.Services, method.DeclaringType!);
        var started = Stopwatch.GetTimestamp();
        var text = await Text(method.Invoke(instance, arguments)).ConfigureAwait(false);

        return new(text, new(session.TakeLoad(), Stopwatch.GetElapsedTime(started)));
    }

    private static TerseError Unknown(string tool, Dictionary<string, MethodInfo> methods) => Errors.Invalid(
        "no tool is named '" + tool + "'",
        "run terse call --help, or pick one of: " + string.Join(", ", methods.Keys.Order(StringComparer.Ordinal).Take(12)) + ", ...");

    private static async Task<string> Text(object? result) => result switch
    {
        Task<string> pending => await pending.ConfigureAwait(false),
        string text => text,
        null => string.Empty,
        _ => result.ToString() ?? string.Empty,
    };
}
