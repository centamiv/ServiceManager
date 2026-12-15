using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;

namespace ServiceManager;

public enum GroupAction { Start, Stop, Restart }

/// <summary>Combined state of a group of services (or of a single service).</summary>
public enum GroupState { Unknown, Stopped, Running, Partial, Pending, Missing }

public sealed record ServiceInfo(string Name, string DisplayName, ServiceControllerStatus? Status, ServiceStartMode? StartMode)
{
    public bool IsInstalled => Status is not null;

    public GroupState State => Status switch
    {
        null => GroupState.Missing,
        ServiceControllerStatus.Running => GroupState.Running,
        ServiceControllerStatus.Stopped => GroupState.Stopped,
        ServiceControllerStatus.Paused => GroupState.Partial,
        _ => GroupState.Pending,
    };

    public string StatusText => Status switch
    {
        null => "Not installed",
        ServiceControllerStatus.Running => "Running",
        ServiceControllerStatus.Stopped => "Stopped",
        ServiceControllerStatus.StartPending => "Starting…",
        ServiceControllerStatus.StopPending => "Stopping…",
        ServiceControllerStatus.Paused => "Paused",
        ServiceControllerStatus.PausePending => "Pausing…",
        ServiceControllerStatus.ContinuePending => "Resuming…",
        _ => Status.ToString()!,
    };

    public string StartModeText => StartMode switch
    {
        null => "",
        ServiceStartMode.Automatic => "Automatic",
        ServiceStartMode.Manual => "Manual",
        ServiceStartMode.Disabled => "Disabled",
        ServiceStartMode.Boot => "Boot",
        ServiceStartMode.System => "System",
        _ => StartMode.ToString()!,
    };
}

public static class ServiceOperations
{
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromMinutes(2);

    public static ServiceInfo Query(string name)
    {
        try
        {
            using var sc = new ServiceController(name);
            return new ServiceInfo(name, sc.DisplayName, sc.Status, sc.StartType);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return new ServiceInfo(name, name, null, null);
        }
    }

    public static IReadOnlyList<ServiceInfo> GetAllServices()
    {
        var result = new List<ServiceInfo>();
        foreach (var sc in ServiceController.GetServices())
        {
            using (sc)
            {
                try { result.Add(new ServiceInfo(sc.ServiceName, sc.DisplayName, sc.Status, sc.StartType)); }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { /* skip services we cannot read */ }
            }
        }
        return result.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Combines the states of several services. A null entry means "not queried yet".</summary>
    public static GroupState Aggregate(IEnumerable<ServiceInfo?> services)
    {
        var states = services.Select(s => s?.State ?? GroupState.Unknown).ToList();
        if (states.Count == 0) return GroupState.Stopped;
        if (states.Contains(GroupState.Unknown)) return GroupState.Unknown;
        if (states.Contains(GroupState.Missing)) return GroupState.Missing;
        if (states.Contains(GroupState.Pending)) return GroupState.Pending;
        if (states.All(s => s == GroupState.Running)) return GroupState.Running;
        if (states.All(s => s == GroupState.Stopped)) return GroupState.Stopped;
        return GroupState.Partial;
    }

    /// <summary>Runs an action on a group. Blocking: call it from a background thread.</summary>
    public static void Run(IReadOnlyList<string> services, GroupAction action)
    {
        switch (action)
        {
            case GroupAction.Start:
                foreach (var name in services) StartOne(name);
                break;
            case GroupAction.Stop:
                foreach (var name in services.Reverse()) StopOne(name);
                break;
            case GroupAction.Restart:
                foreach (var name in services.Reverse()) StopOne(name);
                foreach (var name in services) StartOne(name);
                break;
        }
    }

    private static void StartOne(string name)
    {
        using var sc = Open(name);
        if (sc.StartType == ServiceStartMode.Disabled)
            throw new InvalidOperationException(
                $"\"{sc.DisplayName}\" is disabled. Set its startup type to Manual in the configuration window.");

        switch (sc.Status)
        {
            case ServiceControllerStatus.Running:
                return;
            case ServiceControllerStatus.StartPending:
            case ServiceControllerStatus.ContinuePending:
                break;
            case ServiceControllerStatus.Paused:
            case ServiceControllerStatus.PausePending:
                Wait(sc, ServiceControllerStatus.Paused);
                Execute(sc, "resume", sc.Continue);
                break;
            case ServiceControllerStatus.StopPending:
                Wait(sc, ServiceControllerStatus.Stopped);
                Execute(sc, "start", sc.Start);
                break;
            default:
                Execute(sc, "start", sc.Start);
                break;
        }
        Wait(sc, ServiceControllerStatus.Running);
    }

    private static void StopOne(string name)
    {
        using var sc = Open(name);
        switch (sc.Status)
        {
            case ServiceControllerStatus.Stopped:
                return;
            case ServiceControllerStatus.StopPending:
                Wait(sc, ServiceControllerStatus.Stopped);
                return;
            case ServiceControllerStatus.StartPending:
                Wait(sc, ServiceControllerStatus.Running);
                break;
        }

        sc.Refresh();
        if (!sc.CanStop)
            throw new InvalidOperationException($"\"{sc.DisplayName}\" does not accept a stop request right now.");

        // Stop() also stops services that depend on this one.
        Execute(sc, "stop", sc.Stop);
        Wait(sc, ServiceControllerStatus.Stopped);
    }

    private static ServiceController Open(string name)
    {
        var sc = new ServiceController(name);
        try
        {
            _ = sc.Status;
            return sc;
        }
        catch (InvalidOperationException ex)
        {
            sc.Dispose();
            throw new InvalidOperationException($"The service \"{name}\" is not installed on this computer.", ex);
        }
    }

    private static void Execute(ServiceController sc, string verb, Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException ex)
        {
            var reason = ex.InnerException?.Message ?? ex.Message;
            throw new InvalidOperationException($"Could not {verb} \"{sc.DisplayName}\": {reason}", ex);
        }
    }

    private static void Wait(ServiceController sc, ServiceControllerStatus status)
    {
        try
        {
            sc.WaitForStatus(status, WaitTimeout);
        }
        catch (System.ServiceProcess.TimeoutException ex)
        {
            throw new InvalidOperationException(
                $"\"{sc.DisplayName}\" did not reach the {status} state within {WaitTimeout.TotalSeconds:0} seconds.", ex);
        }
    }

    /// <summary>Sets the startup type of a service to Manual ("demand"), so it no longer starts with Windows.</summary>
    public static void SetManualStartup(string name)
    {
        var psi = new ProcessStartInfo("sc.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.ArgumentList.Add("config");
        psi.ArgumentList.Add(name);
        psi.ArgumentList.Add("start=");
        psi.ArgumentList.Add("demand");

        using var process = Process.Start(psi)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Could not change the startup type of \"{name}\": {output.Trim()}");
    }
}
