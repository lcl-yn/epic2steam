namespace Epic2Steam;

/// <summary>
/// 导入前预览当前检测到的 Epic 游戏。
/// </summary>
internal sealed class GamePreviewForm : Form
{
    public GamePreviewForm(IReadOnlyList<EpicGame> games)
    {
        Text = "Epic 游戏预览";
        Width = 720;
        Height = 560;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = true;
        Font = new Font("Microsoft YaHei UI", 9F);
        BackColor = Color.FromArgb(244, 247, 252);
        Shown += (_, _) => BringPreviewToFront();

        var summary = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(12, 10, 12, 0),
            Text = $"共 {games.Count} 个游戏，已安装 {games.Count(game => game.Installed)} 个，未下载 {games.Count(game => !game.Installed)} 个"
        };

        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true
        };
        list.Columns.Add("游戏", 420);
        list.Columns.Add("状态", 120);
        list.Columns.Add("AppName", 140);

        foreach (var game in games.OrderBy(game => game.Title, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new ListViewItem(game.Title);
            item.SubItems.Add(game.Installed ? "已安装" : "未下载");
            item.SubItems.Add(game.AppName);
            if (!game.Installed)
            {
                item.ForeColor = Color.FromArgb(100, 116, 139);
            }

            list.Items.Add(item);
        }

        Controls.Add(list);
        Controls.Add(summary);
    }

    private void BringPreviewToFront()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        TopMost = true;
        Activate();
        BringToFront();
        Focus();
    }
}
