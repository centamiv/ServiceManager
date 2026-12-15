using System.Reflection;

namespace ServiceManager;

/// <summary>The tray icon, its menu and the periodic status refresh. No window is shown at start-up.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(3);

    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly SynchronizationContext _ui;
    private readonly RegisteredWaitHandle _activateRegistration;
    private readonly Dictionary<string, ServiceInfo> _status = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<ServiceGroup> _busy = [];
    private readonly List<GroupMenu> _groupMenus = [];

    private AppConfig _config;
    private ConfigForm? _configForm;
    private ToolStripMenuItem _stopAllItem = null!;
    private bool _refreshing;
    private bool _refreshAgain;

    private sealed record GroupMenu(
        ServiceGroup Group,
        ToolStripMenuItem Root,
        ToolStripMenuItem Start,
        ToolStripMenuItem Restart,
        ToolStripMenuItem Stop,
        List<(string Name, ToolStripMenuItem Item)> Services);

    public TrayApplicationContext(bool launchedAtLogon, EventWaitHandle activateEvent)
    {
        _config = ConfigStore.Load();

        _menu = new ContextMenuStrip { ShowItemToolTips = true };
        _menu.Opening += (_, _) => _ = RefreshStatusAsync();

        // Creating the first control installs the WinForms synchronization context.
        _ui = SynchronizationContext.Current!;

        _tray = new NotifyIcon
        {
            Icon = IconFactory.TrayIcon(GroupState.Unknown),
            Text = "Service Manager",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowMenu();
        };

        BuildMenu();

        _timer = new System.Windows.Forms.Timer { Interval = (int)RefreshInterval.TotalMilliseconds };
        _timer.Tick += (_, _) => _ = RefreshStatusAsync();
        _timer.Start();

        // A second launch of the app (e.g. from the Start menu) opens the configuration window here.
        _activateRegistration = ThreadPool.RegisterWaitForSingleObject(
            activateEvent, (_, _) => _ui.Post(_ => OpenConfiguration(), null), null, Timeout.Infinite, executeOnlyOnce: false);

        _ = RefreshStatusAsync();

        if (launchedAtLogon)
            _ = StartGroupsAtLogonAsync();
    }

    // ---------------------------------------------------------------- menu

    private void BuildMenu()
    {
        _menu.SuspendLayout();
        foreach (var item in _menu.Items.Cast<ToolStripItem>().ToList())
        {
            _menu.Items.Remove(item);
            item.Dispose();
        }
        _groupMenus.Clear();

        if (_config.Groups.Count == 0)
        {
            _menu.Items.Add(new ToolStripMenuItem("No services configured") { Enabled = false });
        }

        foreach (var group in _config.Groups)
        {
            var root = new ToolStripMenuItem(group.Name);
            var iconSize = _menu.ImageScalingSize.Height;
            var start = new ToolStripMenuItem("Start", IconFactory.ActionIcon(GroupAction.Start, iconSize), (_, _) => _ = RunAsync(group, GroupAction.Start));
            var restart = new ToolStripMenuItem("Restart", IconFactory.ActionIcon(GroupAction.Restart, iconSize), (_, _) => _ = RunAsync(group, GroupAction.Restart));
            var stop = new ToolStripMenuItem("Stop", IconFactory.ActionIcon(GroupAction.Stop, iconSize), (_, _) => _ = RunAsync(group, GroupAction.Stop));
            root.DropDownItems.AddRange([start, restart, stop]);

            var services = new List<(string, ToolStripMenuItem)>();
            if (group.Services.Count > 0)
            {
                root.DropDownItems.Add(new ToolStripSeparator());
                foreach (var name in group.Services)
                {
                    var item = new ToolStripMenuItem(name) { ToolTipText = name };
                    root.DropDownItems.Add(item);
                    services.Add((name, item));
                }
            }

            _menu.Items.Add(root);
            _groupMenus.Add(new GroupMenu(group, root, start, restart, stop, services));
        }

        _menu.Items.Add(new ToolStripSeparator());
        _stopAllItem = new ToolStripMenuItem("Stop all", IconFactory.ActionIcon(GroupAction.Stop, _menu.ImageScalingSize.Height), (_, _) => _ = StopAllAsync());
        _menu.Items.Add(_stopAllItem);
        _menu.Items.Add(new ToolStripMenuItem("Configure…", null, (_, _) => OpenConfiguration()) { Font = new Font(_menu.Font, FontStyle.Bold) });
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()));
        _menu.ResumeLayout();

        UpdateUi();
    }

    private void ShowMenu()
    {
        // NotifyIcon only opens its menu on right click; reuse its own logic so the menu is positioned correctly.
        typeof(NotifyIcon)
            .GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)?
            .Invoke(_tray, null);
    }

    private GroupState StateOf(ServiceGroup group) =>
        _busy.Contains(group)
            ? GroupState.Pending
            : ServiceOperations.Aggregate(group.Services.Select(n => _status.GetValueOrDefault(n)));

    private static string StateText(GroupState state) => state switch
    {
        GroupState.Running => "Running",
        GroupState.Stopped => "Stopped",
        GroupState.Partial => "Partially running",
        GroupState.Pending => "Working…",
        GroupState.Missing => "Service missing",
        _ => "…",
    };

    private void UpdateUi()
    {
        var dotSize = _menu.ImageScalingSize.Height;
        var states = new List<GroupState>();

        foreach (var entry in _groupMenus)
        {
            var state = StateOf(entry.Group);
            var busy = _busy.Contains(entry.Group);
            states.Add(state);

            entry.Root.Text = $"{entry.Group.Name}";
            entry.Root.Image = IconFactory.Dot(state, dotSize);
            entry.Start.Enabled = !busy && state != GroupState.Running;
            entry.Stop.Enabled = !busy && state != GroupState.Stopped;
            entry.Restart.Enabled = !busy;

            foreach (var (name, item) in entry.Services)
            {
                if (_status.TryGetValue(name, out var info))
                {
                    item.Text = $"{info.DisplayName}";
                    item.Image = IconFactory.Dot(info.State, dotSize);
                    item.ToolTipText = $"Service name: {name}\nStartup type: {info.StartModeText}";
                }
            }
        }

        _stopAllItem.Enabled = states.Any(s => s is not GroupState.Stopped and not GroupState.Missing and not GroupState.Unknown);

        var overall = Overall(states);
        _tray.Icon = IconFactory.TrayIcon(overall);
        _tray.Text = BuildTooltip();
    }

    private static GroupState Overall(List<GroupState> states)
    {
        var known = states.Where(s => s != GroupState.Unknown).ToList();
        if (known.Count == 0) return states.Count == 0 ? GroupState.Stopped : GroupState.Unknown;
        if (known.Contains(GroupState.Pending)) return GroupState.Pending;
        if (known.All(s => s == GroupState.Running)) return GroupState.Running;
        if (known.Any(s => s is GroupState.Running or GroupState.Partial)) return GroupState.Partial;
        if (known.Contains(GroupState.Missing)) return GroupState.Missing;
        return GroupState.Stopped;
    }

    private string BuildTooltip()
    {
        const int maxLength = 127; // Windows limit for tray tooltips
        var lines = new List<string> { "Service Manager" };
        lines.AddRange(_groupMenus.Select(e => $"{e.Group.Name}: {StateText(StateOf(e.Group))}"));
        var text = string.Join("\n", lines);
        return text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
    }

    // ---------------------------------------------------------------- status

    private async Task RefreshStatusAsync()
    {
        if (_refreshing)
        {
            _refreshAgain = true;
            return;
        }

        _refreshing = true;
        try
        {
            do
            {
                _refreshAgain = false;
                var names = _config.Groups.SelectMany(g => g.Services).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var results = await Task.Run(() => names.Select(ServiceOperations.Query).ToArray());

                _status.Clear();
                foreach (var info in results) _status[info.Name] = info;
                UpdateUi();
            }
            while (_refreshAgain);
        }
        finally
        {
            _refreshing = false;
        }
    }

    // ---------------------------------------------------------------- actions

    private async Task<bool> RunAsync(ServiceGroup group, GroupAction action)
    {
        if (!_busy.Add(group)) return false;
        UpdateUi();
        try
        {
            var services = group.Services.ToArray();
            await Task.Run(() => ServiceOperations.Run(services, action));
            return true;
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(8000, $"{group.Name}: {action.ToString().ToLowerInvariant()} failed", ex.Message, ToolTipIcon.Error);
            return false;
        }
        finally
        {
            _busy.Remove(group);
            await RefreshStatusAsync();
        }
    }

    private async Task StartGroupsAtLogonAsync()
    {
        foreach (var group in _config.Groups.Where(g => g.StartAtLogon).ToList())
            await RunAsync(group, GroupAction.Start);
    }

    private async Task StopAllAsync()
    {
        foreach (var group in _config.Groups.AsEnumerable().Reverse().ToList())
        {
            if (StateOf(group) is not GroupState.Stopped and not GroupState.Missing)
                await RunAsync(group, GroupAction.Stop);
        }
    }

    // ---------------------------------------------------------------- configuration

    private void OpenConfiguration()
    {
        if (_configForm is { IsDisposed: false })
        {
            if (_configForm.WindowState == FormWindowState.Minimized)
                _configForm.WindowState = FormWindowState.Normal;
            _configForm.Activate();
            return;
        }

        _configForm = new ConfigForm(_config.Clone());
        _configForm.Saved += ApplyConfiguration;
        _configForm.FormClosed += (_, _) => _configForm = null;
        _configForm.Show();
        _configForm.Activate();
    }

    private void ApplyConfiguration(AppConfig config)
    {
        _config = config;
        BuildMenu();
        _ = RefreshStatusAsync();
    }

    protected override void ExitThreadCore()
    {
        _configForm?.Close();
        _timer.Stop();
        _tray.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _activateRegistration.Unregister(null);
            _timer.Dispose();
            _tray.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
