using System.Net;
using Netch.Enums;
using Netch.Models.Modes.ProcessMode;
using Netch.Properties;
using Netch.Utils;

namespace Netch.Forms.ModeForms;

[Fody.ConfigureAwait(true)]
public class ModeGroupSettingsForm : BindingForm
{
    private readonly Redirector _targetOptions;

    private readonly SyncGlobalCheckBox _handleTCPCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle TCP", Margin = new Padding(4) };
    private readonly SyncGlobalCheckBox _handleUDPCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle UDP", Margin = new Padding(4) };
    private readonly SyncGlobalCheckBox _handleICMPCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle ICMP", Margin = new Padding(4) };
    private readonly TextBox _icmpDelayTextBox = new() { Width = 65, TextAlign = HorizontalAlignment.Center };

    private readonly SyncGlobalCheckBox _handleDNSCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle DNS (DNS hijacking)", Margin = new Padding(4) };
    private readonly TextBox _dnsTextBox = new() { Width = 170, TextAlign = HorizontalAlignment.Center };
    private readonly SyncGlobalCheckBox _proxyDNSCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle DNS through proxy", Margin = new Padding(4) };
    private readonly SyncGlobalCheckBox _handleProcDNSCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle handled process's DNS", Margin = new Padding(4) };

    private readonly SyncGlobalCheckBox _handleChildProcCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle child process", Margin = new Padding(4) };
    private readonly SyncGlobalCheckBox _handleLoopbackCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle local loopback", Margin = new Padding(4) };
    private readonly SyncGlobalCheckBox _handleLANCheckBox = new() { AutoCheck = false, ThreeState = true, AutoSize = true, Text = "Handle LAN", Margin = new Padding(4) };

    public ModeGroupSettingsForm(Redirector groupOptions)
    {
        _targetOptions = groupOptions;
        InitializeComponents();
        BindControls();
        i18N.TranslateForm(this);
    }

    private void InitializeComponents()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        Icon = Resources.icon;
        Text = "Mode Group Settings";

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(12)
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var groupsTable = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 12)
        };
        groupsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        groupsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        groupsTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        groupsTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // 1. Protocol Filtering
        var protocolGroup = new GroupBox
        {
            Name = "ProtocolGroupBox",
            Text = "Protocol Filtering",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 8, 0)
        };
        var protocolFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill
        };
        var icmpRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(20, 4, 0, 2)
        };
        var icmpDelayLabel = new Label
        {
            Name = "ICMPDelayLabel",
            Text = "ICMP delay(ms)",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0)
        };
        icmpRow.Controls.Add(icmpDelayLabel);
        icmpRow.Controls.Add(_icmpDelayTextBox);
        protocolFlow.Controls.Add(_handleTCPCheckBox);
        protocolFlow.Controls.Add(_handleUDPCheckBox);
        protocolFlow.Controls.Add(_handleICMPCheckBox);
        protocolFlow.Controls.Add(icmpRow);
        protocolGroup.Controls.Add(protocolFlow);

        // 2. DNS Settings
        var dnsGroup = new GroupBox
        {
            Name = "DNSGroupBox",
            Text = "DNS Settings",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 8, 0)
        };
        var dnsFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill
        };
        var dnsHostRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(20, 4, 0, 2)
        };
        var dnsHostLabel = new Label
        {
            Name = "DNSLabel",
            Text = "DNS",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 6, 0)
        };
        dnsHostRow.Controls.Add(dnsHostLabel);
        dnsHostRow.Controls.Add(_dnsTextBox);
        dnsFlow.Controls.Add(_handleDNSCheckBox);
        dnsFlow.Controls.Add(dnsHostRow);
        dnsFlow.Controls.Add(_proxyDNSCheckBox);
        dnsFlow.Controls.Add(_handleProcDNSCheckBox);
        dnsGroup.Controls.Add(dnsFlow);

        // 3. Scope & Process
        var scopeGroup = new GroupBox
        {
            Name = "ScopeGroupBox",
            Text = "Scope & Process",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 10),
            Margin = Padding.Empty
        };
        var scopeFlow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill
        };
        scopeFlow.Controls.Add(_handleChildProcCheckBox);
        scopeFlow.Controls.Add(_handleLoopbackCheckBox);
        scopeFlow.Controls.Add(_handleLANCheckBox);
        scopeGroup.Controls.Add(scopeFlow);

        groupsTable.Controls.Add(protocolGroup, 0, 0);
        groupsTable.Controls.Add(dnsGroup, 1, 0);
        groupsTable.Controls.Add(scopeGroup, 2, 0);

        // Bottom Bar
        var bottomTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty
        };
        bottomTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bottomTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var btnReset = new Button
        {
            Name = "ResetToGlobalButton",
            Text = "Reset to Global",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(110, 28),
            Padding = new Padding(8, 0, 8, 0),
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Left,
            FlatStyle = FlatStyle.System
        };
        btnReset.Click += BtnReset_Click;

        var rightButtons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Margin = Padding.Empty
        };

        var btnCancel = new Button
        {
            Name = "CancelButtonControl",
            Text = "Cancel",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(80, 28),
            Padding = new Padding(8, 0, 8, 0),
            Margin = Padding.Empty,
            DialogResult = DialogResult.Cancel,
            FlatStyle = FlatStyle.System
        };

        var btnOk = new Button
        {
            Name = "OKButton",
            Text = "OK",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(80, 28),
            Padding = new Padding(8, 0, 8, 0),
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.System
        };
        btnOk.Click += BtnOk_Click;

        rightButtons.Controls.Add(btnCancel);
        rightButtons.Controls.Add(btnOk);

        bottomTable.Controls.Add(btnReset, 0, 0);
        bottomTable.Controls.Add(rightButtons, 1, 0);

        rootLayout.Controls.Add(groupsTable, 0, 0);
        rootLayout.Controls.Add(bottomTable, 0, 1);

        Controls.Add(rootLayout);
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    private void BindControls()
    {
        var g = Global.Settings.Redirector;

        BindSyncGlobalCheckBox(_handleTCPCheckBox, b => _targetOptions.FilterTCP = b, _targetOptions.FilterTCP, g.FilterTCP);
        BindSyncGlobalCheckBox(_handleUDPCheckBox, b => _targetOptions.FilterUDP = b, _targetOptions.FilterUDP, g.FilterUDP);
        BindSyncGlobalCheckBox(_handleICMPCheckBox, b => _targetOptions.FilterICMP = b, _targetOptions.FilterICMP, g.FilterICMP);
        BindTextBox<int>(
            _icmpDelayTextBox,
            s => s >= 0,
            s => _targetOptions.ICMPDelay = _handleICMPCheckBox.Value != null ? s : null,
            _targetOptions.ICMPDelay ?? g.ICMPDelay);

        BindSyncGlobalCheckBox(_handleDNSCheckBox, b => _targetOptions.FilterDNS = b, _targetOptions.FilterDNS, g.FilterDNS);
        BindTextBox(
            _dnsTextBox,
            s => IPEndPoint.TryParse(s, out _),
            s => _targetOptions.DNSHost = _handleDNSCheckBox.Value != null ? s : null,
            _targetOptions.DNSHost ?? g.DNSHost);
        BindSyncGlobalCheckBox(_proxyDNSCheckBox, b => _targetOptions.DNSProxy = b, _targetOptions.DNSProxy, g.DNSProxy);
        BindSyncGlobalCheckBox(_handleProcDNSCheckBox, b => _targetOptions.HandleOnlyDNS = b, _targetOptions.HandleOnlyDNS, g.HandleOnlyDNS);

        BindSyncGlobalCheckBox(_handleChildProcCheckBox, b => _targetOptions.FilterParent = b, _targetOptions.FilterParent, g.FilterParent);
        BindSyncGlobalCheckBox(_handleLoopbackCheckBox, b => _targetOptions.FilterLoopback = b, _targetOptions.FilterLoopback, g.FilterLoopback);
        BindSyncGlobalCheckBox(_handleLANCheckBox, b => _targetOptions.FilterIntranet = b, _targetOptions.FilterIntranet, g.FilterIntranet);

        _dnsTextBox.DataBindings.Add(new Binding("Enabled", _handleDNSCheckBox, "Checked", true));
        _handleProcDNSCheckBox.DataBindings.Add(new Binding("Enabled", _handleDNSCheckBox, "Checked", true));
        _proxyDNSCheckBox.DataBindings.Add(new Binding("Enabled", _handleDNSCheckBox, "Checked", true));
        _icmpDelayTextBox.DataBindings.Add(new Binding("Enabled", _handleICMPCheckBox, "Checked", true));
    }

    private void BtnReset_Click(object? sender, EventArgs e)
    {
        var g = Global.Settings.Redirector;

        _handleTCPCheckBox.Value = null;
        _handleUDPCheckBox.Value = null;
        _handleICMPCheckBox.Value = null;
        _icmpDelayTextBox.Text = g.ICMPDelay.ToString();

        _handleDNSCheckBox.Value = null;
        _dnsTextBox.Text = g.DNSHost;
        _proxyDNSCheckBox.Value = null;
        _handleProcDNSCheckBox.Value = null;

        _handleChildProcCheckBox.Value = null;
        _handleLoopbackCheckBox.Value = null;
        _handleLANCheckBox.Value = null;
    }

    private void BtnOk_Click(object? sender, EventArgs e)
    {
        if (GetInvalidateValueControls().Any())
        {
            MessageBoxX.Show(i18N.Translate("Invalid value"), LogLevel.WARNING, owner: this);
            return;
        }

        SaveBinds();
        DialogResult = DialogResult.OK;
        Close();
    }
}
