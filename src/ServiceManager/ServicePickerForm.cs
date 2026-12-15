namespace ServiceManager;

/// <summary>Lists the Windows services installed on this computer and lets the user tick the ones to add.</summary>
internal sealed class ServicePickerForm : Form
{
    private readonly HashSet<string> _exclude;
    private readonly HashSet<string> _checked = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _checkOrder = [];
    private readonly TextBox _filter;
    private readonly ListView _list;
    private readonly Button _ok;
    private IReadOnlyList<ServiceInfo> _all = [];
    private bool _populating;

    /// <summary>Service names in the order the user ticked them.</summary>
    public IReadOnlyList<string> SelectedServiceNames => _checkOrder;

    public ServicePickerForm(IEnumerable<string> exclude)
    {
        _exclude = new HashSet<string>(exclude, StringComparer.OrdinalIgnoreCase);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont ?? Font;
        Text = "Add services";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 520);
        MinimumSize = new Size(560, 360);
        Padding = new Padding(10);
        ShowInTaskbar = false;
        MinimizeBox = false;

        _filter = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Filter by name, e.g. sql, mysql, postgres, docker…" };
        _filter.TextChanged += (_, _) => Populate();

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
        };
        _list.Columns.Add("Display name", 340);
        _list.Columns.Add("Service name", 180);
        _list.Columns.Add("Startup type", 100);
        _list.Columns.Add("Status", 100);
        _list.ItemChecked += OnItemChecked;

        _ok = new Button { Text = "Add", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.OK, Enabled = false };
        var cancel = new Button { Text = "Cancel", AutoSize = true, MinimumSize = new Size(90, 0), DialogResult = DialogResult.Cancel };
        AcceptButton = _ok;
        CancelButton = cancel;

        var hint = new Label
        {
            Text = "Tick the services to add. They are added in the order you tick them; you can reorder them afterwards.",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
        };

        var filterRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        filterRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        filterRow.Controls.Add(new Label { Text = "Search:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        filterRow.Controls.Add(_filter, 1, 0);

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = new Padding(0, 8, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(hint, 0, 0);
        bottom.Controls.Add(_ok, 1, 0);
        bottom.Controls.Add(cancel, 2, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(filterRow, 0, 0);
        root.Controls.Add(_list, 0, 1);
        root.Controls.Add(bottom, 0, 2);
        Controls.Add(root);
        ResumeLayout(true);

        Load += (_, _) =>
        {
            Cursor = Cursors.WaitCursor;
            try { _all = ServiceOperations.GetAllServices(); }
            finally { Cursor = Cursors.Default; }
            Populate();
            _filter.Focus();
        };
    }

    private void Populate()
    {
        var terms = _filter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _populating = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var service in _all)
        {
            if (_exclude.Contains(service.Name)) continue;
            if (!terms.All(t => service.DisplayName.Contains(t, StringComparison.CurrentCultureIgnoreCase)
                                || service.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)))
                continue;

            _list.Items.Add(new ListViewItem([service.DisplayName, service.Name, service.StartModeText, service.StatusText])
            {
                Tag = service.Name,
                Checked = _checked.Contains(service.Name),
            });
        }
        _list.EndUpdate();
        _populating = false;
    }

    private void OnItemChecked(object? sender, ItemCheckedEventArgs e)
    {
        if (_populating) return;
        var name = (string)e.Item.Tag!;
        if (e.Item.Checked)
        {
            if (_checked.Add(name)) _checkOrder.Add(name);
        }
        else if (_checked.Remove(name))
        {
            _checkOrder.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        _ok.Enabled = _checkOrder.Count > 0;
        _ok.Text = _checkOrder.Count > 0 ? $"Add ({_checkOrder.Count})" : "Add";
    }
}
