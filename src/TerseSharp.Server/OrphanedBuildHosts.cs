using System.Diagnostics;
using System.Runtime.Versioning;

namespace TerseSharp.Server;

internal static class OrphanedBuildHosts
{
    private const string Host = "Microsoft.CodeAnalysis.Workspaces.MSBuild.BuildHost";
    private const int PipeNameLength = 36;

    public static async Task SweepAsync(CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            return;

        var ended = End(AppContext.BaseDirectory, cancellationToken);

        if (ended > 0)
            await Console.Error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"terse ended {ended} MSBuild BuildHost process(es) that a killed terse server left behind").AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    [SupportedOSPlatform("windows")]
    internal static int End(string directory, CancellationToken cancellationToken)
    {
        TrackedProcess[] hosts = [.. Running("dotnet"), .. Running(Host)];
        var parents = WindowsProcesses.Read().ToDictionary(static row => row.Id, static row => row.Parent);
        var ended = 0;

        foreach (var host in hosts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (HasLostParent(host, parents) && IsOwn(OwnedCommand.LineOf(host.Id), directory) && Ended(host))
                ended++;
        }

        return ended;
    }

    internal static bool IsOwn(ReadOnlySpan<char> command, string directory) =>
        Launches(command, Path.Join(directory, "BuildHost-netcore", Host + ".dll"))
        || Launches(command, Path.Join(directory, "BuildHost-net472", Host + ".exe"));

    internal static bool IsLeftBehind(TrackedProcess host, TrackedProcess? parent) =>
        parent is { } holder && holder.Started > host.Started;

    private static bool Launches(ReadOnlySpan<char> command, ReadOnlySpan<char> host)
    {
        var at = command.IndexOf(host, StringComparison.OrdinalIgnoreCase);

        if (at < 0)
            return false;

        var pipe = command[(at + host.Length)..].TrimStart("\" ");

        return pipe.Length >= PipeNameLength && Guid.TryParseExact(pipe[..PipeNameLength], "D", out _);
    }

    private static List<TrackedProcess> Running(string name)
    {
        List<TrackedProcess> found = [];

        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                if (TrackedProcess.Identify(process) is { } tracked)
                    found.Add(tracked);
            }
        }

        return found;
    }

    private static bool HasLostParent(TrackedProcess host, Dictionary<int, int> parents)
    {
        if (!parents.TryGetValue(host.Id, out var parent))
            return false;

        if (!Process.TryGetProcessById(parent, out var holder))
            return true;

        using (holder)
            return IsLeftBehind(host, TrackedProcess.Identify(holder));
    }

    private static bool Ended(TrackedProcess host)
    {
        if (!Process.TryGetProcessById(host.Id, out var process))
            return false;

        using (process)
            return EndedSame(process, host);
    }

    private static bool EndedSame(Process process, TrackedProcess host)
    {
        try
        {
            if (process.SafeHandle.IsInvalid || TrackedProcess.Identify(process) != host)
                return false;

            process.Kill();

            return true;
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return false;
        }
    }
}
