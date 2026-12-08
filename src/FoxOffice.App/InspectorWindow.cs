using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class InspectorWindow : Window
{
    private const int PageSize = 2048, MaximumSyncBytes = 16 * 1048576; private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(550) }, renderTimer = new() { Interval = TimeSpan.FromMilliseconds(100) }; private readonly TextBox hex = new() { FontFamily = new FontFamily("Consolas"), FontSize = 12, IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true }; private readonly TextBlock meta = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }, pageStatus = new() { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center }; private readonly Image preview = new() { Width = 640, Height = 426, Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.5, 0.5) }; private readonly ComboBox depth = new() { Width = 170, Margin = new Thickness(4), ItemsSource = new[] { "0 · 原始字节", "1 · 结构令牌", "2 · Brotli 压缩层", "3 · 分块 SHA-256" }, SelectedIndex = 0 }; private readonly CheckBox mirror = new() { Content = "镜像", Margin = new Thickness(5) }, grayscale = new() { Content = "灰度", Margin = new Thickness(5) }; private readonly Slider contrast = new() { Minimum = -95, Maximum = 95, Width = 150, Value = 0 }, projection = new() { Minimum = -35, Maximum = 35, Width = 150, Value = 0 }; private readonly Button previous = new() { Content = "上一页", Margin = new Thickness(3) }, next = new() { Content = "下一页", Margin = new Thickness(3) }, export = new() { Content = "分层写入安全块", Margin = new Thickness(3) }; private EditorTab? editor; private DocumentInspection? inspection; private int revision, page; private bool closed;
    public InspectorWindow()
    {
        Title = "多视图二进制与深度观察器"; Width = 1240; Height = 760; var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(680) }); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) }); root.ColumnDefinitions.Add(new ColumnDefinition()); var left = new DockPanel(); Grid.SetColumn(left, 0); root.Children.Add(left); var options = new WrapPanel { Orientation = Orientation.Horizontal }; options.Children.Add(mirror); options.Children.Add(grayscale); options.Children.Add(Label("对比度", contrast)); options.Children.Add(Label("斜切投影", projection)); options.Children.Add(export); DockPanel.SetDock(options, Dock.Top); left.Children.Add(options); DockPanel.SetDock(meta, Dock.Top); left.Children.Add(meta); left.Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.DarkSlateGray, Content = preview }); var splitter = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Background = Brushes.LightGray }; Grid.SetColumn(splitter, 1); root.Children.Add(splitter); var right = new DockPanel(); Grid.SetColumn(right, 2); root.Children.Add(right); var bar = new WrapPanel(); bar.Children.Add(depth); bar.Children.Add(previous); bar.Children.Add(next); bar.Children.Add(pageStatus); DockPanel.SetDock(bar, Dock.Top); right.Children.Add(bar); right.Children.Add(hex); Content = root;
        refreshTimer.Tick += (_, _) => RefreshNow(); renderTimer.Tick += (_, _) => { renderTimer.Stop(); RenderPreview(); }; depth.SelectionChanged += (_, _) => { page = 0; UpdateHex(); QueueRender(); }; mirror.Checked += ViewChanged; mirror.Unchecked += ViewChanged; grayscale.Checked += ViewChanged; grayscale.Unchecked += ViewChanged; contrast.ValueChanged += ViewChanged; projection.ValueChanged += ViewChanged; previous.Click += (_, _) => { page = Math.Max(0, page - 1); UpdateHex(); }; next.Click += (_, _) => { page++; UpdateHex(); }; export.Click += (_, _) => ExportLayers(); Closed += (_, _) => { closed = true; revision++; refreshTimer.Stop(); renderTimer.Stop(); inspection?.Dispose(); inspection = null; preview.Source = null; };
    }
    private static UIElement Label(string text, UIElement control) => new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = text, Margin = new Thickness(8, 5, 2, 5) }, control } };
    private void ViewChanged(object s, RoutedEventArgs e) => QueueRender();
    private void QueueRender() { renderTimer.Stop(); if (!closed) renderTimer.Start(); }
    public void ShowEditor(EditorTab? value) { if (closed) return; editor = value; Title = value is null ? "多视图二进制与深度观察器" : "观察器 · " + value.Title; refreshTimer.Stop(); refreshTimer.Start(); }
    public void ContentChanged(EditorTab value) { if (ReferenceEquals(editor, value)) { refreshTimer.Stop(); refreshTimer.Start(); } }
    private async void RefreshNow()
    {
        refreshTimer.Stop(); var target = editor; if (target is null || closed) { revision++; inspection?.Dispose(); inspection = null; hex.Clear(); meta.Text = "请选择一个文档、表格或演示标签。"; preview.Source = null; return; } int ownRevision = ++revision; try { string name = target.Title.TrimEnd(' ', '*'); string kind = target.Kind.ToString().ToLowerInvariant(); string content = target.GetContent(); int byteCount = Encoding.UTF8.GetByteCount(content); if (byteCount > MaximumSyncBytes) throw new InvalidOperationException("同步观察器上限为 16 MiB；请使用 CLI 或文件哈希处理更大文件。"); byte[] bytes = Encoding.UTF8.GetBytes(content); var nextInspection = await Task.Run(() => { var result = DocumentInspection.FromBytes(name, kind, bytes); try { for (int i = 0; i < 4; i++) result.GetLayer(i); return result; } catch { result.Dispose(); throw; } finally { CryptographicOperations.ZeroMemory(bytes); } }); if (closed || ownRevision != revision) { nextInspection.Dispose(); return; } inspection?.Dispose(); inspection = nextInspection; page = 0; meta.Text = $"{nextInspection.Name} · {kind} · {nextInspection.TotalLength:N0} bytes\nSHA-256  {nextInspection.Sha256}\n视图变换与光栅深度不回写文档；层 0 是当前编辑序列化快照（DOCX/XLSX 为正文/CSV），刷新或关闭时清零观察缓冲。"; UpdateHex(); RenderPreview(); } catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException) { if (ownRevision == revision) meta.Text = "观察器：" + ex.Message; }
    }
    private void RenderPreview()
    {
        if (closed || editor is null) return; try { preview.Source = PreviewRenderer.Render(editor.CreatePreview(), depth.SelectedIndex, grayscale.IsChecked == true, contrast.Value); RenderOptions.SetBitmapScalingMode(preview, depth.SelectedIndex == 0 ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor); var transforms = new TransformGroup(); transforms.Children.Add(new ScaleTransform(mirror.IsChecked == true ? -1 : 1, 1)); transforms.Children.Add(new SkewTransform(projection.Value, 0)); preview.RenderTransform = transforms; } catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException) { meta.Text = "预览不可用：" + ex.Message; }
    }
    private void UpdateHex()
    {
        if (inspection is null || closed) { previous.IsEnabled = next.IsEnabled = false; return; } var layer = inspection.GetLayer(depth.SelectedIndex); int pages = Math.Max(1, (layer.Data.Length + PageSize - 1) / PageSize); page = Math.Clamp(page, 0, pages - 1); int offset = page * PageSize, length = Math.Min(PageSize, layer.Data.Length - offset); hex.Text = HexFormat(layer.Data.Slice(offset, length), offset); pageStatus.Text = $"第 {page + 1}/{pages} 页 · 本层 {layer.Data.Length:N0} bytes"; previous.IsEnabled = page > 0; next.IsEnabled = page + 1 < pages;
    }
    private static string HexFormat(ReadOnlyMemory<byte> memory, int baseOffset)
    {
        if (memory.Length == 0) return "（空层）"; var text = new StringBuilder(memory.Length * 5); for (int row = 0; row < memory.Length; row += 16) { int count = Math.Min(16, memory.Length - row); text.Append((baseOffset + row).ToString("X8")).Append("  "); for (int i = 0; i < 16; i++) { if (i < count) text.Append(memory.Span[row + i].ToString("X2")); else text.Append("  "); text.Append(' '); if (i == 7) text.Append(' '); } text.Append(" |"); for (int i = 0; i < count; i++) { byte value = memory.Span[row + i]; text.Append(value is >= 32 and <= 126 ? (char)value : '.'); } text.Append("|\n"); } return text.ToString();
    }
    private void ExportLayers()
    {
        if (inspection is null) return; try { var prepared = DepthArchive.CreateInputs(inspection).Select(item => (item.Name, item.Kind, item.Data.ToArray())).ToArray(); new BlockWindow(prepared) { Owner = this }.Show(); } catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { MessageBox.Show(this, ex.Message, "分层入块", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
