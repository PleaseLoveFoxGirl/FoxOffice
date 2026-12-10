using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace FoxSuite.App;

public sealed class MainWindow : Window
{
    private sealed record Entry(string Id, string Title, string Caption, Func<Control> Factory);
    private readonly ContentControl content = new() { Margin = new Thickness(0) };
    private readonly List<Entry> entries;
    private readonly Dictionary<string, Control> pages = new();
    private readonly Dictionary<string, Button> buttons = new();
    private bool allowClose;
    private bool confirmingClose;

    public MainWindow()
    {
        Title = "FoxSuite · 安全办公工作台";
        Width = 1420; Height = 880; MinWidth = 1060; MinHeight = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Ui.Page;
        entries =
        [
            new("home", "工作台", "组件与边界", () => new DashboardPage(Navigate)),
            new("office", "文档与表格", "文档 · 表格 · 演示", () => new OfficePage()),
            new("pdf", "PDF 工作室", "合并 · 抽页 · 保护", () => new PdfPage()),
            new("containers", "加密容器", "FoxBlock · FoxVault", () => new ContainersPage()),
            new("veracryfox", "VeraCryFox", "Lifox 引擎 · 研究加密卷", () => new VeraCryFoxPage()),
            new("stream", "流式加解密", "FOXENC2 · 分块认证", () => new StreamCipherPage()),
            new("random", "随机与密钥", "硬件混合 · 编码 · 公私钥", () => new RandomPage()),
            new("fonts", "系统字体", "全量只读目录 · 预览", () => new FontsPage()),
            new("pqseal", "PQSeal", "混合后量子封装", () => new PqSealPage()),
            new("signatures", "签名与校验", "RSA · ECC · Ed25519 · 信任链", () => new SignaturePage()),
            new("inspector", "二进制 XYZ", "字节 · 文档层 · 来源与 AV", () => new InspectorPage()),
            new("ledger", "审计账本", "签名检查点 · 证明", () => new LedgerPage()),
            new("maintenance", "隐私与历史", "本地清理 · 快照", () => new MaintenancePage()),
            new("gate", "网络边界", "FoxGate 安全入口", () => new GatePage())
        ];
        Content = BuildShell();
        Navigate("home");
        Closing += async (_, e) =>
        {
            if (allowClose || !pages.TryGetValue("office", out Control? page) || page is not OfficePage office || !office.HasUnsavedChanges) return;
            e.Cancel = true;
            if (confirmingClose) return;
            confirmingClose = true;
            try
            {
                if (await office.ConfirmDiscardAsync()) { allowClose = true; Close(); }
            }
            finally { confirmingClose = false; }
        };
    }

    private Control BuildShell()
    {
        var navigation = new StackPanel { Spacing = 5, Margin = new Thickness(14, 8) };
        foreach (var entry in entries)
        {
            var text = new StackPanel { Spacing = 2 };
            text.Children.Add(new TextBlock { Text = entry.Title, FontSize = 14, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock { Text = entry.Caption, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A9B7C6")) });
            var button = new Button
            {
                Content = text, HorizontalContentAlignment = HorizontalAlignment.Left,
                HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 10),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = Brushes.White, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
            };
            button.SetValue(Avalonia.Automation.AutomationProperties.NameProperty, entry.Title);
            string id = entry.Id;
            button.Click += (_, _) => Navigate(id);
            buttons.Add(id, button);
            navigation.Children.Add(button);
        }
        var brand = new StackPanel { Margin = new Thickness(25, 24, 15, 20), Spacing = 4 };
        brand.Children.Add(new TextBlock { Text = "FOXSUITE", FontSize = 25, FontWeight = FontWeight.Bold, Foreground = Brushes.White, LetterSpacing = 2 });
        brand.Children.Add(new TextBlock { Text = "OFFICE  ×  BINARY SECURITY", FontSize = 10, Foreground = Ui.Accent, FontWeight = FontWeight.SemiBold });
        var sidebar = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Background = new SolidColorBrush(Color.Parse("#14212D")) };
        sidebar.Children.Add(brand);
        var scroll = new ScrollViewer { Content = navigation, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); sidebar.Children.Add(scroll);
        var footer = new StackPanel { Margin = new Thickness(24, 15), Spacing = 4 };
        footer.Children.Add(new TextBlock { Text = "0.6.0  /  LOCAL WORKSPACE", FontSize = 10, Foreground = Ui.Accent });
        footer.Children.Add(new TextBlock { Text = "默认不覆盖输出 · 不持久化密码", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#A9B7C6")), TextWrapping = TextWrapping.Wrap });
        Grid.SetRow(footer, 2); sidebar.Children.Add(footer);
        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("250,*") };
        root.Children.Add(sidebar);
        Grid.SetColumn(content, 1);
        root.Children.Add(content);
        return root;
    }

    private void Navigate(string id)
    {
        var entry = entries.First(x => x.Id == id);
        if (!pages.TryGetValue(id, out Control? page))
        {
            page = entry.Factory();
            pages.Add(id, page);
        }
        content.Content = page;
        foreach ((string key, Button button) in buttons)
            button.Background = key == id ? new SolidColorBrush(Color.Parse("#293B4B")) : Brushes.Transparent;
    }
}
