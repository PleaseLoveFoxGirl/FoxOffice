using System.Collections.ObjectModel;
using System.Data;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class OfficePage : WorkspacePage
{
    private sealed record LoadedDocument(string Path, object Model);
    private readonly TabControl tabs = new() { HorizontalAlignment = HorizontalAlignment.Stretch };

    public OfficePage()
    {
        var actions = Ui.Actions(
            Ui.Button("打开", Open),
            Ui.Button("新建文档", () => { AddEditor(new TextDocumentEditor(null, "")); return Task.CompletedTask; }),
            Ui.Button("新建表格", () => { AddEditor(new SheetDocumentEditor(null, BlankSheet())); return Task.CompletedTask; }),
            Ui.Button("新建演示", () => { AddEditor(new PresentationDocumentEditor(null, new PresentationDeck())); return Task.CompletedTask; }),
            Ui.Button("重算公式", Recalculate),
            Ui.Button("保存副本", Save),
            Ui.Button("关闭标签", CloseCurrent));
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        body.Children.Add(actions);
        Grid.SetRow(tabs, 1);
        tabs.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(tabs);
        InitializePage("文档与表格", "DOCX／DOTX 正文、DOC／DOT 经 LibreOffice 转换、XLSX／CSV 第一张工作表、PPTX／FODECK 标题与正文；支持全量系统字体。复杂样式、图表、宏与高保真排版不承诺保留。", body);
        AddEditor(new TextDocumentEditor(null, "欢迎使用 FoxSuite。\n\n这里编辑的是真实文档内容；使用“保存副本”写出 TXT 或 DOCX。"));
    }

    public bool HasUnsavedChanges => tabs.Items.OfType<TabItem>().Select(x => x.Tag).OfType<IDocumentEditor>().Any(x => x.IsDirty);

    private static List<List<string>> BlankSheet() => Enumerable.Range(0, 12)
        .Select(_ => Enumerable.Repeat("", 6).ToList()).ToList();

    private IDocumentEditor? Current => (tabs.SelectedItem as TabItem)?.Tag as IDocumentEditor;

    private async Task Open()
    {
        string? path = await PickFile("打开办公文档", "*.txt", "*.md", "*.json", "*.xml", "*.html", "*.csv", "*.doc", "*.dot", "*.docx", "*.dotx", "*.xlsx", "*.pptx", "*.fodeck");
        if (path is null) return;
        await Execute("正在读取文档…", async token =>
        {
            var loaded = await RunBackground(_ =>
            {
                token.ThrowIfCancellationRequested();
                if (new FileInfo(path).Length > 128 * 1024 * 1024) throw new InvalidDataException("GUI 单文件输入上限为 128 MiB。");
                string extension = Path.GetExtension(path).ToLowerInvariant();
                LoadedDocument result = extension switch
                {
                    ".doc" or ".dot" or ".docx" or ".dotx" => new(path, OpenXmlDocuments.ReadWord(path)),
                    ".xlsx" => new(path, OpenXmlDocuments.ReadSheet(path)),
                    ".csv" => new(path, Csv.Parse(AtomicFiles.ReadAllText(path, 64 * 1024 * 1024)).Select(x => x.ToList()).ToList()),
                    ".pptx" => new(path, OpenXmlDocuments.ReadPresentation(path)),
                    ".fodeck" => new(path, PresentationDeck.Load(AtomicFiles.ReadAllText(path, 16 * 1024 * 1024))),
                    _ => new(path, AtomicFiles.ReadAllText(path, 16 * 1024 * 1024))
                };
                token.ThrowIfCancellationRequested();
                return result;
            }, token);
            IDocumentEditor editor = loaded.Model switch
            {
                PresentationDeck deck => new PresentationDocumentEditor(loaded.Path, deck),
                List<List<string>> rows => new SheetDocumentEditor(loaded.Path, rows),
                string text => new TextDocumentEditor(loaded.Path, text),
                _ => throw new InvalidDataException("不支持的文档数据。")
            };
            AddEditor(editor);
            return "已打开：" + path;
        });
    }

    private void AddEditor(IDocumentEditor editor)
    {
        int duplicate = tabs.Items.OfType<TabItem>().Count(x => x.Tag is IDocumentEditor item && item.DisplayName == editor.DisplayName);
        var tab = new TabItem
        {
            Header = editor.DisplayName + (duplicate == 0 ? "" : $" ({duplicate + 1})"),
            Content = editor.View,
            Tag = editor
        };
        tabs.Items.Add(tab);
        tabs.SelectedItem = tab;
        if (tabs.Items.Count > 1 && tabs.Items[0] is TabItem { Tag: TextDocumentEditor { SourcePath: null, IsDirty: false } } welcome)
            tabs.Items.Remove(welcome);
    }

    private async Task Save()
    {
        if (Current is not { } editor) { Status.Text = "没有可保存的文档。"; return; }
        string extension = editor.DefaultExtension;
        string? output = await PickSave("保存新副本", editor.DisplayName + "." + extension, extension);
        if (output is null) return;
        Action<string> save = editor.PrepareSave();
        await Execute("正在写出新副本…", async token =>
        {
            await RunBackground(_ => { token.ThrowIfCancellationRequested(); save(output); return 0; }, token);
            editor.IsDirty = false;
            return "已保存：" + output + "（源文件未修改）";
        });
    }

    private async Task Recalculate()
    {
        if (Current is not SheetDocumentEditor sheet) { Status.Text = "当前标签不是工作表。"; return; }
        var formulas = sheet.CaptureFormulas();
        await Execute("正在重算公式…", async token =>
        {
            var calculated = await RunBackground(_ => FormulaEngine.Recalculate(formulas), token);
            sheet.ApplyCalculated(calculated, formulas);
            return "公式已重算；公式原文仍用于保存。";
        });
    }

    private async Task CloseCurrent()
    {
        if (tabs.SelectedItem is not TabItem tab) return;
        if (tab.Tag is IDocumentEditor { IsDirty: true } &&
            !await ConfirmDialog.Show((Window)TopLevel.GetTopLevel(this)!, "此标签有未保存修改，确定关闭吗？")) return;
        tabs.Items.Remove(tab);
    }

    public async Task<bool> ConfirmDiscardAsync() => !HasUnsavedChanges ||
        await ConfirmDialog.Show((Window)TopLevel.GetTopLevel(this)!, "办公工作台有未保存修改，确定退出吗？");
}

public interface IDocumentEditor
{
    string? SourcePath { get; }
    string DisplayName { get; }
    string DefaultExtension { get; }
    Control View { get; }
    bool IsDirty { get; set; }
    Action<string> PrepareSave();
}

public sealed class TextDocumentEditor : IDocumentEditor
{
    private readonly TextBox editor;
    private readonly ComboBox fontSelector = new() { MinWidth = 240 };
    public TextDocumentEditor(string? path, string text)
    {
        SourcePath = path;
        DisplayName = path is null ? "未命名文档" : Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path)?.ToLowerInvariant() ?? "";
        DefaultExtension = extension is ".doc" or ".dot" or ".docx" or ".dotx" ? extension[1..] : "txt";
        editor = new TextBox
        {
            Text = text, AcceptsReturn = true, AcceptsTab = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            FontFamily = new Avalonia.Media.FontFamily("Inter, Noto Sans CJK SC, sans-serif"), FontSize = 14,
            MinHeight = 450, VerticalContentAlignment = VerticalAlignment.Top
        };
        foreach (string name in FontManager.Current.SystemFonts.Select(x => x.Name).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) fontSelector.Items.Add(name);
        fontSelector.SelectedItem = fontSelector.Items.OfType<string>().FirstOrDefault(x => x.Equals("Inter", StringComparison.OrdinalIgnoreCase));
        fontSelector.SelectionChanged += (_, _) =>
        {
            if (fontSelector.SelectedItem is string name) { editor.FontFamily = new FontFamily(name); IsDirty = true; }
        };
        editor.TextChanged += (_, _) => IsDirty = true;
        View = new StackPanel { Spacing = 8, Children = { Ui.Fields(fontSelector), new ScrollViewer { Content = editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } } };
        IsDirty = false;
    }
    public string? SourcePath { get; }
    public string DisplayName { get; }
    public string DefaultExtension { get; }
    public Control View { get; }
    public bool IsDirty { get; set; }
    public Action<string> PrepareSave()
    {
        string text = editor.Text ?? "";
        string? font = fontSelector.SelectedItem as string;
        return output =>
        {
            if (Path.GetExtension(output).ToLowerInvariant() is ".doc" or ".dot" or ".docx" or ".dotx") OpenXmlDocuments.WriteWord(output, text, false, font);
            else AtomicFiles.WriteAllText(output, text, false, false);
        };
    }
}

public sealed class SheetDocumentEditor : IDocumentEditor
{
    private readonly DataTable display = new();
    private readonly DataGrid grid = new() { AutoGenerateColumns = true, IsReadOnly = false, MinHeight = 480, CanUserResizeColumns = true };
    private List<List<string>> formulas;
    private bool updating;

    public SheetDocumentEditor(string? path, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        SourcePath = path;
        DisplayName = path is null ? "未命名表格" : Path.GetFileNameWithoutExtension(path);
        DefaultExtension = string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase) ? "xlsx" : "csv";
        int width = rows.Count == 0 ? 0 : rows.Max(x => x.Count);
        if (width > 16384 || rows.Count > 1048576 || (long)rows.Count * Math.Max(1, width) > 2_000_000)
            throw new InvalidDataException("工作表超过两百万单元格安全上限。");
        formulas = rows.Select(row => Enumerable.Range(0, width).Select(i => i < row.Count ? row[i] ?? "" : "").ToList()).ToList();
        for (int i = 0; i < width; i++) display.Columns.Add(ColumnName(i), typeof(string));
        for (int r = 0; r < rows.Count; r++) display.Rows.Add(display.NewRow());
        grid.ItemsSource = display.DefaultView;
        grid.PreparingCellForEdit += (_, e) =>
        {
            if (e.Row.DataContext is DataRowView row && e.EditingElement is TextBox box)
            {
                int r = display.Rows.IndexOf(row.Row), c = e.Column.DisplayIndex;
                if (r >= 0 && c >= 0 && formulas[r][c].StartsWith("=", StringComparison.Ordinal)) box.Text = formulas[r][c];
            }
        };
        grid.CellEditEnded += CellEdited;
        var add = Ui.Button("添加行", () => { AddRow(); return Task.CompletedTask; });
        var note = Ui.Text("直接输入 =公式；“重算公式”只改变显示结果，不把公式原文改写为常量。", 12, true);
        var layout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            Children = { note, new StackPanel { Margin = new Thickness(0, 8), Children = { add } }, CreateScrollGrid() }
        };
        Grid.SetRow(layout.Children[1], 1);
        Grid.SetRow(layout.Children[2], 2);
        View = layout;
        Recalculate();
        IsDirty = false;
    }

    private Control CreateScrollGrid() => new ScrollViewer
    {
        Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };

    public string? SourcePath { get; }
    public string DisplayName { get; }
    public string DefaultExtension { get; }
    public Control View { get; }
    public bool IsDirty { get; set; }

    private void AddRow()
    {
        formulas.Add(Enumerable.Repeat("", display.Columns.Count).ToList());
        display.Rows.Add(display.NewRow());
        IsDirty = true;
        Recalculate();
    }

    private void CellEdited(object? sender, DataGridCellEditEndedEventArgs e)
    {
        if (updating || e.Row.DataContext is not DataRowView row) return;
        if (e.EditAction != DataGridEditAction.Commit) { Recalculate(); return; }
        int r = display.Rows.IndexOf(row.Row), c = e.Column.DisplayIndex;
        if (r < 0 || c < 0) return;
        formulas[r][c] = row.Row[c] as string ?? "";
        IsDirty = true;
        Recalculate();
    }

    public List<List<string>> CaptureFormulas() => formulas.Select(row => row.ToList()).ToList();

    public void ApplyCalculated(IReadOnlyList<IReadOnlyList<string>> calculated, IReadOnlyList<IReadOnlyList<string>>? expectedFormulas = null)
    {
        if (expectedFormulas is not null)
        {
            var current = CaptureFormulas();
            if (current.Count != expectedFormulas.Count || current.Zip(expectedFormulas).Any(pair => !pair.First.SequenceEqual(pair.Second)))
                throw new InvalidOperationException("重算期间工作表已修改；未应用过期结果，请重新计算。");
        }
        if (calculated.Count != display.Rows.Count) throw new ArgumentException("计算结果行数已变化，请重新打开文档。");
        updating = true;
        try
        {
            for (int r = 0; r < calculated.Count; r++)
            {
                if (calculated[r].Count != display.Columns.Count) throw new ArgumentException("计算结果列数已变化，请重新打开文档。");
                for (int c = 0; c < calculated[r].Count; c++) display.Rows[r][c] = calculated[r][c];
            }
        }
        finally { updating = false; }
    }

    public void Recalculate() => ApplyCalculated(FormulaEngine.Recalculate(CaptureFormulas()));

    public Action<string> PrepareSave()
    {
        // Capture all control state on the UI thread; the writer itself is UI-independent.
        for (int r = 0; r < formulas.Count; r++)
            for (int c = 0; c < formulas[r].Count; c++)
                if (!formulas[r][c].StartsWith("=", StringComparison.Ordinal)) formulas[r][c] = display.Rows[r][c] as string ?? "";
        var snapshot = formulas.Select(row => row.ToList()).ToList();
        return output =>
        {
            if (Path.GetExtension(output).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)) OpenXmlDocuments.WriteSheet(output, snapshot, false);
            else AtomicFiles.WriteAllText(output, Csv.Serialize(snapshot), false, false);
        };
    }

    private static string ColumnName(int index)
    {
        string value = "";
        for (int n = index + 1; n > 0; n = (n - 1) / 26) value = (char)('A' + (n - 1) % 26) + value;
        return value;
    }
}

public sealed class PresentationDocumentEditor : IDocumentEditor
{
    private readonly PresentationDeck deck;
    private readonly ObservableCollection<string> titles;
    private readonly ListBox list = new() { MinWidth = 230 };
    private readonly TextBox title = Ui.Field("幻灯片标题");
    private readonly TextBox body = new() { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 320, Watermark = "正文" };
    private readonly ComboBox fontSelector = new() { MinWidth = 240 };
    private int selected = -1;
    private bool updating;

    public PresentationDocumentEditor(string? path, PresentationDeck deck)
    {
        SourcePath = path; this.deck = deck;
        DisplayName = path is null ? "未命名演示" : Path.GetFileNameWithoutExtension(path);
        DefaultExtension = string.Equals(Path.GetExtension(path), ".pptx", StringComparison.OrdinalIgnoreCase) ? "pptx" : "fodeck";
        titles = new(deck.Slides.Select((x, i) => $"{i + 1}. {x.Title}"));
        list.ItemsSource = titles;
        list.SelectionChanged += (_, _) => Select(list.SelectedIndex);
        title.TextChanged += (_, _) => Edit();
        body.TextChanged += (_, _) => Edit();
        foreach (string name in FontManager.Current.SystemFonts.Select(x => x.Name).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase)) fontSelector.Items.Add(name);
        fontSelector.SelectedItem = fontSelector.Items.OfType<string>().FirstOrDefault(x => x.Equals("Inter", StringComparison.OrdinalIgnoreCase));
        fontSelector.SelectionChanged += (_, _) => { if (!updating) IsDirty = true; };
        var edit = new StackPanel { Spacing = 10, Children = { Ui.Fields(fontSelector), title, body } };
        var slides = new StackPanel
        {
            Spacing = 8,
            Children = { list, Ui.Actions(Ui.Button("添加页", () => { Add(); return Task.CompletedTask; }), Ui.Button("删除页", () => { Remove(); return Task.CompletedTask; })) }
        };
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("260,*"), Children = { slides, edit } };
        Grid.SetColumn(layout.Children[1], 1);
        View = layout;
        list.SelectedIndex = 0;
        IsDirty = false;
    }

    public string? SourcePath { get; }
    public string DisplayName { get; }
    public string DefaultExtension { get; }
    public Control View { get; }
    public bool IsDirty { get; set; }

    private void Select(int index)
    {
        selected = index;
        updating = true;
        try { title.Text = index >= 0 ? deck.Slides[index].Title : ""; body.Text = index >= 0 ? deck.Slides[index].Body : ""; }
        finally { updating = false; }
    }

    private void Edit()
    {
        if (updating || selected < 0) return;
        deck.Slides[selected].Title = title.Text ?? "";
        deck.Slides[selected].Body = body.Text ?? "";
        titles[selected] = $"{selected + 1}. {title.Text}";
        IsDirty = true;
    }

    private void Add()
    {
        if (deck.Slides.Count >= 4096) return;
        deck.Slides.Add(new Slide { Title = "新幻灯片" });
        titles.Add($"{titles.Count + 1}. 新幻灯片");
        list.SelectedIndex = titles.Count - 1;
        IsDirty = true;
    }

    private void Remove()
    {
        if (selected < 0 || deck.Slides.Count == 1) return;
        deck.Slides.RemoveAt(selected); titles.RemoveAt(selected);
        list.SelectedIndex = Math.Min(selected, titles.Count - 1);
        IsDirty = true;
    }

    public Action<string> PrepareSave()
    {
        string serialized = deck.Serialize();
        string? font = fontSelector.SelectedItem as string;
        return output =>
        {
            if (Path.GetExtension(output).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) OpenXmlDocuments.WritePresentation(output, PresentationDeck.Load(serialized), false, font);
            else AtomicFiles.WriteAllText(output, serialized, false, false);
        };
    }
}

public static class ConfirmDialog
{
    public static async Task<bool> Show(Window owner, string message)
    {
        var window = new Window
        {
            Title = "FoxSuite 确认", Width = 430, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var yes = new Button { Content = "放弃修改", Classes = { "action" } };
        var no = new Button { Content = "继续编辑", Classes = { "secondary" } };
        yes.Click += (_, _) => window.Close(true);
        no.Click += (_, _) => window.Close(false);
        window.Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 20,
            Children = { Ui.Text(message, 14), Ui.Actions(yes, no) }
        };
        return await window.ShowDialog<bool>(owner);
    }
}
