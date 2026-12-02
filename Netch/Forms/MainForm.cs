using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Microsoft.VisualStudio.Threading;
using Microsoft.Win32;
using Netch.Controllers;
using Netch.Enums;
using Netch.Forms.ModeForms;
using Netch.Interfaces;
using Netch.Models;
using Netch.Models.Modes;
using Netch.Models.Modes.ProcessMode;
using Netch.Properties;
using Netch.Services;
using Netch.Utils;

namespace Netch.Forms;

[Fody.ConfigureAwait(true)]
public partial class MainForm : Form
{
    #region Start

    private readonly Dictionary<string, object> _mainFormText = new();
    private readonly NativeMenuHelper _nativeMenu = new();
    private readonly List<NativeMenuHelper.ServerAddEntry> _serverAddEntries = new();

    private bool _textRecorded;
    private bool _coreIdleEnabled = true;
    private bool _newVersionVisible;
    private bool _newVersionEnabled = true;
    private string _newVersionText = string.Empty;
    private bool _isExiting;

    public MainForm()
    {
        InitializeComponent();
        Icon = Resources.icon;
        NotifyIcon.Icon = Resources.tray_icon;

        AddAddServerToolStripMenuItems();

        #region i18N Translations

        if (Flags.NoSupport)
            _mainFormText.Add(Name, new[] { "{0} ({1})", "SwiftRelay", "No Support" });

        #endregion

        // 监听电源事件
        SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;
    }

    private void AddAddServerToolStripMenuItems()
    {
        foreach (var serversUtil in ServerHelper.ServerUtilDictionary.Values.OrderBy(i => i.Priority).Where(i => !string.IsNullOrEmpty(i.FullName)))
        {
            var util = serversUtil;
            _serverAddEntries.Add(new NativeMenuHelper.ServerAddEntry(util.FullName, () => CreateServer(util)));
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RebuildNativeMenu();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _nativeMenu.Dispose();
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (_nativeMenu.TryExecuteCommand(this, ref m))
            return;

        base.WndProc(ref m);
    }

    private void RebuildNativeMenu()
    {
        if (!IsHandleCreated)
            return;

        _nativeMenu.AttachOrRebuild(this, new NativeMenuHelper.MenuSpec
        {
            CoreIdleEnabled = _coreIdleEnabled,
            OnImportServersFromClipboard = () => ImportServersFromClipboardToolStripMenuItem_Click(this, EventArgs.Empty),
            ServerAddItems = _serverAddEntries,
            OnCreateProcessMode = () => CreateProcessModeToolStripButton_Click(this, EventArgs.Empty),
            OnCreateRouteTableMode = () => createRouteTableModeToolStripMenuItem_Click(this, EventArgs.Empty),
            OnMultiMode = () => MultiModeToolStripMenuItem_Click(this, EventArgs.Empty),
            OnReloadModes = () => ReloadModesToolStripMenuItem_Click(this, EventArgs.Empty),
            OnOpenDirectory = () => OpenDirectoryToolStripMenuItem_Click(this, EventArgs.Empty),
            OnShowHideConsole = () => ShowHideConsoleToolStripMenuItem_Click(this, EventArgs.Empty),
            OnCleanDnsCache = () => CleanDNSCacheToolStripMenuItem_Click(this, EventArgs.Empty),
            OnVerifyBinFiles = () => VerifyBinFilesToolStripMenuItem_Click(this, EventArgs.Empty),
            OnUninstallService = () => UninstallServiceToolStripMenuItem_Click(this, EventArgs.Empty),
            OnRemoveFirewallRules = () => RemoveNetchFirewallRulesToolStripMenuItem_Click(this, EventArgs.Empty),
            OnCheckForUpdates = () => CheckForUpdatesToolStripMenuItem_Click(this, EventArgs.Empty),
            OnFaq = () => fAQToolStripMenuItem_Click(this, EventArgs.Empty),
            OnExit = () => ForceExitToolStripMenuItem_Click(this, EventArgs.Empty),
            VersionText = UpdateChecker.Version,
            OnVersionClick = () => VersionLabel_Click(this, EventArgs.Empty),
            NewVersionVisible = _newVersionVisible,
            NewVersionEnabled = _newVersionEnabled,
            NewVersionText = _newVersionText,
            OnNewVersionClick = () => NewVersionLabel_Click(this, EventArgs.Empty),
            OnAboutClick = () => AboutToolStripButton_Click(this, EventArgs.Empty)
        });
    }

    private void MainForm_Load(object sender, EventArgs e)
    {
        LoadServers();
        SelectLastServer();
        DelayTestHelper.UpdateTick(true);

        ModeService.Instance.Load();
        LoadModes();

        // 加载翻译
        TranslateControls();

        var modeTip = i18N.Translate("ModeType_Tooltip");
        if (modeTip == "ModeType_Tooltip")
            modeTip = "[1] Process Mode: Intercept & proxy process traffic\n[2] Share Mode: Share proxy to LAN devices\n[3] TUN Mode: Virtual TUN adapter to route IP traffic";
        var modeToolTip = new ToolTip();
        modeToolTip.SetToolTip(ModeLabel, modeTip);
        modeToolTip.SetToolTip(ModeComboBox, modeTip);

        MultiModePictureBox.Image = CreateMultiModeIcon();
        modeToolTip.SetToolTip(MultiModePictureBox, i18N.Translate("Run multiple modes simultaneously / Mode group management"));

        // 隐藏 ConnectivityStatusLabel
        ConnectivityStatusVisible(false);

        // 加载快速配置
        LoadProfiles();
        UpdateComboBoxItemHeights();
        SyncContentBounds();

        // 检查更新
        if (Global.Settings.CheckUpdateWhenOpened)
            CheckUpdateAsync().Forget();

        // 打开软件时启动加速，产生开始按钮点击事件
        if (Global.Settings.StartWhenOpened)
            ControlButton.PerformClick();

        try
        {
            Program.SingleInstance?.StartListenServer();
        }
        catch (InvalidOperationException)
        {
            // Ignored when MainForm is hosted outside Program.Main (e.g., tests)
        }
    }

    private void UpdateComboBoxItemHeights()
    {
        // Align OwnerDrawFixed ComboBox total height with ProfileNameText height at the current DPI.
        var chrome = Math.Max(LogicalToDeviceUnits(4), ServerComboBox.Height - ServerComboBox.ItemHeight);
        var height = Math.Max(Font.Height, ProfileNameText.Height - chrome);
        ServerComboBox.ItemHeight = height;
        ModeComboBox.ItemHeight = height;
    }

    private void SyncContentBounds()
    {
        flowLayoutPanel1.Top = LogicalToDeviceUnits(6);
        flowLayoutPanel1.Margin = new Padding(
            LogicalToDeviceUnits(12),
            LogicalToDeviceUnits(6),
            LogicalToDeviceUnits(12),
            StatusStrip.Height + LogicalToDeviceUnits(6) + SystemInformation.MenuHeight);
        PerformLayout();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateComboBoxItemHeights();
        SyncContentBounds();
    }

    private void TranslateControls()
    {
        #region Record English

        if (!_textRecorded)
        {
            void RecordText(Component component)
            {
                try
                {
                    switch (component)
                    {
                        case TextBoxBase:
                        case ListControl:
                            break;
                        case Control c:
                            _mainFormText.Add(c.Name, c.Text);
                            break;
                        case ToolStripItem c:
                            _mainFormText.Add(c.Name, c.Text);
                            break;
                    }
                }
                catch (ArgumentException)
                {
                    // ignored
                }
            }

            Utils.Utils.ComponentIterator(this, RecordText);
            _textRecorded = true;
        }

        #endregion

        #region Translate

        void TranslateText(Component component)
        {
            switch (component)
            {
                case TextBoxBase:
                case ListControl:
                    break;
                case Control c:
                    if (_mainFormText.ContainsKey(c.Name))
                        c.Text = ControlText(c.Name);

                    break;
                case ToolStripItem c:
                    if (_mainFormText.ContainsKey(c.Name))
                        c.Text = ControlText(c.Name);

                    break;
            }

            string ControlText(string name)
            {
                var value = _mainFormText[name];
                if (value.Equals(string.Empty))
                    return string.Empty;

                if (value is object[] values)
                    return i18N.TranslateFormat((string)values.First(), values.Skip(1).ToArray());

                return i18N.Translate(value);
            }
        }

        Utils.Utils.ComponentIterator(this, TranslateText);

        #endregion

        UsedBandwidthLabel.Text = $@"{i18N.Translate("Used", ": ")}0 KB";
        State = State;
        if (_newVersionVisible && _newVersionEnabled)
            _newVersionText = i18N.Translate("New version available");
        RebuildNativeMenu();
    }

    #endregion

    #region Controls

    #region MenuStrip

    #region Server

    private async void ImportServersFromClipboardToolStripMenuItem_Click(object sender, EventArgs e)
    {
        var texts = Clipboard.GetText();
        if (string.IsNullOrWhiteSpace(texts))
            return;

        var servers = ShareLink.ParseText(texts);
        foreach (var server in servers)
            server.Group = Constants.DefaultGroup;

        Global.Settings.Server.AddRange(servers);
        NotifyTip(i18N.TranslateFormat("Import {0} server(s) from Clipboard", servers.Count));

        LoadServers();
        await Configuration.SaveAsync();
    }

    private async void CreateServer(IServerUtil util)
    {
        Hide();
        util.Create();

        LoadServers();
        await Configuration.SaveAsync();
        Show();
    }

    #endregion

    #region Mode

    private void CreateProcessModeToolStripButton_Click(object sender, EventArgs e)
    {
        Hide();
        new ProcessForm().ShowDialog();
        Show();
    }

    private void createRouteTableModeToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Hide();
        new RouteForm().ShowDialog();
        Show();
    }

    private void MultiModeToolStripMenuItem_Click(object sender, EventArgs e)
    {
        OpenMultiModeForm();
    }

    private void ReloadModesToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Enabled = false;
        try
        {
            ModeService.Instance.Load();
        LoadModes();
        }
        finally
        {
            Enabled = true;
        }
    }

    #endregion

    #region Options

    private async void CheckForUpdatesToolStripMenuItem_Click(object sender, EventArgs e)
    {
        void OnNewVersionNotFound(object? o, EventArgs? args)
        {
            NotifyTip(i18N.Translate("Already latest version"));
        }

        void OnNewVersionFoundFailed(object? o, EventArgs? args)
        {
            NotifyTip(i18N.Translate("Check for update failed"), info: false);
        }

        try
        {
            UpdateChecker.NewVersionNotFound += OnNewVersionNotFound;
            UpdateChecker.NewVersionFoundFailed += OnNewVersionFoundFailed;
            await CheckUpdateAsync();
        }
        finally
        {
            UpdateChecker.NewVersionNotFound -= OnNewVersionNotFound;
            UpdateChecker.NewVersionFoundFailed -= OnNewVersionFoundFailed;
        }
    }

    private void OpenDirectoryToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Utils.Utils.Open(".\\");
    }

    private async void CleanDNSCacheToolStripMenuItem_Click(object sender, EventArgs e)
    {
        try
        {
            await Task.Run(() =>
            {
                NativeMethods.RefreshDNSCache();
                DnsUtils.ClearCache();
            });

            NotifyTip(i18N.Translate("DNS cache cleanup succeeded"));
        }
        catch (Exception)
        {
            // ignored
        }
        finally
        {
            StatusText();
        }
    }

    private void VerifyBinFilesToolStripMenuItem_Click(object sender, EventArgs e)
    {
        BinIntegrityService.CheckBinFiles(this, silentIfValid: false);
    }

    private async void UninstallServiceToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Enabled = false;
        StatusText(i18N.TranslateFormat("Uninstalling {0}", "NetFilter Service"));
        try
        {
            var task = Task.Run(NFController.UninstallDriver);

            if (await task)
                NotifyTip(i18N.TranslateFormat("{0} has been uninstalled", "NetFilter Service"));
        }
        finally
        {
            StatusText();
            Enabled = true;
        }
    }

    private void RemoveNetchFirewallRulesToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Firewall.RemoveNetchFwRules();
    }

    private void ShowHideConsoleToolStripMenuItem_Click(object sender, EventArgs e)
    {
        var windowStyles = (WINDOW_STYLE)PInvoke.GetWindowLong(new HWND(Program.ConsoleHwnd), WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        var visible = windowStyles.HasFlag(WINDOW_STYLE.WS_VISIBLE);
        PInvoke.ShowWindow(Program.ConsoleHwnd, visible ? SHOW_WINDOW_CMD.SW_HIDE : SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
    }

    #endregion

    /// <summary>
    ///     菜单栏强制退出
    /// </summary>
    private void ForceExitToolStripMenuItem_Click(object sender, EventArgs e)
    {
        Exit(true);
    }

    private void VersionLabel_Click(object sender, EventArgs e)
    {
        Utils.Utils.Open($"https://github.com/{UpdateChecker.Owner}/{UpdateChecker.Repo}/releases");
    }

    private async void NewVersionLabel_Click(object sender, EventArgs e)
    {
        if (ModifierKeys == Keys.Control || !UpdateChecker.LatestRelease!.assets.Any())
        {
            Utils.Utils.Open(UpdateChecker.LatestVersionUrl!);
            return;
        }

        if (MessageBoxX.Show(i18N.Translate($"Download and install now?\n\n{UpdateChecker.GetLatestReleaseContent()}"), confirm: true) !=
            DialogResult.OK)
            return;

        NotifyTip(i18N.Translate("Start downloading new version"));
        _newVersionEnabled = false;
        _newVersionText = "...";
        _nativeMenu.UpdateNewVersionItemText(this, _newVersionText, false);

        try
        {
            var progress = new Progress<int>();
            progress.ProgressChanged += (_, percentage) =>
            {
                _newVersionText = $"{percentage}%";
                _nativeMenu.UpdateNewVersionItemText(this, _newVersionText, false);
            };

            string downloadDirectory = Path.Combine(Global.NetchDir, "data");

            var (updateFileName, sha256) = UpdateChecker.GetLatestUpdateFileNameAndHashForCurrentEdition();
            var updateFileUrl = UpdateChecker.GetAssetDownloadUrl(updateFileName)
                ?? throw new MessageException(i18N.Translate("Download Update File Failed: missing release asset URL"));

            var updateFileFullName = Path.Combine(downloadDirectory, updateFileName);
            var updater = new Updater(updateFileFullName, Global.NetchDir);

            var downloaded = false;
            if (File.Exists(updateFileFullName) && !string.IsNullOrEmpty(sha256))
            {
                var fileHash = await Utils.Utils.Sha256CheckSumAsync(updateFileFullName);
                if (string.Equals(fileHash, sha256, StringComparison.OrdinalIgnoreCase))
                    downloaded = true;
                else
                    File.Delete(updateFileFullName);
            }

            if (!downloaded)
            {
                try
                {
                    await WebUtil.DownloadFileAsync(updateFileUrl, updateFileFullName, progress);
                }
                catch (Exception e1)
                {
                    Log.Warning(e1, "Download Update File Failed");
                    throw new MessageException($"Download Update File Failed: {e1.Message}");
                }

                var fileHash = await Utils.Utils.Sha256CheckSumAsync(updateFileFullName);
                if (string.IsNullOrEmpty(sha256) || !string.Equals(fileHash, sha256, StringComparison.OrdinalIgnoreCase))
                    throw new MessageException(i18N.Translate("The downloaded file has the wrong hash"));
            }

            await StopAsync();
            await Configuration.SaveAsync();

            // Update
            await Task.Run(updater.ApplyUpdate);

            // release mutex, exit
            Program.SingleInstance.Dispose();
            Process.Start(Global.NetchExecutable);
            Environment.Exit(0);
        }
        catch (MessageException exception)
        {
            NotifyTip(exception.Message, info: false);
        }
        catch (Exception exception)
        {
            Log.Error(exception, "Unhandled Update error");
            NotifyTip(exception.Message, info: false);
        }
        finally
        {
            _newVersionVisible = false;
            _newVersionEnabled = true;
            _newVersionText = string.Empty;
            RebuildNativeMenu();
        }
    }

    private void AboutToolStripButton_Click(object sender, EventArgs e)
    {
        Hide();
        new AboutForm().ShowDialog();
        Show();
    }

    private void fAQToolStripMenuItem_Click(object sender, EventArgs e)
    {
        var url = i18N.LangCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "https://github.com/Mightnire/SwiftRelay#使用指南"
            : "https://github.com/Mightnire/SwiftRelay/blob/main/README_EN.md#usage";
        Utils.Utils.Open(url);
    }

    #endregion

    #region ControlButton

    private async void ControlButton_Click(object? sender, EventArgs? e)
    {
        if (!IsWaiting())
        {
            await StopCoreAsync();
            return;
        }

        Configuration.SaveAsync().Forget();

        // 服务器、模式 需选择
        if (ServerComboBox.SelectedItem is not Server server)
        {
            MessageBoxX.Show(i18N.Translate("Please select a server first"));
            return;
        }

        if (ModeComboBox.SelectedItem is not Mode mode)
        {
            MessageBoxX.Show(i18N.Translate("Please select a mode first"));
            return;
        }

        if (!BinIntegrityService.CheckBinFiles(this))
            return;

        State = State.Starting;

        try
        {
            await MainController.StartAsync(server, mode);
        }
        catch (Exception exception)
        {
            State = State.Stopped;
            StatusText(i18N.Translate("Start failed"));
            MessageBoxX.Show(exception.Message, LogLevel.ERROR);
            return;
        }

        State = State.Started;

        Task.Run(Bandwidth.NetTraffic).Forget();
        DiscoveryNatTypeAsync().Forget();
        HttpConnectAsync().Forget();

        if (Global.Settings.MinimizeWhenStarted)
            Minimize();

        // 自动检测延迟
        async Task StartedPingAsync()
        {
            while (State == State.Started)
            {
                if (Global.Settings.StartedPingInterval >= 0)
                {
                    await server.PingAsync();
                    ServerComboBox.Refresh();

                    await Task.Delay(Global.Settings.StartedPingInterval * 1000);
                }
                else
                {
                    await Task.Delay(5000);
                }
            }
        }

        StartedPingAsync().Forget();
    }

    #endregion

    #region SettingsButton

    private void SettingsButton_Click(object sender, EventArgs e)
    {
        var oldSettings = Global.Settings.ShallowCopy();

        Hide();
        new SettingForm().ShowDialog();

        if (oldSettings.Language != Global.Settings.Language)
        {
            i18N.Load(Global.Settings.Language);
            TranslateControls();
            LoadModes();
            LoadProfiles();
        }

        if (oldSettings.DetectionTick != Global.Settings.DetectionTick)
            DelayTestHelper.UpdateTick(true);

        if (oldSettings.ProfileCount != Global.Settings.ProfileCount)
            LoadProfiles();

        Show();
    }

    #endregion

    #region Server

    private void LoadServers()
    {
        ServerComboBox.Items.Clear();
        ServerComboBox.Items.AddRange(Global.Settings.Server.Cast<object>().ToArray());
        SelectLastServer();
    }

    private void SelectLastServer()
    {
        // 如果值合法，选中该位置
        if (Global.Settings.ServerComboBoxSelectedIndex > 0 && Global.Settings.ServerComboBoxSelectedIndex < ServerComboBox.Items.Count)
            ServerComboBox.SelectedIndex = Global.Settings.ServerComboBoxSelectedIndex;
        // 如果值非法，且当前 ServerComboBox 中有元素，选择第一个位置
        else if (ServerComboBox.Items.Count > 0)
            ServerComboBox.SelectedIndex = 0;

        // 如果当前 ServerComboBox 中没元素，不做处理
    }

    private void ServerComboBox_SelectionChangeCommitted(object sender, EventArgs o)
    {
        Global.Settings.ServerComboBoxSelectedIndex = ServerComboBox.SelectedIndex;
    }

    private async void EditServerPictureBox_Click(object sender, EventArgs e)
    {
        // 当前ServerComboBox中至少有一项
        if (!(ServerComboBox.SelectedItem is Server server))
        {
            MessageBoxX.Show(i18N.Translate("Please select a server first"));
            return;
        }

        Hide();
        ServerHelper.GetUtilByTypeName(server.Type).Edit(server);
        LoadServers();
        await Configuration.SaveAsync();
        Show();
    }

    private async void SpeedPictureBox_Click(object sender, EventArgs e)
    {
        void Enable()
        {
            ServerComboBox.Refresh();
            Enabled = true;
            StatusText();
        }

        Enabled = false;
        StatusText(i18N.Translate("Testing"));

        if (!IsWaiting() || ModifierKeys == Keys.Control)
        {
            (ServerComboBox.SelectedItem as Server)?.PingAsync();
            Enable();
        }
        else
        {
            await DelayTestHelper.PerformTestAsync(true);
            Enable();
        }
    }

    private void CopyLinkPictureBox_Click(object sender, EventArgs e)
    {
        // 当前ServerComboBox中至少有一项
        if (!(ServerComboBox.SelectedItem is Server server))
        {
            MessageBoxX.Show(i18N.Translate("Please select a server first"));
            return;
        }

        try
        {
            //听说巨硬BUG经常会炸，所以Catch一下 :D
            string text;
            if (ModifierKeys == Keys.Control)
                text = ShareLink.GetNetchLink(server);
            else
                text = ShareLink.GetShareLink(server);

            Clipboard.SetText(text);
        }
        catch (Exception)
        {
            // ignored
        }
    }

    private void DeleteServerPictureBox_Click(object sender, EventArgs e)
    {
        // 当前 ServerComboBox 中至少有一项
        if (!(ServerComboBox.SelectedItem is Server server))
        {
            MessageBoxX.Show(i18N.Translate("Please select a server first"));
            return;
        }

        Global.Settings.Server.Remove(server);
        LoadServers();
    }

    #endregion

    #region Mode

    public void LoadModes()
    {
        if (InvokeRequired)
        {
            Invoke(LoadModes);
            return;
        }

        ModeComboBox.Items.Clear();
        ModeComboBox.Items.AddRange(Global.Modes.Cast<object>().ToArray());
        ModeComboBox.Tag = null;
        SelectLastMode();
    }

    private void SelectLastMode()
    {
        if (Global.Settings.TemporaryMode != null)
        {
            if (CompositeMode.TryRestoreTemporary(Global.Settings.TemporaryMode, Global.Modes, out var restored, out var missing) && restored != null)
            {
                ApplyTemporaryMode(restored, persistAsActive: false);
                WarnMissingTemporarySubModes(missing, deferOnStartup: true);
                return;
            }

            Global.Settings.TemporaryMode = null;
            if (IsHandleCreated)
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                        MessageBoxX.Show(i18N.Translate("Mode not found."), LogLevel.WARNING, owner: this);
                });
        }

        // 如果值合法，选中该位置
        if (Global.Settings.ModeComboBoxSelectedIndex > 0 && Global.Settings.ModeComboBoxSelectedIndex < ModeComboBox.Items.Count)
            ModeComboBox.SelectedIndex = Global.Settings.ModeComboBoxSelectedIndex;
        // 如果值非法，且当前 ModeComboBox 中有元素，选择第一个位置
        else if (ModeComboBox.Items.Count > 0)
            ModeComboBox.SelectedIndex = 0;

        // 如果当前 ModeComboBox 中没元素，不做处理
    }

    private void RemoveTemporaryModesFromComboBox()
    {
        for (var i = ModeComboBox.Items.Count - 1; i >= 0; i--)
        {
            if (ModeComboBox.Items[i] is CompositeMode { IsTemporary: true })
                ModeComboBox.Items.RemoveAt(i);
        }
    }

    private void ApplyTemporaryMode(CompositeMode comp, bool persistAsActive)
    {
        RemoveTemporaryModesFromComboBox();
        ModeComboBox.Items.Add(comp);
        ModeComboBox.SelectedItem = comp;

        if (persistAsActive)
        {
            Global.Settings.TemporaryMode = new TemporaryModeData
            {
                Remark = comp.i18NRemark,
                SubModes = comp.SubModes.ToList(),
                Options = RedirectorOptions.FromMode(comp)
            };
            Global.Settings.ModeComboBoxSelectedIndex = -1;
        }
    }

    private void ClearPersistedTemporaryMode(Mode? keepSelected = null)
    {
        Global.Settings.TemporaryMode = null;
        RemoveTemporaryModesFromComboBox();

        if (keepSelected != null && ModeComboBox.Items.Contains(keepSelected))
            ModeComboBox.SelectedItem = keepSelected;
    }

    private void WarnMissingTemporarySubModes(List<string> missingSubModes, bool deferOnStartup)
    {
        if (missingSubModes.Count == 0)
            return;

        var message = i18N.TranslateFormat(
            "Some sub-modes in the temporary combination were not found and have been skipped:\n{0}",
            string.Join("\n", missingSubModes));

        if (deferOnStartup)
        {
            if (IsHandleCreated)
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                        MessageBoxX.Show(message, LogLevel.WARNING, owner: this);
                });
        }
        else
        {
            MessageBoxX.Show(message, LogLevel.WARNING, owner: this);
        }
    }

    private void ModeComboBox_SelectionChangeCommitted(object sender, EventArgs o)
    {
        try
        {
            var selected = ModeComboBox.SelectedItem as Mode;
            if (selected is CompositeMode { IsTemporary: true })
            {
                Global.Settings.ModeComboBoxSelectedIndex = -1;
                return;
            }

            ClearPersistedTemporaryMode(keepSelected: selected);
            Global.Settings.ModeComboBoxSelectedIndex = selected != null ? Math.Max(0, Global.Modes.IndexOf(selected)) : 0;
            Configuration.SaveAsync().Forget();
        }
        catch
        {
            Global.Settings.ModeComboBoxSelectedIndex = 0;
        }
    }

    private void EditModePictureBox_Click(object sender, EventArgs e)
    {
        // 当前ModeComboBox中至少有一项
        if (ModeComboBox.SelectedIndex == -1)
        {
            MessageBoxX.Show(i18N.Translate("Please select a mode first"));
            return;
        }

        var mode = (Mode)ModeComboBox.SelectedItem;
        if (ModifierKeys == Keys.Control)
        {
            Utils.Utils.Open(mode.FullName);
            return;
        }

        if (mode is CompositeMode compositeMode)
        {
            OpenMultiModeForm(compositeMode.IsTemporary ? null : compositeMode);
            return;
        }

        switch (mode.Type)
        {
            case ModeType.ProcessMode:
                Hide();
                new ProcessForm(mode).ShowDialog();
                Show();
                break;
            case ModeType.TunMode:
                Hide();
                new RouteForm(mode).ShowDialog();
                Show();
                break;
            case ModeType.ShareMode:
            // throw new NotImplementedException();
            default:
                Utils.Utils.Open(mode.FullName);
                break;
        }
    }

    private void MultiModePictureBox_Click(object? sender, EventArgs e)
    {
        OpenMultiModeForm();
    }

    private void OpenMultiModeForm(CompositeMode? editingGroup = null)
    {
        IEnumerable<Redirector>? preselected = null;
        if (ModeComboBox.SelectedItem is CompositeMode compositeMode)
        {
            var resolved = new List<Redirector>();
            foreach (var subPath in compositeMode.SubModes)
            {
                var match = Global.Modes.OfType<Redirector>().FirstOrDefault(m =>
                    m is not CompositeMode &&
                    (m.FullName.EndsWith(subPath, StringComparison.OrdinalIgnoreCase) ||
                     Path.GetFileName(m.FullName).Equals(Path.GetFileName(subPath), StringComparison.OrdinalIgnoreCase)));
                if (match != null)
                    resolved.Add(match);
            }
            if (resolved.Count > 0)
                preselected = resolved;
        }
        else if (ModeComboBox.SelectedItem is Redirector redirector)
        {
            preselected = new[] { redirector };
        }

        Hide();
        var initialOptions = editingGroup ?? (ModeComboBox.SelectedItem is CompositeMode { IsTemporary: true } activeTemp ? activeTemp : null);
        using var form = new MultiModeForm(preselected, editingGroup, initialOptions);
        var result = form.ShowDialog();
        Show();

        if (result == DialogResult.OK && form.ResultMode != null)
        {
            if (form.ResultMode is CompositeMode comp && comp.IsTemporary)
            {
                ApplyTemporaryMode(comp, persistAsActive: true);
            }
            else
            {
                ClearPersistedTemporaryMode();
                LoadModes();
                var found = ModeComboBox.Items.OfType<Mode>().FirstOrDefault(m =>
                    (!string.IsNullOrEmpty(form.ResultMode.FullName) && m.FullName.Equals(form.ResultMode.FullName, StringComparison.OrdinalIgnoreCase)) ||
                    m.i18NRemark.Equals(form.ResultMode.i18NRemark, StringComparison.OrdinalIgnoreCase));
                if (found != null)
                {
                    ModeComboBox.SelectedItem = found;
                    Global.Settings.ModeComboBoxSelectedIndex = Math.Max(0, Global.Modes.IndexOf(found));
                }
            }

            Configuration.SaveAsync().Forget();
        }
    }

    private static Bitmap CreateMultiModeIcon()
    {
        var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        // Back card / window
        using var penBack = new Pen(Color.FromArgb(120, 120, 120), 2.0f);
        g.DrawRectangle(penBack, 9, 3, 18, 18);

        // Front card / window (fill with background color to occlude back card)
        using var brushFront = new SolidBrush(SystemColors.Control);
        g.FillRectangle(brushFront, 3, 9, 18, 18);

        using var penFront = new Pen(Color.FromArgb(40, 40, 40), 2.0f);
        g.DrawRectangle(penFront, 3, 9, 18, 18);

        // Checkmark on front card
        using var penCheck = new Pen(Color.FromArgb(0, 120, 215), 2.5f);
        penCheck.StartCap = System.Drawing.Drawing2D.LineCap.Round;
        penCheck.EndCap = System.Drawing.Drawing2D.LineCap.Round;
        g.DrawLines(penCheck, new[]
        {
            new Point(7, 18),
            new Point(11, 22),
            new Point(17, 14)
        });

        return bmp;
    }

    private void DeleteModePictureBox_Click(object sender, EventArgs e)
    {
        // 当前ModeComboBox中至少有一项
        if (ModeComboBox.Items.Count <= 0 || ModeComboBox.SelectedIndex == -1)
        {
            MessageBoxX.Show(i18N.Translate("Please select a mode first"));
            return;
        }

        if (ModeComboBox.SelectedItem is CompositeMode { IsTemporary: true })
        {
            ClearPersistedTemporaryMode();
            SelectLastMode();
            Configuration.SaveAsync().Forget();
            return;
        }

        ModeService.Delete((Mode)ModeComboBox.SelectedItem);
        SelectLastMode();
    }

    #endregion

    #region Profile

    public void LoadProfiles()
    {
        // Clear
        foreach (var button in ProfileTable.Controls)
            ((Button)button).Dispose();

        ProfileTable.Controls.Clear();
        ProfileTable.ColumnStyles.Clear();
        ProfileTable.RowStyles.Clear();

        var profileCount = Global.Settings.ProfileCount;
        if (profileCount == 0)
        {
            // Hide Profile GroupBox, Change window size
            ProfileLabel.Visible = false;
            ProfileNameText.Visible = false;
            ProfileGroupBox.Visible = false;
        }
        else
        {
            ProfileLabel.Visible = true;
            ProfileNameText.Visible = true;
            ProfileGroupBox.Visible = true;

            // Load Profiles
            if (Global.Settings.ProfileTableColumnCount == 0)
                Global.Settings.ProfileTableColumnCount = 5;

            var columnCount = Global.Settings.ProfileTableColumnCount;

            ProfileTable.ColumnCount = profileCount >= columnCount ? columnCount : profileCount;
            ProfileTable.RowCount = (int)Math.Ceiling(profileCount / (float)columnCount);

            for (var i = 0; i < profileCount; ++i)
            {
                var profile = Global.Settings.Profiles.SingleOrDefault(p => p.Index == i);
                var b = new Button
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(LogicalToDeviceUnits(3)),
                    MinimumSize = new Size(0, LogicalToDeviceUnits(38)),
                    Text = profile?.ProfileName ?? i18N.Translate("None"),
                    Tag = profile
                };

                b.Click += ProfileButton_Click;
                ProfileTable.Controls.Add(b, i % columnCount, i / columnCount);
            }

            // equal column
            for (var i = 1; i <= ProfileTable.RowCount; i++)
                ProfileTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            for (var i = 1; i <= ProfileTable.ColumnCount; i++)
                ProfileTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 1));
        }
    }

    private async void ProfileButton_Click([NotNull] object? sender, EventArgs? e)
    {
        if (sender == null)
            throw new InvalidOperationException();

        var button = (Button)sender;
        var profile = (Profile?)button.Tag;
        var index = ProfileTable.Controls.IndexOf(button);

        switch (ModifierKeys)
        {
            case Keys.Control:
                // Save Profile
                if (ServerComboBox.SelectedItem is not Server server)
                {
                    MessageBoxX.Show(i18N.Translate("Please select a server first"));
                    return;
                }

                if (ModeComboBox.SelectedItem is not Mode mode)
                {
                    MessageBoxX.Show(i18N.Translate("Please select a mode first"));
                    return;
                }

                var name = ProfileNameText.Text;

                Global.Settings.Profiles.RemoveAll(p => p.Index == index);
                profile = new Profile(server, mode, name, index);
                Global.Settings.Profiles.Add(profile);
                button.Tag = profile;
                button.Text = profile.ProfileName;

                ProfileNameText.Clear();
                Configuration.SaveAsync().Forget();
                return;
            case Keys.Shift:
                // Delete Profile
                if (profile == null)
                    return;

                Global.Settings.Profiles.Remove(profile);
                button.Tag = null;
                button.Text = i18N.Translate("None");
                Configuration.SaveAsync().Forget();
                return;
        }

        // Activate Profile

        if (profile == null)
        {
            MessageBoxX.Show(i18N.Translate("No saved profile here. Save a profile first by Ctrl+Click on the button"));
            return;
        }

        try
        {
            ProfileNameText.Text = profile.ProfileName;

            var server = ServerComboBox.Items.Cast<Server>().FirstOrDefault(s => s.Remark.Equals(profile.ServerRemark));
            if (server == null)
                throw new MessageException(i18N.Translate("Server not found."));

            if (profile.TemporaryMode != null)
            {
                if (!CompositeMode.TryRestoreTemporary(profile.TemporaryMode, Global.Modes, out var restored, out var missing) || restored == null)
                    throw new MessageException(i18N.Translate("Mode not found."));

                WarnMissingTemporarySubModes(missing, deferOnStartup: false);
                ServerComboBox.SelectedItem = server;
                ApplyTemporaryMode(restored, persistAsActive: true);
                Configuration.SaveAsync().Forget();
            }
            else
            {
                var mode = ModeComboBox.Items.Cast<Mode>().FirstOrDefault(m =>
                    m is not CompositeMode { IsTemporary: true } &&
                    m.Remark.Any(s => s.Value.Equals(profile.ModeRemark)));

                if (mode == null)
                    throw new MessageException(i18N.Translate("Mode not found."));

                ClearPersistedTemporaryMode();
                ServerComboBox.SelectedItem = server;
                ModeComboBox.SelectedItem = mode;
                Global.Settings.ModeComboBoxSelectedIndex = Math.Max(0, Global.Modes.IndexOf(mode));
            }
        }
        catch (MessageException exception)
        {
            MessageBoxX.Show(exception.Message, LogLevel.ERROR);
            return;
        }

        await StopAsync();
        ControlButton.PerformClick();
    }

    #endregion

    #region State

    private State _state = State.Waiting;

    /// <summary>
    ///     当前状态
    /// </summary>
    public State State
    {
        get => _state;
        private set
        {
            void StartDisableItems(bool enabled)
            {
                ServerComboBox.Enabled = ModeComboBox.Enabled = EditModePictureBox.Enabled =
                    EditServerPictureBox.Enabled = DeleteModePictureBox.Enabled = DeleteServerPictureBox.Enabled =
                    MultiModePictureBox.Enabled = enabled;

                // 启动需要禁用的控件
                _coreIdleEnabled = enabled;
                _nativeMenu.SetCoreIdleEnabled(this, enabled);
            }

            _state = value;

            DelayTestHelper.Enabled = IsWaiting(_state);

            StatusText();
            switch (value)
            {
                case State.Waiting:
                    ControlButton.Enabled = true;
                    ControlButton.Text = i18N.Translate("Start");

                    break;
                case State.Starting:
                    ControlButton.Enabled = false;
                    ControlButton.Text = "...";

                    ProfileGroupBox.Enabled = false;
                    StartDisableItems(false);
                    break;
                case State.Started:
                    ControlButton.Enabled = true;
                    ControlButton.Text = i18N.Translate("Stop");

                    ProfileGroupBox.Enabled = true;

                    break;
                case State.Stopping:
                    ControlButton.Enabled = false;
                    ControlButton.Text = "...";

                    ProfileGroupBox.Enabled = false;
                    BandwidthState(false);
                    ConnectivityStatusVisible(false);
                    break;
                case State.Stopped:
                    ControlButton.Enabled = true;
                    ControlButton.Text = i18N.Translate("Start");

                    LastUploadBandwidth = 0;
                    LastDownloadBandwidth = 0;
                    Bandwidth.Stop();

                    ProfileGroupBox.Enabled = true;
                    StartDisableItems(true);
                    break;
                case State.Terminating:
                    ControlButton.Enabled = false;
                    ControlButton.Text = "...";

                    ProfileGroupBox.Enabled = false;
                    StartDisableItems(false);
                    BandwidthState(false);
                    ConnectivityStatusVisible(false);
                    break;
            }
        }
    }

    public async Task StopAsync()
    {
        if (IsWaiting())
            return;

        await StopCoreAsync();
    }

    private async Task StopCoreAsync()
    {
        if (State != State.Terminating)
            State = State.Stopping;
        _discoveryNatCts?.Cancel();
        _httpConnectCts?.Cancel();
        await MainController.StopAsync();
        if (_isExiting)
        {
            Bandwidth.Stop();
            State = State.Terminating;
        }
        else
        {
            State = State.Stopped;
        }
    }

    private bool IsWaiting() => IsWaiting(_state);

    private static bool IsWaiting(State state)
    {
        return state is State.Waiting or State.Stopped;
    }

    /// <summary>
    ///     更新状态栏文本
    /// </summary>
    /// <param name="text"></param>
    public void StatusText(string? text = null)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => StatusText(text));
            return;
        }

        text ??= i18N.Translate(StateExtension.GetStatusString(State));
        if (_state == State.Started)
            text += StatusPortInfoText.Value;

        StatusLabel.Text = i18N.Translate("Status", ": ") + text;
    }

    public void BandwidthState(bool state)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => BandwidthState(state));
            return;
        }

        if (IsWaiting())
            return;

        UsedBandwidthLabel.Visible /*= UploadSpeedLabel.Visible*/ = DownloadSpeedLabel.Visible = state;
    }

    private void UpdateNatTypeStatusLabelText(string? text, string? country = null)
    {
        if (!string.IsNullOrEmpty(text))
        {
            if (country == null)
                NatTypeStatusLabel.Text = $"NAT{i18N.Translate(": ")}{text} ";
            else
                NatTypeStatusLabel.Text = $"NAT{i18N.Translate(": ")}{text} [{country}]";

            UpdateNatTypeLight(int.TryParse(text, out var natType) ? natType : -1);
        }
        else
        {
            NatTypeStatusLabel.Text = $@"NAT{i18N.Translate(": ", "Test failed")}";
        }

        NatTypeStatusLabel.Visible = true;
    }

    private void ConnectivityStatusVisible(bool visible)
    {
        if (!visible)
            HttpStatusLabel.Text = NatTypeStatusLabel.Text = "";

        HttpStatusLabel.Visible = NatTypeStatusLabel.Visible = NatTypeStatusLightLabel.Visible = visible;
    }

    /// <summary>
    ///     更新 NAT指示灯颜色
    /// </summary>
    /// <param name="natType">NAT Type. keep default(-1) to Hide Light</param>
    private void UpdateNatTypeLight(int natType = -1)
    {
        if (natType > 0 && natType < 5)
        {
            NatTypeStatusLightLabel.Visible = Flags.IsWindows10Upper;
            var c = natType switch
            {
                1 => Color.LimeGreen,
                2 => Color.Yellow,
                3 => Color.Red,
                4 => Color.Black,
                _ => throw new ArgumentOutOfRangeException(nameof(natType), natType, null)
            };

            NatTypeStatusLightLabel.ForeColor = c;
        }
        else
        {
            NatTypeStatusLightLabel.Visible = false;
        }
    }

    private async void TcpStatusLabel_Click(object sender, EventArgs e)
    {
        await HttpConnectAsync();
    }

    private async void NatTypeStatusLabel_Click(object sender, EventArgs e)
    {
        await DiscoveryNatTypeAsync();
    }

    private CancellationTokenSource? _discoveryNatCts;

    private async Task DiscoveryNatTypeAsync()
    {
        NatTypeStatusLabel.Enabled = false;
        UpdateNatTypeStatusLabelText(i18N.Translate("Testing NAT Type"));

        _discoveryNatCts = new CancellationTokenSource();

        try
        {
            var res = await MainController.DiscoveryNatTypeAsync(_discoveryNatCts.Token);
            if (_discoveryNatCts.IsCancellationRequested)
                return;

            if (!string.IsNullOrEmpty(res.PublicEnd))
            {
                var country = await Utils.Utils.GetCityCodeAsync(res.PublicEnd);

                UpdateNatTypeStatusLabelText(res.Result, country);
                if (int.TryParse(res.Result, out var natType))
                    UpdateNatTypeLight(natType);
                else
                    UpdateNatTypeLight();
            }
            else
            {
                UpdateNatTypeStatusLabelText(res.Result ?? "Error");
                NatTypeStatusLightLabel.Visible = false;
            }
        }
        finally
        {
            _discoveryNatCts.Dispose();
            _discoveryNatCts = null;
            NatTypeStatusLabel.Enabled = true;
        }
    }

    private CancellationTokenSource? _httpConnectCts;

    private async Task HttpConnectAsync()
    {
        HttpStatusLabel.Enabled = false;

        _httpConnectCts = new CancellationTokenSource();

        try
        {
            var res = await MainController.HttpConnectAsync(_httpConnectCts.Token);
            if (_httpConnectCts.IsCancellationRequested)
                return;

            if (res != null)
                HttpStatusLabel.Text = $"HTTP{i18N.Translate(": ")}{res}ms";
            else
                HttpStatusLabel.Text = $"HTTP{i18N.Translate(": ", "Timeout")}";

            HttpStatusLabel.Visible = true;
        }
        finally
        {
            _httpConnectCts.Dispose();
            _httpConnectCts = null;
            HttpStatusLabel.Enabled = true;
        }
    }

    #endregion

    #endregion

    #region Misc

    #region PowerEvent

    private bool _resumeFlag;

    private async void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend: //操作系统即将挂起
                if (!IsWaiting())
                {
                    _resumeFlag = true;
                    Log.Information("OS Suspend, Stop");
                    await StopAsync();
                }

                break;
            case PowerModes.Resume: //操作系统即将从挂起状态继续
                if (_resumeFlag)
                {
                    _resumeFlag = false;
                    Log.Information("OS Resume, Restart");
                    ControlButton.PerformClick();
                }

                break;
        }
    }

    #endregion

    private void Minimize()
    {
        // 使关闭时窗口向右下角缩小的效果
        WindowState = FormWindowState.Minimized;

        if (_isFirstCloseWindow)
        {
            // 显示提示语
            NotifyTip(i18N.Translate("SwiftRelay is now minimized to the notification bar, double click this icon to restore."));
            _isFirstCloseWindow = false;
        }

        Hide();
    }

    public async void Exit(bool forceExit = false, bool saveConfiguration = true)
    {
        if (_isExiting)
            return;

        if (!IsWaiting() && !Global.Settings.StopWhenExited && !forceExit)
        {
            MessageBoxX.Show(i18N.Translate("Please press Stop button first"));

            Utils.Utils.ActivateVisibleWindows();
            return;
        }

        _isExiting = true;
        var needsStop = !IsWaiting();
        Enabled = false;
        State = State.Terminating;

        try
        {
            if (saveConfiguration)
                await Configuration.SaveAsync();

            foreach (var file in new[] { Constants.TempConfig, Constants.TempRouteFile })
                if (File.Exists(file))
                    File.Delete(file);

            if (needsStop)
                await StopCoreAsync();
            else
                Bandwidth.Stop();
        }
        catch (Exception e)
        {
            Log.Error(e, "Unhandled error during Exit");
        }
        finally
        {
            NotifyIcon.Visible = false;
            Hide();
            Dispose();
            Program.SingleInstance?.Dispose();
            Log.CloseAndFlush();
            Environment.Exit(Environment.ExitCode);
        }
    }

    #region FormClosingButton

    private bool _isFirstCloseWindow = true;

    private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
    {
        if (_isExiting)
        {
            e.Cancel = true;
            return;
        }

        if (e.CloseReason == CloseReason.UserClosing && State != State.Terminating)
        {
            // 取消"关闭窗口"事件
            e.Cancel = true; // 取消关闭窗体 

            // 如果未勾选关闭窗口时退出，隐藏至右下角托盘图标
            if (!Global.Settings.ExitWhenClosed)
                Minimize();
            // 如果勾选了关闭时退出，自动点击退出按钮
            else
                Exit();
        }
    }

    #endregion

    #region Updater

    private async Task CheckUpdateAsync()
    {
        try
        {
            UpdateChecker.NewVersionFound += OnUpdateCheckerOnNewVersionFound;
            await UpdateChecker.CheckAsync(Global.Settings.CheckBetaUpdate);
            if (Flags.AlwaysShowNewVersionFound)
                OnUpdateCheckerOnNewVersionFound(null!, null!);
        }
        finally
        {
            UpdateChecker.NewVersionFound -= OnUpdateCheckerOnNewVersionFound;
        }

        void OnUpdateCheckerOnNewVersionFound(object? o, EventArgs? eventArgs)
        {
            NotifyTip($"{i18N.Translate(@"New version available", ": ")}{UpdateChecker.LatestVersionNumber}");
            _newVersionText = i18N.Translate("New version available");
            _newVersionEnabled = true;
            _newVersionVisible = true;
            RebuildNativeMenu();
        }
    }

    #endregion

    #region NetTraffic

    /// <summary>
    ///     上一次下载的流量
    /// </summary>
    public ulong LastDownloadBandwidth;

    /// <summary>
    ///     上一次上传的流量
    /// </summary>
    public ulong LastUploadBandwidth;

    public void OnBandwidthUpdated(ulong download)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => OnBandwidthUpdated(download));
            return;
        }

        try
        {
            UsedBandwidthLabel.Text = $"{i18N.Translate("Used", ": ")}{Bandwidth.Compute(download)}";
            //UploadSpeedLabel.Text = $"↑: {Utils.Bandwidth.Compute(upload - LastUploadBandwidth)}/s";
            DownloadSpeedLabel.Text = $"↑↓: {Bandwidth.Compute(download - LastDownloadBandwidth)}/s";

            //LastUploadBandwidth = upload;
            LastDownloadBandwidth = download;
            Refresh();
        }
        catch
        {
            // ignored
        }
    }

    #endregion

    #region NotifyIcon

    private void NotifyIcon_MouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
            NativeMenuHelper.ShowTrayContextMenu(this, Utils.Utils.ActivateVisibleWindows, () => Exit());
    }

    private void NotifyIcon_MouseDoubleClick(object? sender, MouseEventArgs? e)
    {
        Utils.Utils.ActivateVisibleWindows();
    }

    public void NotifyTip(string text, int timeout = 0, bool info = true)
    {
        // 会阻塞线程 timeout 秒(?)
        NotifyIcon.ShowBalloonTip(timeout, UpdateChecker.Name, text, info ? ToolTipIcon.Info : ToolTipIcon.Error);
    }

    #endregion

    #region ComboBox_DrawItem

    private readonly SolidBrush _greenBrush = new(Color.FromArgb(50, 255, 56));

    private void ComboBox_DrawItem(object sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox cbx)
            return;

        // 绘制背景颜色
        e.Graphics.FillRectangle(Brushes.White, e.Bounds);

        if (e.Index < 0)
            return;

        // 绘制 备注/名称 字符串
        TextRenderer.DrawText(e.Graphics,
            cbx.Items[e.Index].ToString(),
            cbx.Font,
            e.Bounds,
            Color.Black,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        switch (cbx.Items[e.Index])
        {
            case Server item:
            {
                var numberBoxWidth = cbx.Width / 10;
                var numberBoxX = numberBoxWidth * 9;
                var numberBoxWrap = numberBoxWidth / 30;

                // 计算延迟底色
                var numBoxBackBrush = item.Delay switch { > 200 => Brushes.Red, > 80 => Brushes.Yellow, >= 0 => _greenBrush, _ => Brushes.Gray };

                // 绘制延迟底色
                e.Graphics.FillRectangle(numBoxBackBrush, numberBoxX, e.Bounds.Y, numberBoxWidth, e.Bounds.Height);

                // 绘制延迟字符串
                TextRenderer.DrawText(e.Graphics,
                    item.Delay.ToString(),
                    cbx.Font,
                    new Rectangle(numberBoxX + numberBoxWrap, e.Bounds.Y, numberBoxWidth - numberBoxWrap, e.Bounds.Height),
                    Color.Black,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                break;
            }
            case Mode item:
            {
                /*
                // 绘制 模式Box 底色
                e.Graphics.FillRectangle(Brushes.Gray, _numberBoxX, e.Bounds.Y, _numberBoxWidth, e.Bounds.Height);

                // 绘制 模式行数 字符串
                TextRenderer.DrawText(e.Graphics,
                    item.Content.Count.ToString(),
                    cbx.Font,
                    new Point(_numberBoxX + _numberBoxWrap, e.Bounds.Y),
                    Color.Black,
                    TextFormatFlags.Left);
                    */

                break;
            }
        }
    }

    #endregion

    #endregion
}