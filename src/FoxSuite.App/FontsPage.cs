using Avalonia.Controls;
using Avalonia.Media;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class FontsPage : WorkspacePage
{
    private sealed record FontItem(string Name, FontFamily Family);
    private readonly TextBox search = Ui.Field("按字体名称筛选");
    private readonly ListBox list = new() { MinHeight = 330 };
    private readonly TextBlock preview = new() { Text = "FoxSuite 字体预览 1234567890\n中文字体、数学 ∑ ∫ π、英文 Typography。", FontSize = 26, TextWrapping = TextWrapping.Wrap, MinHeight = 110 };
    private readonly TextBox files = new() { IsReadOnly = true, AcceptsReturn = true, MinHeight = 150, TextWrapping = TextWrapping.Wrap };
    private readonly List<FontItem> fonts = [];
    private string manifest = "";

    public FontsPage()
    {
        fonts.AddRange(FontManager.Current.SystemFonts.Select(x => new FontItem(x.Name, x)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase));
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: FontItem item }) preview.FontFamily = item.Family;
        };
        search.TextChanged += (_, _) => ApplyFilter();
        var catalog = new StackPanel { Spacing = 10, Children = { search, list, preview } };
        var system = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text("只读引用 Windows 已安装的全部字体文件，应用不提供删除入口；专有字体不复制进安装包。Avalonia 内嵌的 Inter 遵循其开源许可证。", 12, true),
                Ui.Actions(Ui.Button("刷新系统字体清单", Refresh, true), Ui.Button("导出只读清单 JSON", Export)), files
            }
        };
        InitializePage("系统字体", "完整系统字体目录 + 应用内嵌开源 Inter；字体目录为受保护的只读资源，不在软件内删除。", new TabControl
        {
            Items = { new TabItem { Header = "字体与预览", Content = Ui.Scroll(catalog) }, new TabItem { Header = "受保护字体清单", Content = Ui.Scroll(system) } }
        });
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = search.Text?.Trim() ?? "";
        list.Items.Clear();
        foreach (var item in fonts.Where(x => query.Length == 0 || x.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            list.Items.Add(new ListBoxItem { Content = new TextBlock { Text = item.Name, FontFamily = item.Family, FontSize = 16 }, Tag = item });
        if (list.Items.Count > 0) list.SelectedIndex = 0;
    }

    private async Task Refresh() => await Execute("正在读取系统字体目录…", async token =>
    {
        var assets = await RunBackground(_ => ProtectedFontCatalog.GetInstalled(), token);
        manifest = await RunBackground(_ => ProtectedFontCatalog.CreateManifest(), token);
        files.Text = $"共 {assets.Count} 个受保护字体文件；全部为只读引用。\n\n" + string.Join(Environment.NewLine, assets.Select(x => $"{x.FileName}\t{x.Length:N0} 字节\t{x.Source}"));
        return $"系统字体目录已刷新：{assets.Count} 个文件，{fonts.Count} 个可用字体族。";
    });

    private async Task Export()
    {
        if (manifest.Length == 0) manifest = ProtectedFontCatalog.CreateManifest();
        string? path = await PickSave("导出字体清单", "fox-font-catalog.json", "json");
        if (path is null) return;
        string content = manifest;
        await Execute("正在导出字体清单…", async token =>
        {
            await RunBackground(_ => { AtomicFiles.WriteAllText(path, content, false, false); return 0; }, token);
            return "字体清单已导出：" + path;
        });
    }
}
