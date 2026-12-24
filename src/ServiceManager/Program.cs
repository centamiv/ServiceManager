using System.Runtime.InteropServices;

namespace ServiceManager;

internal static partial class Program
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

        AllowTaskbarCreatedMessage();

        using var context = new TrayApplicationContext(argSet.Contains(AutoStart.AutoStartArgument), activateEvent);
        Application.Run(context);
        return 0;
    }

    /// <summary>
    /// At sign-in the app can start before the taskbar exists, so adding the tray icon fails. NotifyIcon adds it
    /// again when Explorer broadcasts "TaskbarCreated", but Windows blocks that message for elevated processes
    /// unless it is explicitly allowed. This also restores the icon when Explorer restarts.
    /// </summary>
    private static void AllowTaskbarCreatedMessage()
    {
        const uint MSGFLT_ADD = 1;
        var message = RegisterWindowMessage("TaskbarCreated");
        if (message != 0) ChangeWindowMessageFilter(message, MSGFLT_ADD);
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ChangeWindowMessageFilter(uint message, uint flag);
}
