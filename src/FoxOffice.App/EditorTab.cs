using System.Data;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FoxOffice.Core;

namespace FoxOffice.App;

public enum EditorKind { Text, Spreadsheet, Presentation }
public sealed class EditorTab : UserControl
{
    private TextBox? text; private DataGrid? grid; private DataTable? table;
    private PresentationDeck? deck; private ListBox? slides; private TextBox? slideTitle, slideBody; private int previousSlide = -1;
    private bool loading;
    public EditorKind Kind { get; }
    public string? FilePath { get; private set; }
    public bool IsDirty { get; private set; }
    public string RecoveryId { get; } = Guid.NewGuid().ToString("N");
    public string Title => (FilePath is null ? Kind switch { EditorKind.Text => "未命名文档", EditorKind.Spreadsheet => "未命名表格", _ => "未命名演示" } : Path.GetFileName(FilePath)) + (IsDirty ? " *" : "");
    public event EventHandler? Changed;

    private EditorTab(EditorKind kind) { Kind = kind; }
    public static EditorTab New(EditorKind kind) { var tab = new EditorTab(kind); tab.loading = true; tab.Build(); tab.loading = false; return tab; }
    public static EditorTab FromContent(EditorKind kind, string content) { var tab = new EditorTab(kind); tab.loading = true; tab.Build(content); tab.loading = false; return tab; }
    public static EditorTab Open(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        var tab = new EditorTab(ext is ".csv" or ".xlsx" ? EditorKind.Spreadsheet : ext == ".fodeck" ? EditorKind.Presentation : EditorKind.Text) { FilePath = Path.GetFullPath(path) };
        List<List<string>>? sheetRows = ext == ".xlsx" ? OpenXmlDocuments.ReadSheet(path) : null;
        string content = ext switch { ".docx" => OpenXmlDocuments.ReadWord(path), ".xlsx" => "", _ => AtomicFiles.ReadAllText(path) };
        tab.loading = true; tab.Build(content, sheetRows); tab.loading = false; return tab;
    }
    private void Build(string? content = null, List<List<string>>? sheetRows = null)
    {
        if (Kind == EditorKind.Text) BuildText(content ?? "");
        else if (Kind == EditorKind.Spreadsheet) BuildSheet(content, sheetRows);
        else BuildPresentation(content);
    }
    private void BuildText(string value)
    {
        text = new TextBox { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 16, Padding = new Thickness(12), Text = value };
        text.TextChanged += (_, _) => Dirty(); Content = text;
    }
    private void BuildSheet(string? csv, List<List<string>>? sheetRows = null)
    {
        table = new DataTable("Sheet");
        if (csv is null && sheetRows is null)
        {
            for (int i = 0; i < 6; i++) table.Columns.Add(((char)('A' + i)).ToString());
            for (int i = 0; i < 12; i++) table.Rows.Add(table.NewRow());
        }
        else
        {
            var rows = sheetRows ?? Csv.Parse(csv!); if (rows.Count == 0) rows.Add([""]);
            int count = rows.Max(r => r.Count); if (count == 0) { rows[0].Add(""); count = 1; } for (int i = 0; i < count; i++) { string name = MakeColumnName(rows[0][i], i), original = name; int suffix = 2; while (table.Columns.Contains(name)) name = original + "_" + suffix++; table.Columns.Add(name); }
            for (int r = 1; r < rows.Count; r++) { var values = table.NewRow(); for (int c = 0; c < count; c++) values[c] = c < rows[r].Count ? rows[r][c] : ""; table.Rows.Add(values); }
        }
        grid = new DataGrid { ItemsSource = table.DefaultView, AutoGenerateColumns = true, CanUserAddRows = true, CanUserDeleteRows = true, EnableRowVirtualization = true, EnableColumnVirtualization = true, HeadersVisibility = DataGridHeadersVisibility.All, GridLinesVisibility = DataGridGridLinesVisibility.All };
        table.ColumnChanged += (_, _) => Dirty(); table.RowChanged += (_, _) => Dirty(); table.RowDeleted += (_, _) => Dirty(); Content = grid;
    }
    private static string MakeColumnName(string value, int index) => string.IsNullOrWhiteSpace(value) ? ((char)('A' + index % 26)).ToString() + (index >= 26 ? index / 26 : "") : value.Trim();
    private void BuildPresentation(string? json)
    {
        deck = json is null ? new PresentationDeck() : PresentationDeck.Load(json);
        var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) }); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); root.ColumnDefinitions.Add(new ColumnDefinition());
        slides = new ListBox { Margin = new Thickness(8) }; foreach (var slide in deck.Slides) slides.Items.Add(slide.Title);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; var add = new Button { Content = "新增", Margin = new Thickness(4) }; var remove = new Button { Content = "删除", Margin = new Thickness(4) };
        add.Click += (_, _) => { StoreSlide(); var slide = new Slide { Title = $"幻灯片 {deck.Slides.Count + 1}" }; deck.Slides.Add(slide); slides.Items.Add(slide.Title); slides.SelectedIndex = deck.Slides.Count - 1; Dirty(); };
        remove.Click += (_, _) => { if (deck.Slides.Count <= 1 || slides.SelectedIndex < 0) return; int n = slides.SelectedIndex; StoreSlide(); previousSlide = -1; deck.Slides.RemoveAt(n); slides.Items.RemoveAt(n); slides.SelectedIndex = Math.Min(n, deck.Slides.Count - 1); Dirty(); };
        buttons.Children.Add(add); buttons.Children.Add(remove); var left = new DockPanel(); DockPanel.SetDock(buttons, Dock.Bottom); left.Children.Add(buttons); left.Children.Add(slides); root.Children.Add(left);
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Stretch }; Grid.SetColumn(splitter, 1); root.Children.Add(splitter);
        slideTitle = new TextBox { FontSize = 28, FontWeight = FontWeights.Bold, Margin = new Thickness(12), Height = 58 }; slideBody = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 18, Margin = new Thickness(12), Padding = new Thickness(8) };
        var right = new Grid(); right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition()); Grid.SetRow(slideBody, 1); right.Children.Add(slideTitle); right.Children.Add(slideBody); Grid.SetColumn(right, 2); root.Children.Add(right);
        slides.SelectionChanged += (_, _) => { StoreSlide(); previousSlide = slides.SelectedIndex; LoadSlide(); }; slideTitle.TextChanged += (_, _) => { if (slides.SelectedItem is string && slides.SelectedIndex >= 0 && slideTitle.Text != (string)slides.Items[slides.SelectedIndex]) { slides.Items[slides.SelectedIndex] = slideTitle.Text; } Dirty(); }; slideBody.TextChanged += (_, _) => Dirty();
        Content = root; slides.SelectedIndex = 0; LoadSlide();
    }
    private void LoadSlide() { if (deck is null || slides?.SelectedIndex is not int n || n < 0 || n >= deck.Slides.Count) return; loading = true; slideTitle!.Text = deck.Slides[n].Title; slideBody!.Text = deck.Slides[n].Body; loading = false; }
    private void StoreSlide() { if (deck is null || previousSlide < 0 || previousSlide >= deck.Slides.Count) return; deck.Slides[previousSlide].Title = slideTitle!.Text; deck.Slides[previousSlide].Body = slideBody!.Text; }
    private void Dirty() { if (loading) return; IsDirty = true; Changed?.Invoke(this, EventArgs.Empty); }
    public string GetContent()
    {
        if (Kind == EditorKind.Text) return text!.Text;
        if (Kind == EditorKind.Spreadsheet) { grid?.CommitEdit(DataGridEditingUnit.Cell, true); grid?.CommitEdit(DataGridEditingUnit.Row, true); return Csv.Serialize(GetSheetRows()); }
        StoreSlide(); return deck!.Serialize();
    }
    private List<IReadOnlyList<string>> GetSheetRows()
    {
        var rows = new List<IReadOnlyList<string>> { table!.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList() };
        rows.AddRange(table.Rows.Cast<DataRow>().Select(r => (IReadOnlyList<string>)r.ItemArray.Select(v => v?.ToString() ?? "").ToList())); return rows;
    }
    public void Save(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant(); if (ext == ".docx") OpenXmlDocuments.WriteWord(path, text!.Text); else if (ext == ".xlsx") OpenXmlDocuments.WriteSheet(path, GetSheetRows()); else AtomicFiles.WriteAllText(path, GetContent());
        FilePath = Path.GetFullPath(path); IsDirty = false; DeleteRecovery(); Changed?.Invoke(this, EventArgs.Empty);
    }
    public void MarkSaved() { IsDirty = false; Changed?.Invoke(this, EventArgs.Empty); }
    public void MarkRecovered() { IsDirty = true; Changed?.Invoke(this, EventArgs.Empty); }
    public void DiscardRecovery() => DeleteRecovery();
    private string RecoveryDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoxOffice", "recovery");
    private string RecoveryExtension => Kind == EditorKind.Spreadsheet ? ".csv" : Kind == EditorKind.Presentation ? ".fodeck" : ".txt";
    private void DeleteRecovery() { try { string path = Path.Combine(RecoveryDirectory, RecoveryId + RecoveryExtension); if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    public UIElement CreatePreview()
    {
        UIElement preview; if (Kind == EditorKind.Text) preview = new TextBlock { Text = text!.Text.Length > 4000 ? text.Text[..4000] : text.Text, TextWrapping = TextWrapping.Wrap, FontSize = 15, Foreground = Brushes.Black };
        else if (Kind == EditorKind.Spreadsheet) preview = new DataGrid { ItemsSource = table!.DefaultView, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, AutoGenerateColumns = true, Background = Brushes.White, Foreground = Brushes.Black };
        else { StoreSlide(); int index = Math.Max(0, slides?.SelectedIndex ?? 0); var slide = deck!.Slides[index]; preview = new StackPanel { Children = { new TextBlock { Text = slide.Title, FontSize = 28, FontWeight = FontWeights.Bold, Foreground = Brushes.Black }, new TextBlock { Text = slide.Body, FontSize = 17, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black } } }; }
        return new Border { Width = 480, Height = 320, Padding = new Thickness(22), Background = Brushes.White, Child = preview };
    }
    public void Print()
    {
        var dialog = new PrintDialog(); if (dialog.ShowDialog() != true) return;
        if (Kind == EditorKind.Text) { var document = new FlowDocument(new Paragraph(new Run(text!.Text))) { FontFamily = text.FontFamily, FontSize = text.FontSize, PagePadding = new Thickness(48), ColumnWidth = dialog.PrintableAreaWidth }; document.PageWidth = dialog.PrintableAreaWidth; document.PageHeight = dialog.PrintableAreaHeight; dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, Title); }
        else dialog.PrintVisual(this, Title);
    }
    public void SaveRecovery()
    {
        if (!IsDirty) return; Directory.CreateDirectory(RecoveryDirectory);
        AtomicFiles.WriteAllText(Path.Combine(RecoveryDirectory, RecoveryId + RecoveryExtension), GetContent(), false);
    }
}
