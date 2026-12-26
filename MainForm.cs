namespace Epic2Steam;

internal sealed class MainForm : Form
{
    private readonly TextBox _steamDir = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _epicLauncher = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly TextBox _epicDataDir = new() { Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly ComboBox _steamUser = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly CheckBox _includeUninstalled = new() { Text = "导入未下载的 Epic 游戏", AutoSize = true, Checked = true };
    private readonly CheckBox _downloadArtwork = new() { Text = "使用 Epic 封面图", AutoSize = true, Checked = true };
    private readonly CheckBox _preferChineseTitles = new() { Text = "有中文标题时优先使用中文", AutoSize = true, Checked = true };
    private readonly CheckBox _createEpicCollection = new() { Text = "导入后放入 Steam 的 EPIC 分类", AutoSize = true, Checked = true };
    private readonly CheckBox _restartSteam = new() { Text = "导入后重新打开 Steam", AutoSize = true, Checked = true };
    private readonly CheckBox _markUninstalledDim = new() { Text = "Steam 打开后，未下载的 Epic 游戏显示为暗色", AutoSize = true, Checked = true };
    private readonly Label _markStatus = new() { AutoSize = true, Text = "标记状态：尚未检查" };
    private readonly Button _detectButton = new() { Text = "重新检测路径", AutoSize = true };
    private readonly Button _importButton = new() { Text = "一键导入到 Steam", AutoSize = true, Height = 36 };
    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom
    };

    private AppConfig _config = new();
    private bool _busy;
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 3000 };

    public MainForm()
    {
        Text = "Epic 游戏导入 Steam";
        Width = 820;
        Height = 620;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(720, 520);
        Font = new Font("Microsoft YaHei UI", 9F);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 9,
            Padding = new Padding(12)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        for (var i = 0; i < 8; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        AddPathRow(layout, 0, "Steam 目录", _steamDir, BrowseFolder);
        AddPathRow(layout, 1, "Epic 启动器", _epicLauncher, BrowseFile);
        AddPathRow(layout, 2, "Epic 数据目录", _epicDataDir, BrowseFolder);

        layout.Controls.Add(new Label { Text = "Steam 账号", AutoSize = true, Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
        layout.Controls.Add(_steamUser, 1, 3);
        layout.SetColumnSpan(_steamUser, 2);

        var options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        options.Controls.Add(_includeUninstalled);
        options.Controls.Add(_downloadArtwork);
        options.Controls.Add(_preferChineseTitles);
        options.Controls.Add(_createEpicCollection);
        options.Controls.Add(_restartSteam);
        options.Controls.Add(_markUninstalledDim);
        layout.Controls.Add(options, 0, 4);
        layout.SetColumnSpan(options, 3);

        layout.Controls.Add(_markStatus, 0, 5);
        layout.SetColumnSpan(_markStatus, 3);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(_detectButton);
        buttons.Controls.Add(_importButton);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 3);

        layout.Controls.Add(new Label { Text = "运行日志", AutoSize = true }, 0, 7);
        layout.Controls.Add(_log, 0, 8);
        layout.SetColumnSpan(_log, 3);

        Controls.Add(layout);

        _detectButton.Click += (_, _) => DetectAndFill(true);
        _importButton.Click += async (_, _) => await ImportAsync();
        _steamDir.Leave += (_, _) => RefreshUsers();
        _markUninstalledDim.CheckedChanged += (_, _) => ApplyMarkOption();
        _statusTimer.Tick += (_, _) => RefreshMarkStatus();

        Load += (_, _) =>
        {
            DetectAndFill(false);
            RefreshMarkStatus();
            _statusTimer.Start();
        };
        FormClosed += (_, _) => _statusTimer.Stop();
    }

    private void AddPathRow(TableLayoutPanel layout, int row, string label, TextBox textBox, Action<TextBox> browse)
    {
        layout.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        textBox.Dock = DockStyle.Fill;
        layout.Controls.Add(textBox, 1, row);
        var button = new Button { Text = "浏览", Dock = DockStyle.Fill };
        button.Click += (_, _) => browse(textBox);
        layout.Controls.Add(button, 2, row);
    }

    private void DetectAndFill(bool overwrite)
    {
        _config = overwrite ? new AppConfig() : AppConfig.LoadOrDetect();
        if (overwrite)
        {
            _config.FillMissingFromDetection();
        }

        _steamDir.Text = _config.SteamDir;
        _epicLauncher.Text = _config.EpicLauncher;
        _epicDataDir.Text = _config.EpicDataDir;
        _includeUninstalled.Checked = _config.IncludeUninstalled;
        _downloadArtwork.Checked = _config.DownloadArtwork;
        _preferChineseTitles.Checked = _config.PreferChineseTitles;
        _createEpicCollection.Checked = _config.CreateEpicCollection;
        _restartSteam.Checked = _config.RestartSteam;
        _markUninstalledDim.Checked = _config.MarkUninstalledDim;
        RefreshUsers();
        AppendLog(overwrite ? "已重新检测路径。" : "已加载配置。");
        RefreshMarkStatus();
    }

    private void RefreshUsers()
    {
        var selected = _steamUser.SelectedItem as string ?? _config.SteamUserId;
        _steamUser.Items.Clear();
        foreach (var userId in PathDetector.FindSteamUserIds(_steamDir.Text.Trim()))
        {
            _steamUser.Items.Add(userId);
        }

        if (!string.IsNullOrWhiteSpace(selected) && _steamUser.Items.Contains(selected))
        {
            _steamUser.SelectedItem = selected;
        }
        else if (_steamUser.Items.Count > 0)
        {
            _steamUser.SelectedIndex = 0;
        }
    }

    private async Task ImportAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _importButton.Enabled = false;
        try
        {
            var config = CollectConfig();
            AppendLog("开始导入...");
            var result = await Task.Run(() => ImportService.RunAsync(config, msg => BeginInvoke(() => AppendLog(msg)), CancellationToken.None));
            AppendLog($"完成：导入 {result.GameCount} 个游戏，其中已安装 {result.InstalledCount} 个，封面 {result.ArtworkCount} 个。");
            MessageBox.Show(this, $"已导入 {result.GameCount} 个 Epic 游戏到 Steam。", "导入完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppendLog("失败: " + ex.Message);
            MessageBox.Show(this, ex.Message, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
            _importButton.Enabled = true;
        }
    }

    private AppConfig CollectConfig()
    {
        _config.SteamDir = _steamDir.Text.Trim();
        _config.EpicLauncher = _epicLauncher.Text.Trim();
        _config.EpicDataDir = _epicDataDir.Text.Trim();
        _config.SteamUserId = _steamUser.SelectedItem as string ?? "";
        _config.IncludeUninstalled = _includeUninstalled.Checked;
        _config.DownloadArtwork = _downloadArtwork.Checked;
        _config.PreferChineseTitles = _preferChineseTitles.Checked;
        _config.CreateEpicCollection = _createEpicCollection.Checked;
        _config.RestartSteam = _restartSteam.Checked;
        _config.MarkUninstalledDim = _markUninstalledDim.Checked;
        return _config;
    }

    private void ApplyMarkOption()
    {
        if (_busy)
        {
            return;
        }

        var config = CollectConfig();
        config.Save();
        SteamWatchService.ApplyEnabled(config.MarkUninstalledDim);
        AppendLog(config.MarkUninstalledDim
            ? "已开启：Steam 打开后，未下载的 Epic 游戏会显示为暗色。"
            : "已关闭未下载游戏的暗色标记。");
        RefreshMarkStatus();
    }

    private void RefreshMarkStatus()
    {
        var status = SteamWatchService.ReadStatus();
        _markStatus.Text = string.IsNullOrWhiteSpace(status)
            ? "标记状态：尚未检查"
            : "标记状态：" + status;
    }

    private void BrowseFolder(TextBox target)
    {
        using var dialog = new FolderBrowserDialog { SelectedPath = target.Text };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            target.Text = dialog.SelectedPath;
            if (target == _steamDir)
            {
                RefreshUsers();
            }
        }
    }

    private void BrowseFile(TextBox target)
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "程序 (*.exe)|*.exe|所有文件 (*.*)|*.*",
            FileName = target.Text
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            target.Text = dialog.FileName;
        }
    }

    private void AppendLog(string message)
    {
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }
}
