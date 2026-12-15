namespace ServiceManager;

/// <summary>Edits the menu groups, the services of each group and their order, and start-up options.</summary>
internal sealed class ConfigForm : Form
{
    private readonly AppConfig _config;
    private readonly bool _autoStartInitially;

    private readonly ListView _groups;
    private readonly Button _addGroup, _removeGroup, _groupUp, _groupDown;
    private readonly GroupBox _details;
    private readonly TextBox _name;
    private readonly CheckBox _startAtLogon;
    private readonly ListView _services;
    private readonly Button _addService, _removeService, _serviceUp, _serviceDown, _setManual;
    private readonly CheckBox _startWithWindows;
    private bool _updating;

    public event Action<AppConfig>? Saved;

    public ConfigForm(AppConfig config)
    {
        _config = config;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? Font;
        Text = $"Service Manager {AppInfo.Version} — Configuration";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(940, 560);
        MinimumSize = new Size(760, 440);
        Padding = new Padding(10);
        ShowInTaskbar = true;

        // ---------- left: groups
        _groups = NewListView(multiSelect: false);
        _groups.HeaderStyle = ColumnHeaderStyle.None;
        _groups.Columns.Add("Group", 200);
        _groups.SelectedIndexChanged += (_, _) => OnGroupSelected();

        _addGroup = NewButton("Add", AddGroup);
        _removeGroup = NewButton("Remove", RemoveGroup);
        _groupUp = NewButton("Up", () => MoveGroup(-1));
        _groupDown = NewButton("Down", () => MoveGroup(+1));

        var groupsBox = new GroupBox { Text = "Menu entries", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var groupsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        groupsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        groupsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        groupsLayout.Controls.Add(_groups, 0, 0);
        groupsLayout.Controls.Add(ButtonRow(_addGroup, _removeGroup, _groupUp, _groupDown), 0, 1);
        groupsBox.Controls.Add(groupsLayout);

        // ---------- right: group details
        _name = new TextBox { Dock = DockStyle.Fill };
        _name.TextChanged += (_, _) => OnNameChanged();

        _startAtLogon = new CheckBox
        {
            Text = "Start these services automatically when Service Manager starts with Windows",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 6),
        };
        _startAtLogon.CheckedChanged += (_, _) =>
        {
            if (!_updating && SelectedGroup is { } g) g.StartAtLogon = _startAtLogon.Checked;
        };

        _services = NewListView(multiSelect: true);
        _services.Columns.Add("#", 36);
        _services.Columns.Add("Display name", 260);
        _services.Columns.Add("Service name", 150);
        _services.Columns.Add("Startup type", 100);
        _services.Columns.Add("Status", 100);
        _services.SelectedIndexChanged += (_, _) => UpdateButtons();
        _services.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) RemoveServices(); };

        _addService = NewButton("Add services…", AddServices);
        _removeService = NewButton("Remove", RemoveServices);
        _serviceUp = NewButton("Up", () => MoveService(-1));
        _serviceDown = NewButton("Down", () => MoveService(+1));
        _setManual = NewButton("Set startup type to Manual", SetManualStartup);
        new ToolTip().SetToolTip(_setManual,
            "Prevents the selected services (or all services of this entry if none is selected)\nfrom starting automatically with Windows.");

        var nameRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        nameRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        nameRow.Controls.Add(new Label { Text = "Name:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        nameRow.Controls.Add(_name, 1, 0);

        var servicesLabel = new Label
        {
            Text = "Services — started from top to bottom, stopped from bottom to top:",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 3),
        };

        _details = new GroupBox { Text = "Menu entry", Dock = DockStyle.Fill, Padding = new Padding(8) };
        var detailsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        detailsLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailsLayout.Controls.Add(nameRow, 0, 0);
        detailsLayout.Controls.Add(_startAtLogon, 0, 1);
        detailsLayout.Controls.Add(servicesLabel, 0, 2);
        detailsLayout.Controls.Add(_services, 0, 3);
        detailsLayout.Controls.Add(ButtonRow(_addService, _removeService, _serviceUp, _serviceDown, _setManual), 0, 4);
        _details.Controls.Add(detailsLayout);

        // ---------- bottom
        _autoStartInitially = SafeIsAutoStartEnabled();
        _startWithWindows = new CheckBox
        {
            Text = "Start Service Manager with Windows (in the system tray, no window)",
            AutoSize = true,
            Checked = _autoStartInitially,
            Anchor = AnchorStyles.Left,
        };

        var save = new Button { Text = "Save", AutoSize = true, MinimumSize = new Size(90, 0) };
        save.Click += (_, _) => SaveAndClose();
        var cancel = new Button { Text = "Cancel", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.Cancel };
        cancel.Click += (_, _) => Close();
        AcceptButton = save;
        CancelButton = cancel;

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(_startWithWindows, 0, 0);
        bottom.Controls.Add(save, 1, 0);
        bottom.Controls.Add(cancel, 2, 0);

        // ---------- root
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(groupsBox, 0, 0);
        root.Controls.Add(_details, 1, 0);
        root.Controls.Add(bottom, 0, 1);
        root.SetColumnSpan(bottom, 2);
        Controls.Add(root);

        ResumeLayout(true);

        _groups.Resize += (_, _) => FitLastColumn(_groups);
        _services.Resize += (_, _) => FitColumn(_services, 1);

        LoadGroups(select: _config.Groups.Count > 0 ? 0 : -1);
    }

    private ServiceGroup? SelectedGroup =>
        _groups.SelectedItems.Count > 0 ? (ServiceGroup)_groups.SelectedItems[0].Tag! : null;

    // ---------------------------------------------------------------- groups

    private void LoadGroups(int select)
    {
        _groups.BeginUpdate();
        _groups.Items.Clear();
        foreach (var group in _config.Groups)
            _groups.Items.Add(new ListViewItem(group.Name) { Tag = group });
        _groups.EndUpdate();
        FitLastColumn(_groups);

        if (select >= 0 && select < _groups.Items.Count)
        {
            _groups.Items[select].Selected = true;
            _groups.Items[select].Focused = true;
            _groups.EnsureVisible(select);
        }
        OnGroupSelected();
    }

    private void OnGroupSelected()
    {
        var group = SelectedGroup;
        _updating = true;
        _details.Enabled = group is not null;
        _name.Text = group?.Name ?? "";
        _startAtLogon.Checked = group?.StartAtLogon ?? false;
        _updating = false;
        LoadServices();
        UpdateButtons();
    }

    private void OnNameChanged()
    {
        if (_updating || SelectedGroup is not { } group) return;
        group.Name = _name.Text;
        _groups.SelectedItems[0].Text = _name.Text;
    }

    private void AddGroup()
    {
        var name = "New entry";
        for (var i = 2; _config.Groups.Any(g => g.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)); i++)
            name = $"New entry {i}";

        _config.Groups.Add(new ServiceGroup { Name = name });
        LoadGroups(_config.Groups.Count - 1);
        _name.Focus();
        _name.SelectAll();
    }

    private void RemoveGroup()
    {
        if (SelectedGroup is not { } group) return;
        if (MessageBox.Show(this, $"Remove \"{group.Name}\" from the menu?\n\nThe Windows services themselves are not changed.",
                "Remove entry", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var index = _config.Groups.IndexOf(group);
        _config.Groups.RemoveAt(index);
        LoadGroups(Math.Min(index, _config.Groups.Count - 1));
    }

    private void MoveGroup(int delta)
    {
        if (SelectedGroup is not { } group) return;
        var index = _config.Groups.IndexOf(group);
        var target = index + delta;
        if (target < 0 || target >= _config.Groups.Count) return;
        _config.Groups.RemoveAt(index);
        _config.Groups.Insert(target, group);
        LoadGroups(target);
    }

    // ---------------------------------------------------------------- services

    private void LoadServices(IReadOnlyCollection<int>? select = null)
    {
        _services.BeginUpdate();
        _services.Items.Clear();
        if (SelectedGroup is { } group)
        {
            for (var i = 0; i < group.Services.Count; i++)
            {
                var info = ServiceOperations.Query(group.Services[i]);
                var item = new ListViewItem([(i + 1).ToString(), info.DisplayName, info.Name, info.StartModeText, info.StatusText])
                {
                    Tag = info.Name,
                };
                if (!info.IsInstalled) item.ForeColor = Color.Firebrick;
                else if (info.StartMode == System.ServiceProcess.ServiceStartMode.Automatic)
                    item.ToolTipText = "This service starts automatically with Windows.";
                _services.Items.Add(item);
            }
        }
        _services.EndUpdate();

        if (select is not null)
        {
            foreach (var i in select.Where(i => i >= 0 && i < _services.Items.Count))
                _services.Items[i].Selected = true;
            if (select.Count > 0 && _services.Items.Count > 0)
                _services.EnsureVisible(Math.Clamp(select.First(), 0, _services.Items.Count - 1));
        }
        FitColumn(_services, 1);
        UpdateButtons();
    }

    private void AddServices()
    {
        if (SelectedGroup is not { } group) return;
        using var picker = new ServicePickerForm(group.Services);
        if (picker.ShowDialog(this) != DialogResult.OK) return;

        var first = group.Services.Count;
        group.Services.AddRange(picker.SelectedServiceNames);
        LoadServices(Enumerable.Range(first, group.Services.Count - first).ToList());
    }

    private void RemoveServices()
    {
        if (SelectedGroup is not { } group || _services.SelectedIndices.Count == 0) return;
        var indices = _services.SelectedIndices.Cast<int>().OrderDescending().ToList();
        foreach (var i in indices) group.Services.RemoveAt(i);
        LoadServices([Math.Min(indices.Min(), group.Services.Count - 1)]);
    }

    private void MoveService(int delta)
    {
        if (SelectedGroup is not { } group || _services.SelectedIndices.Count != 1) return;
        var index = _services.SelectedIndices[0];
        var target = index + delta;
        if (target < 0 || target >= group.Services.Count) return;
        (group.Services[index], group.Services[target]) = (group.Services[target], group.Services[index]);
        LoadServices([target]);
        _services.Focus();
    }

    private void SetManualStartup()
    {
        if (SelectedGroup is not { } group || group.Services.Count == 0) return;
        var names = _services.SelectedItems.Count > 0
            ? _services.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToList()
            : group.Services.ToList();

        if (MessageBox.Show(this,
                $"Set the startup type of these services to Manual?\n\n{string.Join("\n", names)}\n\n" +
                "They will no longer start automatically with Windows; start them from the tray menu when you need them.",
                "Set startup type", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var errors = new List<string>();
        Cursor = Cursors.WaitCursor;
        try
        {
            foreach (var name in names)
            {
                try { ServiceOperations.SetManualStartup(name); }
                catch (Exception ex) { errors.Add(ex.Message); }
            }
        }
        finally
        {
            Cursor = Cursors.Default;
        }

        LoadServices(_services.SelectedIndices.Cast<int>().ToList());
        if (errors.Count > 0)
            MessageBox.Show(this, string.Join("\n\n", errors), "Set startup type", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // ---------------------------------------------------------------- save

    private void SaveAndClose()
    {
        foreach (var group in _config.Groups) group.Name = group.Name.Trim();

        var empty = _config.Groups.FirstOrDefault(g => g.Name.Length == 0);
        if (empty is not null)
        {
            SelectGroup(empty);
            MessageBox.Show(this, "Every menu entry needs a name.", "Configuration", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _name.Focus();
            return;
        }

        var duplicate = _config.Groups
            .GroupBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            SelectGroup(duplicate.Last());
            MessageBox.Show(this, $"There is more than one entry named \"{duplicate.Key}\".", "Configuration",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _name.Focus();
            return;
        }

        try
        {
            if (_startWithWindows.Checked != _autoStartInitially)
            {
                if (_startWithWindows.Checked) AutoStart.Enable();
                else AutoStart.Disable();
            }
            ConfigStore.Save(_config);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Could not save", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Saved?.Invoke(_config.Clone());
        Close();
    }

    private void SelectGroup(ServiceGroup group) => LoadGroups(_config.Groups.IndexOf(group));

    // ---------------------------------------------------------------- helpers

    private void UpdateButtons()
    {
        var group = SelectedGroup;
        var groupIndex = group is null ? -1 : _config.Groups.IndexOf(group);
        _removeGroup.Enabled = group is not null;
        _groupUp.Enabled = groupIndex > 0;
        _groupDown.Enabled = groupIndex >= 0 && groupIndex < _config.Groups.Count - 1;

        var selected = _services.SelectedIndices.Count;
        var serviceIndex = selected == 1 ? _services.SelectedIndices[0] : -1;
        _removeService.Enabled = selected > 0;
        _serviceUp.Enabled = serviceIndex > 0;
        _serviceDown.Enabled = serviceIndex >= 0 && serviceIndex < _services.Items.Count - 1;
        _setManual.Enabled = _services.Items.Count > 0;
    }

    private static bool SafeIsAutoStartEnabled()
    {
        try { return AutoStart.IsEnabled(); } catch { return false; }
    }

    private static ListView NewListView(bool multiSelect) => new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        MultiSelect = multiSelect,
        ShowItemToolTips = true,
    };

    private static Button NewButton(string text, Action onClick)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(64, 0) };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static FlowLayoutPanel ButtonRow(params Control[] buttons)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 4, 0, 0) };
        row.Controls.AddRange(buttons);
        return row;
    }

    private static void FitLastColumn(ListView list)
    {
        if (list.Columns.Count == 0) return;
        list.Columns[^1].Width = Math.Max(60, list.ClientSize.Width - 4);
    }

    /// <summary>Gives the remaining width of the list to one column.</summary>
    private static void FitColumn(ListView list, int index)
    {
        var others = list.Columns.Cast<ColumnHeader>().Where(c => c.Index != index).Sum(c => c.Width);
        list.Columns[index].Width = Math.Max(120, list.ClientSize.Width - others - 4);
    }
}
