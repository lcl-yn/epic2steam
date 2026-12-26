using System.Runtime.InteropServices;

namespace Epic2Steam;

internal sealed class MainForm : Form
{
    private static readonly Color PageBack = Color.FromArgb(244, 247, 252);
    private static readonly Color CardBack = Color.White;
    private static readonly Color Accent = Color.FromArgb(37, 99, 235);
    private static readonly Color TextMain = Color.FromArgb(30, 41, 59);
    private static readonly Color TextMuted = Color.FromArgb(100, 116, 139);
    private static readonly Color Success = Color.FromArgb(22, 163, 74);
    private static readonly Color Warning = Color.FromArgb(234, 88, 12);
    private static readonly Color Danger = Color.FromArgb(220, 38, 38);

    private readonly TextBox _steamDir = CreateInput();
    private readonly TextBox _epicLauncher = CreateInput();
    private readonly TextBox _epicDataDir = CreateInput();
    private readonly ComboBox _steamUser = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Dock = DockStyle.Fill,
        IntegralHeight = false,
        Margin = new Padding(0, 6, 0, 6)
    };
    private readonly CheckBox _includeUninstalled = CreateOption("导入未下载的 Epic 游戏");
    private readonly CheckBox _downloadArtwork = CreateOption("使用 Epic 封面图");
    private readonly CheckBox _preferChineseTitles = CreateOption("有中文标题时优先使用中文");
    private readonly CheckBox _createEpicCollection = CreateOption("导入后放入 Steam 的 EPIC 分类");
    private readonly CheckBox _restartSteam = CreateOption("导入后重新打开 Steam");
    private readonly CheckBox _markUninstalledDim = CreateOption("Steam 打开后，未下载的 Epic 游戏显示为暗色");
    private readonly Label _installedValue = CreateStatLabel();
    private readonly Label _uninstalledValue = CreateStatLabel();
    private readonly Label _successValue = CreateStatLabel();
    private readonly Label _missingValue = CreateStatLabel();
    private readonly Button _detectButton = CreateSecondaryButton("重新检测路径");
    private readonly Button _previewButton = CreateSecondaryButton("预览游戏");
    private readonly Button _importButton = CreatePrimaryButton("一键导入到 Steam");
    private readonly Button _clearLogButton = CreateSecondaryButton("清空日志");
    private readonly CheckBox _autoScroll = new() { Text = "自动滚动", AutoSize = true, Checked = true, ForeColor = TextMain };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 16, Style = ProgressBarStyle.Continuous };
    private readonly Label _progressText = new() { AutoSize = true, ForeColor = TextMuted, Text = "尚未开始导入" };
    private readonly Label _resultText = new() { AutoSize = true, ForeColor = TextMuted, Text = "成功 0    失败 0    跳过 0" };
    private readonly RichTextBox _log = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Color.White,
        Font = new Font("Consolas", 9F),
        DetectUrls = false
    };

    private AppConfig _config = new();
    private bool _busy;
    private bool _loading;
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 3000 };

    public MainForm()
    {
        Text = "Epic 游戏导入 Steam";
        Width = 980;
        Height = 780;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(860, 680);
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = PageBack;
        ShowIcon = true;
        Icon = CreateGamepadIcon();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(16),
            BackColor = PageBack
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(BuildPathCard(), 0, 0);
        root.Controls.Add(BuildOptionCard(), 0, 1);
        root.Controls.Add(BuildActionRow(), 0, 2);
        root.Controls.Add(BuildProgressRow(), 0, 3);
        root.Controls.Add(BuildLogCard(), 0, 4);
        Controls.Add(root);

        _detectButton.Click += (_, _) => DetectAndFill(true);
        _previewButton.Click += (_, _) => PreviewGames();
        _importButton.Click += async (_, _) => await ImportAsync();
        _clearLogButton.Click += (_, _) => _log.Clear();
        _steamDir.Leave += (_, _) => RefreshUsers();
        _markUninstalledDim.CheckedChanged += (_, _) => ApplyMarkOption();
        _autoScroll.CheckedChanged += (_, _) => SaveUiConfig();
        _statusTimer.Tick += (_, _) => RefreshMarkStatus();

        Load += (_, _) =>
        {
            DetectAndFill(false);
            RefreshMarkStatus();
            _statusTimer.Start();
        };
        FormClosing += (_, _) => SaveUiConfig();
        FormClosed += (_, _) => _statusTimer.Stop();
    }

    private Control BuildPathCard()
    {
        var card = CreateCard();
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 5,
            Padding = new Padding(14, 10, 14, 12),
            BackColor = CardBack
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        for (var i = 0; i < 5; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, i == 0 ? 32 : 40));
        }

        var pathTitle = CreateSectionTitle("路径设置", "\uE713");
        layout.Controls.Add(pathTitle, 0, 0);
        layout.SetColumnSpan(pathTitle, 4);

        AddPathRow(layout, 1, "\uE7FC", "Steam 目录", _steamDir, BrowseFolder);
        AddPathRow(layout, 2, "\uE7FC", "Epic 启动器", _epicLauncher, BrowseFile);
        AddPathRow(layout, 3, "\uEDA2", "Epic 数据目录", _epicDataDir, BrowseFolder);

        layout.Controls.Add(CreateGlyph("\uE77B"), 0, 4);
        layout.Controls.Add(CreateFieldLabel("Steam 账号"), 1, 4);
        layout.Controls.Add(_steamUser, 2, 4);
        layout.SetColumnSpan(_steamUser, 2);

        card.Controls.Add(layout);
        card.Height = 230;
        return card;
    }

    private Control BuildOptionCard()
    {
        var card = CreateCard();
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(14, 10, 14, 10),
            BackColor = Color.FromArgb(239, 246, 255)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(CreateSectionTitle("选项设置", "\uE73E"), 0, 0);

        var row1 = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, BackColor = Color.Transparent };
        row1.Controls.Add(_includeUninstalled);
        row1.Controls.Add(_downloadArtwork);
        row1.Controls.Add(_preferChineseTitles);
        row1.Controls.Add(_createEpicCollection);

        var row2 = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, BackColor = Color.Transparent };
        row2.Controls.Add(_restartSteam);
        row2.Controls.Add(_markUninstalledDim);

        layout.Controls.Add(row1, 0, 1);
        layout.Controls.Add(row2, 0, 2);
        card.Controls.Add(layout);
        card.Height = 118;
        card.Margin = new Padding(0, 10, 0, 0);
        return card;
    }

    private Control BuildActionRow()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Height = 88,
            Margin = new Padding(0, 10, 0, 0),
            BackColor = PageBack
        };
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var stats = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = PageBack };
        stats.Controls.Add(new Label { Text = "标记状态：", AutoSize = true, Padding = new Padding(0, 8, 0, 0), ForeColor = TextMain });
        stats.Controls.Add(CreateStat("\uE73E", "已安装", _installedValue, Success));
        stats.Controls.Add(CreateStat("\uE711", "未安装", _uninstalledValue, TextMuted));
        stats.Controls.Add(CreateStat("\uE73E", "本次成功", _successValue, Success));
        stats.Controls.Add(CreateStat("\uE783", "未匹配", _missingValue, Danger));

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = PageBack
        };
        buttons.Controls.Add(_importButton);
        buttons.Controls.Add(_detectButton);
        buttons.Controls.Add(_previewButton);

        row.Controls.Add(stats, 0, 0);
        row.Controls.Add(buttons, 0, 1);
        return row;
    }

    private Control BuildProgressRow()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Height = 52,
            BackColor = PageBack
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.Controls.Add(_progressText, 0, 0);
        panel.Controls.Add(_resultText, 1, 0);
        panel.Controls.Add(_progress, 0, 1);
        panel.SetColumnSpan(_progress, 2);
        return panel;
    }

    private Control BuildLogCard()
    {
        var card = CreateCard();
        card.Margin = new Padding(0, 10, 0, 0);
        card.Dock = DockStyle.Fill;

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 40,
            ColumnCount = 3,
            Padding = new Padding(12, 6, 12, 0),
            BackColor = CardBack
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(CreateSectionTitle("运行日志", "\uE8A5"), 0, 0);
        header.Controls.Add(_clearLogButton, 1, 0);
        header.Controls.Add(_autoScroll, 2, 0);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 12), BackColor = CardBack };
        body.Controls.Add(_log);

        card.Controls.Add(body);
        card.Controls.Add(header);
        return card;
    }

    private void AddPathRow(TableLayoutPanel layout, int row, string glyph, string label, TextBox textBox, Action<TextBox> browse)
    {
        layout.Controls.Add(CreateGlyph(glyph), 0, row);
        layout.Controls.Add(CreateFieldLabel(label), 1, row);
        textBox.Margin = new Padding(0, 6, 8, 6);
        layout.Controls.Add(textBox, 2, row);
        var button = CreateSecondaryButton("浏览");
        button.Dock = DockStyle.Fill;
        button.Margin = new Padding(0, 6, 0, 6);
        button.Click += (_, _) => browse(textBox);
        layout.Controls.Add(button, 3, row);
    }

    private void DetectAndFill(bool overwrite)
    {
        _loading = true;
        try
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
            _autoScroll.Checked = _config.AutoScrollLog;
            RefreshUsers();
            AppendLog(overwrite ? "已重新检测路径。" : "已加载配置。", LogLevel.Info);
            RefreshMarkStatus();
        }
        finally
        {
            _loading = false;
        }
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

    private void PreviewGames()
    {
        try
        {
            var config = CollectConfig();
            AppendLog("正在读取 Epic 游戏列表...", LogLevel.Info);
            var games = EpicLibrary.LoadGames(config);
            AppendLog($"预览到 {games.Count} 个游戏。", LogLevel.Success);
            using var preview = new GamePreviewForm(games);
            preview.ShowInTaskbar = true;
            preview.ShowDialog(this);
            Activate();
        }
        catch (Exception ex)
        {
            AppendLog("预览失败: " + ex.Message, LogLevel.Error);
            MessageBox.Show(this, ex.Message, "预览失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ImportAsync()
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SetImportEnabled(false);
        try
        {
            var config = CollectConfig();
            AppendLog("开始导入...", LogLevel.Info);
            var result = await Task.Run(() => ImportService.RunAsync(
                config,
                msg => BeginInvoke(() => AppendLog(msg, Classify(msg))),
                CancellationToken.None,
                progress => BeginInvoke(() => UpdateProgress(progress))));

            _resultText.Text = $"成功 {result.SuccessCount}    失败 {result.FailedCount}    跳过 {result.SkippedCount}";
            AppendLog(
                $"完成：成功 {result.SuccessCount}，失败 {result.FailedCount}，跳过 {result.SkippedCount}，封面 {result.ArtworkCount}。",
                result.FailedCount > 0 ? LogLevel.Warning : LogLevel.Success);
            MessageBox.Show(
                this,
                $"成功 {result.SuccessCount} 个，失败 {result.FailedCount} 个，跳过 {result.SkippedCount} 个。",
                "导入完成",
                MessageBoxButtons.OK,
                result.FailedCount > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            AppendLog("失败: " + ex.Message, LogLevel.Error);
            MessageBox.Show(this, ex.Message, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
            SetImportEnabled(true);
        }
    }

    private void UpdateProgress(ImportProgress progress)
    {
        _progress.Maximum = Math.Max(progress.Total, 1);
        _progress.Value = Math.Min(Math.Max(progress.Current, 0), _progress.Maximum);
        _progressText.Text = $"{progress.Message}    {progress.Current}/{progress.Total}";
    }

    private void SetImportEnabled(bool enabled)
    {
        _importButton.Enabled = enabled;
        _previewButton.Enabled = enabled;
        _detectButton.Enabled = enabled;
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
        _config.AutoScrollLog = _autoScroll.Checked;
        return _config;
    }

    private void SaveUiConfig()
    {
        if (_loading)
        {
            return;
        }

        CollectConfig().Save();
    }

    private void ApplyMarkOption()
    {
        if (_busy || _loading)
        {
            return;
        }

        var config = CollectConfig();
        config.Save();
        SteamWatchService.ApplyEnabled(config.MarkUninstalledDim);
        AppendLog(config.MarkUninstalledDim
            ? "已开启：Steam 打开后，未下载的 Epic 游戏会显示为暗色。"
            : "已关闭未下载游戏的暗色标记。", config.MarkUninstalledDim ? LogLevel.Success : LogLevel.Warning);
        RefreshMarkStatus();
    }

    private void RefreshMarkStatus()
    {
        var status = SteamWatchService.ReadStatus();
        _installedValue.Text = ReadStat(status, "已安装");
        _uninstalledValue.Text = ReadStat(status, "未安装");
        _successValue.Text = ReadStat(status, "本次成功", "本次改动");
        _missingValue.Text = ReadStat(status, "未匹配");
    }

    private static string ReadStat(string status, params string[] keys)
    {
        foreach (var key in keys)
        {
            var token = key + " ";
            var index = status.IndexOf(token, StringComparison.Ordinal);
            if (index < 0)
            {
                continue;
            }

            var start = index + token.Length;
            var end = start;
            while (end < status.Length && char.IsDigit(status[end]))
            {
                end++;
            }

            if (end > start)
            {
                return status[start..end];
            }
        }

        return "0";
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

    private void AppendLog(string message, LogLevel level)
    {
        var color = level switch
        {
            LogLevel.Success => Success,
            LogLevel.Warning => Warning,
            LogLevel.Error => Danger,
            _ => TextMain
        };

        _log.SelectionStart = _log.TextLength;
        _log.SelectionLength = 0;
        _log.SelectionColor = color;
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        _log.SelectionColor = _log.ForeColor;
        if (_autoScroll.Checked)
        {
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }
    }

    private static LogLevel Classify(string message)
    {
        if (message.Contains("失败", StringComparison.Ordinal) || message.Contains("错误", StringComparison.Ordinal))
        {
            return LogLevel.Error;
        }

        if (message.Contains("警告", StringComparison.Ordinal) || message.Contains("跳过", StringComparison.Ordinal))
        {
            return LogLevel.Warning;
        }

        if (message.Contains("完成", StringComparison.Ordinal) || message.Contains("成功", StringComparison.Ordinal) || message.Contains("已写入", StringComparison.Ordinal))
        {
            return LogLevel.Success;
        }

        return LogLevel.Info;
    }

    private static Panel CreateCard()
    {
        return new Panel
        {
            Dock = DockStyle.Top,
            BackColor = CardBack,
            Padding = new Padding(1)
        };
    }

    private static Control CreateSectionTitle(string text, string glyph)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        panel.Controls.Add(new Label
        {
            Text = glyph,
            AutoSize = true,
            Font = new Font("Segoe MDL2 Assets", 12F),
            ForeColor = Accent,
            Padding = new Padding(0, 4, 6, 0)
        });
        panel.Controls.Add(new Label
        {
            Text = text,
            AutoSize = true,
            Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
            ForeColor = TextMain,
            Padding = new Padding(0, 4, 0, 0)
        });
        return panel;
    }

    private static Label CreateGlyph(string glyph)
    {
        return new Label
        {
            Text = glyph,
            Font = new Font("Segoe MDL2 Assets", 12F),
            ForeColor = Accent,
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Fill
        };
    }

    private static Label CreateFieldLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = TextMain
        };
    }

    private static TextBox CreateInput()
    {
        return new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle
        };
    }

    private static CheckBox CreateOption(string text)
    {
        return new CheckBox
        {
            Text = text,
            AutoSize = true,
            Checked = true,
            ForeColor = TextMain,
            Margin = new Padding(0, 4, 18, 4)
        };
    }

    private static Label CreateStatLabel()
    {
        return new Label
        {
            AutoSize = true,
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
            Padding = new Padding(0, 8, 12, 0)
        };
    }

    private static Control CreateStat(string glyph, string title, Label value, Color color)
    {
        value.ForeColor = color;
        value.Text = "0";
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 10, 0) };
        panel.Controls.Add(new Label
        {
            Text = glyph,
            AutoSize = true,
            Font = new Font("Segoe MDL2 Assets", 10F),
            ForeColor = color,
            Padding = new Padding(0, 8, 2, 0)
        });
        panel.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = TextMuted, Padding = new Padding(0, 8, 4, 0) });
        panel.Controls.Add(value);
        return panel;
    }

    private static Button CreateSecondaryButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = TextMain,
            Padding = new Padding(10, 0, 10, 0),
            Margin = new Padding(6, 4, 0, 4)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        return button;
    }

    private static Button CreatePrimaryButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Accent,
            ForeColor = Color.White,
            Padding = new Padding(14, 0, 14, 0),
            Margin = new Padding(8, 4, 0, 4)
        };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private static Icon CreateGamepadIcon()
    {
        var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Transparent);
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(Accent);
            graphics.FillEllipse(brush, 2, 8, 28, 16);
            graphics.FillEllipse(brush, 4, 12, 8, 12);
            graphics.FillEllipse(brush, 20, 12, 8, 12);
            using var white = new SolidBrush(Color.White);
            graphics.FillRectangle(white, 8, 14, 6, 2);
            graphics.FillRectangle(white, 10, 12, 2, 6);
            graphics.FillEllipse(white, 20, 14, 3, 3);
            graphics.FillEllipse(white, 24, 17, 3, 3);
        }

        var handle = bitmap.GetHicon();
        var icon = Icon.FromHandle(handle);
        var clone = (Icon)icon.Clone();
        DestroyIcon(handle);
        bitmap.Dispose();
        return clone;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    private enum LogLevel
    {
        Info,
        Success,
        Warning,
        Error
    }
}
