namespace ServiceManager;

internal static class Program
{
    private const string InstanceName = @"Local\ServiceManager.Tray.7F3C2A51";

    [STAThread]
    private static int Main(string[] args)
    {
        var argSet = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);

        // Command-line helpers used by the installer.
        if (argSet.Contains("--register-autostart") || argSet.Contains("--unregister-autostart"))
        {
            try
            {
                if (argSet.Contains("--register-autostart")) AutoStart.Enable();
                else AutoStart.Disable();
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        using var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Activate", out var isFirstInstance);
        if (!isFirstInstance)
        {
            // Already running: ask the running instance to show its configuration window.
            activateEvent.Set();
            return 0;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "Service Manager", MessageBoxButtons.OK, MessageBoxIcon.Error);

        using var context = new TrayApplicationContext(argSet.Contains(AutoStart.AutoStartArgument), activateEvent);
        Application.Run(context);
        return 0;
    }
}
