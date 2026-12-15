using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace ServiceManager;

/// <summary>
/// "Start with Windows" is implemented with a scheduled task that runs at sign-in with highest privileges.
/// A Run registry key cannot be used: Windows skips apps that require elevation there.
/// </summary>
public static class AutoStart
{
    // Also referenced by the installer's uninstall step.
    public const string TaskName = "ServiceManager";
    public const string AutoStartArgument = "--autostart";

    public static bool IsEnabled() => RunSchtasks(["/Query", "/TN", TaskName], out _) == 0;

    public static void Enable()
    {
        var exe = Environment.ProcessPath ?? Application.ExecutablePath;
        var user = WindowsIdentity.GetCurrent().Name;
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Starts Service Manager in the system tray when you sign in.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                  <Arguments>{AutoStartArgument}</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;

        var file = Path.Combine(Path.GetTempPath(), $"ServiceManager-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            if (RunSchtasks(["/Create", "/TN", TaskName, "/XML", file, "/F"], out var output) != 0)
                throw new InvalidOperationException($"Could not create the startup task: {output}");
        }
        finally
        {
            try { File.Delete(file); } catch { /* ignore */ }
        }
    }

    public static void Disable()
    {
        if (!IsEnabled()) return;
        if (RunSchtasks(["/Delete", "/TN", TaskName, "/F"], out var output) != 0)
            throw new InvalidOperationException($"Could not remove the startup task: {output}");
    }

    private static int RunSchtasks(string[] args, out string output)
    {
        var psi = new ProcessStartInfo("schtasks.exe")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        output = (stdout.Result + stderr.Result).Trim();
        return process.ExitCode;
    }
}
