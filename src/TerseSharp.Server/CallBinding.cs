using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal static class CallBinding
{
    private static readonly JsonSerializerOptions CaseInsensitive = new(JsonSerializerDefaults.Web);

    public static Dictionary<string, MethodInfo> Methods()
    {
        var methods = new Dictionary<string, MethodInfo>(StringComparer.Ordinal);

        foreach (var type in typeof(CallBinding).Assembly.GetTypes())
        {
            if (type.GetCustomAttribute<McpServerToolTypeAttribute>() is null)
                continue;

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>()?.Name is { Length: > 0 } name)
                    methods[name] = method;
            }
        }

        return methods;
    }

    public static Result<JsonObject> Parsed(string? json)
    {
        if (json is not { Length: > 0 })
            return Result.Ok(new JsonObject());

        try
        {
            return JsonNode.Parse(json) is JsonObject parsed
                ? Result.Ok(parsed)
                : Result.Fail<JsonObject>(Errors.Invalid("--json is not a JSON object", "pass an object such as --json '{\"path\": \"src/App.cs\"}'"));
        }
        catch (JsonException exception)
        {
            return Result.Fail<JsonObject>(Errors.Invalid("--json did not parse: " + exception.Message, "quote the whole object, and escape it for your shell"));
        }
    }

    public static Result<object?[]> Bind(MethodInfo method, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (Unrecognized(method, arguments) is { } unknown)
            return Result.Fail<object?[]>(unknown);

        var parameters = method.GetParameters();
        var bound = new object?[parameters.Length];

        for (var index = 0; index < parameters.Length; index++)
        {
            var argument = Argument(parameters[index], arguments, cancellationToken);

            if (!argument.IsOk)
                return Result.Fail<object?[]>(argument.Error!);

            bound[index] = argument.Value;
        }

        return Result.Ok(bound);
    }

    private static Result<object?> Argument(ParameterInfo parameter, JsonObject arguments, CancellationToken cancellationToken)
    {
        if (parameter.ParameterType == typeof(CancellationToken))
            return Result.Ok<object?>(cancellationToken);

        if (arguments[parameter.Name!] is { } value)
            return Converted(value, parameter);

        return parameter.HasDefaultValue
            ? Result.Ok(parameter.DefaultValue)
            : Result.Fail<object?>(Errors.Invalid(
                "missing required argument '" + parameter.Name + "'",
                "add it to --json, e.g. --json '{\"" + parameter.Name + "\": \"...\"}'"));
    }

    private static Result<object?> Converted(JsonNode value, ParameterInfo parameter)
    {
        try
        {
            return Result.Ok(value.Deserialize(parameter.ParameterType, CaseInsensitive));
        }
        catch (JsonException exception)
        {
            return Result.Fail<object?>(Errors.Invalid(
                "argument '" + parameter.Name + "' is not a " + parameter.ParameterType.Name + ": " + exception.Message,
                "check the type of that argument"));
        }
    }

    private static TerseError? Unrecognized(MethodInfo method, JsonObject arguments)
    {
        var declared = method.GetParameters()
            .Where(parameter => parameter.ParameterType != typeof(CancellationToken))
            .ToArray();

        return ToolArgumentFilter.Unrecognized(
            method.GetCustomAttribute<McpServerToolAttribute>()?.Name,
            arguments.Select(argument => argument.Key),
            () => [.. declared.Where(parameter => !parameter.HasDefaultValue).Select(parameter => parameter.Name!)],
            [.. declared.Select(parameter => parameter.Name!)],
            [.. declared.Where(parameter => parameter.ParameterType.IsArray).Select(parameter => parameter.Name!)],
            name => ToolArgumentFilter.ArrayShaped(arguments[name]));
    }
}
