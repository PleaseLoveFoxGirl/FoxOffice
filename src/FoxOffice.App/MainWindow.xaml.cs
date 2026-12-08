using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public partial class MainWindow : Window
{
    private readonly OfficeSettings settings; private readonly DispatcherTimer autosave; private bool focusMode;
    public MainWindow()
    {
        InitializeComponent(); settings = OfficeSettingsStore.Load(); ApplyTheme(); BuildRecent(); AddWelcome(); RecoverFiles();
        autosave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(settings.AutoSaveSeconds) }; autosave.Tick += (_, _) => AutoSave(); if (settings.AutoSave) autosave.Start();
    }
    private void ApplyTheme()
    {
        Application.Current.Resources["WindowBrush"] = settings.DarkTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(25, 31, 42)) : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 247, 251));
        Application.Current.Resources["PanelBrush"] = settings.DarkTheme ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(36, 44, 58)) : System.Windows.Media.Brushes.White;
        Application.Current.Resources["TextBrush"] = settings.DarkTheme ? System.Windows.Media.Brushes.White : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 34, 48));
    }
    private void AddWelcome()
    {
        if (Tabs.Items.Count != 0) return;
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 700 };
        panel.Children.Add(new TextBlock { Text = "FoxOffice", FontSize = 54, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "文档 · 表格 · 演示 · 后量子加密 · 可验证审计", FontSize = 20, Margin = new Thickness(0, 12, 0, 30), TextAlignment = TextAlignment.Center });
        panel.Children.Add(new TextBlock { Text = "从工具栏创建内容，或直接拖入文件。\n每个标签页都可以拆分为独立窗口。", FontSize = 16, TextAlignment = TextAlignment.Center, LineHeight = 30 });
        Tabs.Items.Add(new TabItem { Header = "欢迎", Content = panel });
    }
    public void AdoptEditor(EditorTab editor)
    {
        if (Tabs.Items.Count == 1 && Tabs.Items[0] is TabItem { Header: "欢迎" }) Tabs.Items.Clear();
        var item = new TabItem { Content = editor }; var header = new StackPanel { Orientation = Orientation.Horizontal }; var title = new TextBlock { Text = editor.Title, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var close = new Button { Content = "×", Padding = new Thickness(5, 0, 5, 0), MinHeight = 24, Margin = new Thickness(0, 0, 0, 0) }; close.Click += (_, _) => CloseEditor(item); header.Children.Add(title); header.Children.Add(close); item.Header = header;
        editor.Changed += (_, _) => title.Text = editor.Title; Tabs.Items.Add(item); Tabs.SelectedItem = item; Status.Text = editor.FilePath ?? "新建内容";
    }
    private EditorTab? Selected => (Tabs.SelectedItem as TabItem)?.Content as EditorTab;
    private void NewDocument(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Text));
    private void NewSheet(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Spreadsheet));
    private void NewPresentation(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Presentation));
    private void OpenFiles(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "办公文档|*.docx;*.xlsx;*.txt;*.md;*.csv;*.fodeck|文本与代码|*.txt;*.md;*.json;*.xml;*.html|所有文件|*.*" };
        if (dialog.ShowDialog(this) == true) foreach (string file in dialog.FileNames) OpenPath(file);
    }
    public void OpenPath(string path)
    {
        try { var editor = EditorTab.Open(path); AdoptEditor(editor); OfficeSettingsStore.Touch(settings, editor.FilePath!); OfficeSettingsStore.Save(settings); BuildRecent(); }
        catch (Exception ex) { MessageBox.Show(this, $"无法打开 {path}\n{ex.Message}", "FoxOffice", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private bool Save(EditorTab editor, bool forceDialog)
    {
        if (forceDialog || editor.FilePath is null)
        {
            var dialog = new SaveFileDialog { FileName = editor.FilePath is null ? editor.Title.Replace(" *", "") : Path.GetFileName(editor.FilePath), Filter = editor.Kind == EditorKind.Spreadsheet ? "Excel 工作簿|*.xlsx|CSV 表格|*.csv" : editor.Kind == EditorKind.Presentation ? "FoxOffice 演示|*.fodeck" : "Word 文档|*.docx|Markdown|*.md|文本|*.txt|所有文件|*.*" };
            if (dialog.ShowDialog(this) != true) return false; editor.Save(dialog.FileName);
        }
        else editor.Save(editor.FilePath);
        OfficeSettingsStore.Touch(settings, editor.FilePath!); OfficeSettingsStore.Save(settings); BuildRecent(); Status.Text = $"已保存：{editor.FilePath}"; return true;
    }
    private void SaveSelected(object s, RoutedEventArgs e) { if (Selected is EditorTab editor) Save(editor, false); }
    private void PrintSelected(object s, RoutedEventArgs e) { try { Selected?.Print(); } catch (Exception ex) { Ui.Error(this, ex); } }
    private void SaveSelectedAs(object s, RoutedEventArgs e) { if (Selected is EditorTab editor) Save(editor, true); }
    private void CloseEditor(TabItem item)
    {
        if (item.Content is EditorTab editor && editor.IsDirty)
        {
            var result = MessageBox.Show(this, $"{editor.Title} 尚未保存。", "关闭标签", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !Save(editor, false))) return;
        }
        Tabs.Items.Remove(item); (item.Content as EditorTab)?.DiscardRecovery(); AddWelcome();
    }
    private void CloseSelected(object s, RoutedEventArgs e) { if (Tabs.SelectedItem is TabItem item) CloseEditor(item); }
    private void WindowClosing(object? s, CancelEventArgs e)
    {
        AutoSave(); var editors = Tabs.Items.Cast<TabItem>().Select(t => t.Content).OfType<EditorTab>().ToList(); foreach (var editor in editors) if (editor.IsDirty) { Tabs.SelectedItem = Tabs.Items.Cast<TabItem>().First(t => ReferenceEquals(t.Content, editor)); var result = MessageBox.Show(this, $"{editor.Title} 尚未保存。", "退出", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning); if (result == MessageBoxResult.Cancel || (result == MessageBoxResult.Yes && !Save(editor, false))) { e.Cancel = true; return; } }
        foreach (var editor in editors) editor.DiscardRecovery(); try { OfficeSettingsStore.Save(settings); } catch (IOException) { }
    }
    private void RecoverFiles()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoxOffice", "recovery"); if (!Directory.Exists(dir)) return;
        foreach (string path in Directory.EnumerateFiles(dir)) { string ext = Path.GetExtension(path); if (ext is not (".txt" or ".csv" or ".fodeck")) continue; try { var kind = ext == ".csv" ? EditorKind.Spreadsheet : ext == ".fodeck" ? EditorKind.Presentation : EditorKind.Text; var editor = EditorTab.FromContent(kind, AtomicFiles.ReadAllText(path)); editor.MarkRecovered(); AdoptEditor(editor); editor.SaveRecovery(); File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { } }
    }
    private void AutoSave() { foreach (var editor in Tabs.Items.Cast<TabItem>().Select(t => t.Content).OfType<EditorTab>()) { try { editor.SaveRecovery(); } catch (IOException) { } } }
    private void BuildRecent()
    {
        RecentMenu.Items.Clear(); foreach (string file in settings.RecentFiles) { var item = new MenuItem { Header = file }; item.Click += (_, _) => OpenPath(file); RecentMenu.Items.Add(item); }
        RecentMenu.IsEnabled = RecentMenu.Items.Count != 0;
    }
    private void DetachSelected(object s, RoutedEventArgs e)
    {
        if (Selected is not EditorTab editor || Tabs.SelectedItem is not TabItem item) return; Tabs.Items.Remove(item); var window = new MainWindow(); window.AdoptEditor(editor); window.Show(); AddWelcome();
    }
    private void NewWindow(object s, RoutedEventArgs e) => new MainWindow().Show();
    private void ToggleFocusMode(object s, RoutedEventArgs e) => SetFocusMode(!focusMode);
    private void SetFocusMode(bool enabled) { focusMode = enabled; Topmost = enabled; WindowStyle = enabled ? WindowStyle.None : WindowStyle.SingleBorderWindow; ResizeMode = enabled ? ResizeMode.NoResize : ResizeMode.CanResize; WindowState = enabled ? WindowState.Maximized : WindowState.Normal; }
    private void OpenBlock(object s, RoutedEventArgs e) => new BlockWindow(() => Selected) { Owner = this }.Show();
    private void OpenTools(int tab) => new ToolsWindow(tab) { Owner = this }.Show();
    private void OpenSignatures(object s, RoutedEventArgs e) => OpenTools(0);
    private void OpenHashes(object s, RoutedEventArgs e) => OpenTools(1);
    private void OpenMetadata(object s, RoutedEventArgs e) => OpenTools(2);
    private void OpenConvert(object s, RoutedEventArgs e) => OpenTools(3);
    private void OpenSealAnalysis(object s, RoutedEventArgs e) => new SealAnalysisWindow { Owner = this }.Show();
    private void OpenCompare(object s, RoutedEventArgs e) => new CompareWindow { Owner = this }.Show();
    private void OpenTemplates(object s, RoutedEventArgs e) => new TemplateWindow(AdoptEditor) { Owner = this }.Show();
    private void OpenCrypto(object s, RoutedEventArgs e) => new CryptoWindow { Owner = this }.Show();
    private void OpenKeys(object s, RoutedEventArgs e) => new KeyManagerWindow { Owner = this }.Show();
    private void OpenAudit(object s, RoutedEventArgs e) => new AuditWindow { Owner = this }.Show();
    private void OpenBatch(object s, RoutedEventArgs e) => new BatchWindow { Owner = this }.Show();
    private void OpenSettings(object s, RoutedEventArgs e) { var dialog = new SettingsWindow(settings) { Owner = this }; if (dialog.ShowDialog() == true) { OfficeSettingsStore.Save(settings); ApplyTheme(); autosave.Interval = TimeSpan.FromSeconds(settings.AutoSaveSeconds); autosave.IsEnabled = settings.AutoSave; } }
    private void ExitClicked(object s, RoutedEventArgs e) => Close();
    private void WindowDrop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) foreach (string file in files) OpenPath(file); }
    private void WindowKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && focusMode) { SetFocusMode(false); e.Handled = true; return; } if (e.Key == Key.F11) { SetFocusMode(!focusMode); e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.Control) return; if (e.Key == Key.S) SaveSelected(s, e); else if (e.Key == Key.O) OpenFiles(s, e); else if (e.Key == Key.N) NewDocument(s, e); else if (e.Key == Key.P) PrintSelected(s, e); else if (e.Key == Key.W) CloseSelected(s, e); else return; e.Handled = true;
    }
    private void TabsChanged(object s, SelectionChangedEventArgs e) { if (Selected is EditorTab editor) Status.Text = editor.FilePath ?? "未保存内容"; }
}
