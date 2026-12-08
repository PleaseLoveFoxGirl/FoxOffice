using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FoxOffice.Core;
using Microsoft.Win32;

namespace FoxOffice.App;

public partial class MainWindow : Window
{
    private readonly OfficeSettings settings; private readonly DispatcherTimer autosave; private bool focusMode;
    private Point dragStart; private TabItem? draggedTab; private TabInsertionAdorner? insertionAdorner; private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(650) }; private TabItem? hoverTab; private Window? hoverPopup; private InspectorWindow? inspector;
    public MainWindow()
    {
        InitializeComponent(); settings = OfficeSettingsStore.Load(); ApplyTheme(); BuildRecent(); AddWelcome(); RecoverFiles();
        autosave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(settings.AutoSaveSeconds) }; autosave.Tick += (_, _) => AutoSave(); if (settings.AutoSave) autosave.Start();
        hoverTimer.Tick += (_, _) => { hoverTimer.Stop(); ShowHoverPreview(); }; Closed += (_, _) => { hoverTimer.Stop(); HideHoverPreview(); RemoveInsertion(); };
    }

    private TabItem? TabAt(DependencyObject? source) => source is null ? null : ItemsControl.ContainerFromElement(Tabs, source) as TabItem;
    private void TabsMouseDown(object s, MouseButtonEventArgs e) { if (e.ChangedButton != MouseButton.Left) return; HideHoverPreview(); draggedTab = TabAt(e.OriginalSource as DependencyObject); dragStart = e.GetPosition(Tabs); }
    private void TabsMouseMove(object s, MouseEventArgs e)
    {
        if (draggedTab is not null && e.LeftButton == MouseButtonState.Pressed) { Point now = e.GetPosition(Tabs); if (Math.Abs(now.X - dragStart.X) >= SystemParameters.MinimumHorizontalDragDistance || Math.Abs(now.Y - dragStart.Y) >= SystemParameters.MinimumVerticalDragDistance) { var tab = draggedTab; try { DragDrop.DoDragDrop(tab, new DataObject("FoxOffice.Tab", tab), DragDropEffects.Move); } finally { draggedTab = null; RemoveInsertion(); HideHoverPreview(); } e.Handled = true; } return; }
        if (e.LeftButton == MouseButtonState.Pressed) { HideHoverPreview(); return; } var hovered = TabAt(e.OriginalSource as DependencyObject); if (ReferenceEquals(hovered, hoverTab) && hoverTimer.IsEnabled) return; HideHoverPreview(); hoverTab = hovered; if (hovered is not null) hoverTimer.Start();
    }
    private (int Index, double X) InsertionAt(TabItem tab, Point position)
    {
        var others = Tabs.Items.OfType<TabItem>().Where(item => item != tab).ToList(); int index = others.Count; double x = 0; for (int i = 0; i < others.Count; i++) { var item = others[i]; Point topLeft = item.TranslatePoint(new Point(), Tabs); if (position.X < topLeft.X + item.ActualWidth / 2) { index = i; x = topLeft.X; break; } if (i == others.Count - 1) x = topLeft.X + item.ActualWidth; } return (index, x);
    }
    private void ShowInsertion(TabItem tab, Point position)
    {
        var insertion = InsertionAt(tab, position); if (insertionAdorner is null) { var layer = AdornerLayer.GetAdornerLayer(Tabs) ?? throw new InvalidOperationException("Tab adorner layer unavailable"); insertionAdorner = new TabInsertionAdorner(Tabs); layer.Add(insertionAdorner); } insertionAdorner.X = insertion.X; insertionAdorner.Label = $"插入第 {insertion.Index + 1} 页"; insertionAdorner.InvalidateVisual();
    }
    private void RemoveInsertion() { if (insertionAdorner is null) return; AdornerLayer.GetAdornerLayer(Tabs)?.Remove(insertionAdorner); insertionAdorner = null; }
    private void TabsDragOver(object s, DragEventArgs e) { var tab = e.Data.GetData("FoxOffice.Tab") as TabItem; if (tab is null || !ReferenceEquals(tab.Parent, Tabs) && !Tabs.Items.Contains(tab)) return; e.Effects = DragDropEffects.Move; ShowInsertion(tab, e.GetPosition(Tabs)); e.Handled = true; }
    private void TabsDragLeave(object s, DragEventArgs e) => RemoveInsertion();
    private void TabsDrop(object s, DragEventArgs e)
    {
        var tab = e.Data.GetData("FoxOffice.Tab") as TabItem; if (tab is null || !Tabs.Items.Contains(tab)) return; var insertion = InsertionAt(tab, e.GetPosition(Tabs)); Tabs.Items.Remove(tab); Tabs.Items.Insert(Math.Clamp(insertion.Index, 0, Tabs.Items.Count), tab); Tabs.SelectedItem = tab; RemoveInsertion(); e.Handled = true;
    }
    private void ShowHoverPreview()
    {
        if (hoverTab?.Content is not EditorTab editor || !Tabs.Items.Contains(hoverTab)) return; try { UIElement page = editor.CreatePreview(); page.Measure(new Size(480, 320)); page.Arrange(new Rect(0, 0, 480, 320)); var full = new RenderTargetBitmap(480, 320, 96, 96, PixelFormats.Pbgra32); full.Render(page); full.Freeze(); var pixels = new TransformedBitmap(full, new ScaleTransform(0.2, 0.2)); pixels.Freeze(); var image = new Image { Source = pixels, Width = 384, Height = 256, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor); var panel = new StackPanel { Children = { new TextBlock { Text = editor.Title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 7) }, image, new TextBlock { Text = "像素化内容预览 · 不修改文档或安全块", Margin = new Thickness(0, 7, 0, 0), FontSize = 11, Foreground = Brushes.DimGray } } }; Point mouse = Tabs.PointToScreen(Mouse.GetPosition(Tabs)); var area = SystemParameters.WorkArea; hoverPopup = new Window { Width = 414, Height = 326, Left = Math.Clamp(mouse.X + 18, area.Left, Math.Max(area.Left, area.Right - 414)), Top = Math.Clamp(mouse.Y + 18, area.Top, Math.Max(area.Top, area.Bottom - 326)), Owner = this, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Content = new Border { Child = panel, Padding = new Thickness(12), Background = Brushes.White, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.25 } } }; hoverPopup.Show(); } catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException) { Status.Text = "悬停预览不可用：" + ex.Message; HideHoverPreview(); }
    }
    private void HideHoverPreview() { hoverTimer.Stop(); if (hoverPopup is not null) { hoverPopup.Close(); hoverPopup.Content = null; hoverPopup = null; } hoverTab = null; }
    private void TabsMouseLeave(object s, MouseEventArgs e) { if (!Tabs.IsMouseOver) HideHoverPreview(); }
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
        editor.Changed += (_, _) => { title.Text = editor.Title; if (ReferenceEquals(Selected, editor)) inspector?.ContentChanged(editor); }; Tabs.Items.Add(item); Tabs.SelectedItem = item; Status.Text = editor.FilePath ?? "新建内容";
    }
    private EditorTab? Selected => (Tabs.SelectedItem as TabItem)?.Content as EditorTab;
    private void NewDocument(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Text));
    private void NewSheet(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Spreadsheet));
    private void NewPresentation(object s, RoutedEventArgs e) => AdoptEditor(EditorTab.New(EditorKind.Presentation));
    private void OpenFiles(object s, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = "办公文档|*.docx;*.xlsx;*.pptx;*.txt;*.md;*.csv;*.fodeck|文本与代码|*.txt;*.md;*.json;*.xml;*.html|所有文件|*.*" };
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
            var dialog = new SaveFileDialog { FileName = editor.FilePath is null ? editor.Title.Replace(" *", "") : Path.GetFileName(editor.FilePath), Filter = editor.Kind == EditorKind.Spreadsheet ? "Excel 工作簿|*.xlsx|CSV 表格|*.csv" : editor.Kind == EditorKind.Presentation ? "PowerPoint 演示|*.pptx|FoxOffice 演示|*.fodeck" : "Word 文档|*.docx|Markdown|*.md|文本|*.txt|所有文件|*.*" };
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
    private void OpenPdfStudio(object s, RoutedEventArgs e) => new PdfStudioWindow { Owner = this }.Show();
    private void OpenSearch(object s, RoutedEventArgs e) => new SearchWindow { Owner = this }.Show();
    private void OpenHistory(object s, RoutedEventArgs e) => new HistoryWindow(Selected?.FilePath) { Owner = this }.Show();
    private void OpenMailMerge(object s, RoutedEventArgs e) => new MailMergeWindow { Owner = this }.Show();
    private void OpenReview(object s, RoutedEventArgs e) => new ReviewWindow(Selected?.FilePath) { Owner = this }.Show();
    private void OpenPrivacy(object s, RoutedEventArgs e) => new PrivacyWindow(Selected?.FilePath) { Owner = this }.Show();
    private void OpenMail(object s, RoutedEventArgs e) => new MailWindow(Selected?.FilePath) { Owner = this }.Show();
    private void OpenPivot(object s, RoutedEventArgs e) => new PivotWindow(Selected?.FilePath) { Owner = this }.Show();
    private void OpenVault(object s, RoutedEventArgs e) => new VaultWindow { Owner = this }.Show();
    private void OpenSealAnalysis(object s, RoutedEventArgs e) => new SealAnalysisWindow { Owner = this }.Show();
    private void OpenCompare(object s, RoutedEventArgs e) => new CompareWindow { Owner = this }.Show();
    private void OpenTemplates(object s, RoutedEventArgs e) => new TemplateWindow(AdoptEditor) { Owner = this }.Show();
    private void OpenCrypto(object s, RoutedEventArgs e) => new CryptoWindow { Owner = this }.Show();
    private void OpenKeys(object s, RoutedEventArgs e) => new KeyManagerWindow { Owner = this }.Show();
    private void OpenAudit(object s, RoutedEventArgs e) => new AuditWindow { Owner = this }.Show();
    private void OpenBatch(object s, RoutedEventArgs e) => new BatchWindow { Owner = this }.Show();
    private void OpenInspector(object s, RoutedEventArgs e) { if (inspector is null) { inspector = new InspectorWindow { Owner = this }; inspector.Closed += (_, _) => inspector = null; } inspector.ShowEditor(Selected); inspector.Show(); inspector.Activate(); }
    private void OpenSettings(object s, RoutedEventArgs e) { var dialog = new SettingsWindow(settings) { Owner = this }; if (dialog.ShowDialog() == true) { OfficeSettingsStore.Save(settings); ApplyTheme(); autosave.Interval = TimeSpan.FromSeconds(settings.AutoSaveSeconds); autosave.IsEnabled = settings.AutoSave; } }
    private void ExitClicked(object s, RoutedEventArgs e) => Close();
    private void WindowDrop(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) foreach (string file in files) OpenPath(file); }
    private void WindowKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && focusMode) { SetFocusMode(false); e.Handled = true; return; } if (e.Key == Key.F11) { SetFocusMode(!focusMode); e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.Control) return; if (e.Key == Key.S) SaveSelected(s, e); else if (e.Key == Key.O) OpenFiles(s, e); else if (e.Key == Key.N) NewDocument(s, e); else if (e.Key == Key.P) PrintSelected(s, e); else if (e.Key == Key.W) CloseSelected(s, e); else return; e.Handled = true;
    }
    private void TabsChanged(object s, SelectionChangedEventArgs e) { HideHoverPreview(); if (Selected is EditorTab editor) Status.Text = editor.FilePath ?? "未保存内容"; inspector?.ShowEditor(Selected); }
}
