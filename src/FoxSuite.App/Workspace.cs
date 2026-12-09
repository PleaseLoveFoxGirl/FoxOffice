using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace FoxSuite.App;

public abstract class WorkspacePage : UserControl
{
    private CancellationTokenSource? operation;
    private readonly ProgressBar progress = new() { IsIndeterminate = true, IsVisible = false, Height = 3 };
    private readonly Button cancel = new() { Content = "取消当前任务", IsVisible = false, Classes = { "secondary" } };
    protected readonly TextBlock Status = new() { Text = "就绪", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    protected bool Busy { get; private set; }

    protected void InitializePage(string title, string subtitle, Control body)
    {
        cancel.Click += (_, _) => operation?.Cancel();
        var titleBlock = new TextBlock { Text = title, FontSize = 25, FontWeight = FontWeight.SemiBold };
        var subtitleBlock = new TextBlock { Text = subtitle, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 5, 0, 0) };
        var header = new StackPanel { Spacing = 2, Children = { titleBlock, subtitleBlock } };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(Status);
        Grid.SetColumn(cancel, 1);
        footer.Children.Add(cancel);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(28, 22, 28, 18) };
        layout.Children.Add(header);
        Grid.SetRow(progress, 1);
        layout.Children.Add(progress);
        Grid.SetRow(body, 2);
        body.Margin = new Thickness(0, 16, 0, 0);
        layout.Children.Add(body);
        Grid.SetRow(footer, 3);
        layout.Children.Add(footer);
        Content = layout;
    }

    protected async Task Execute(string working, Func<CancellationToken, Task<string>> action)
    {
        if (Busy) return;
        Busy = true;
        operation = new CancellationTokenSource();
        progress.IsVisible = true;
        cancel.IsVisible = true;
        Status.Text = working;
        try
        {
            string message = await action(operation.Token);
            Status.Text = message;
        }
        catch (OperationCanceledException) { Status.Text = "任务已取消；未完成输出不会作为成功结果。"; }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            Status.Text = "失败：" + ex.Message;
        }
        finally
        {
            operation.Dispose();
            operation = null;
            Busy = false;
            progress.IsVisible = false;
            cancel.IsVisible = false;
        }
    }

    protected static Task<T> RunBackground<T>(Func<CancellationToken, T> action, CancellationToken token) =>
        Task.Run(() => action(token), token);

    protected static string Required(TextBox field, string name)
    {
        string value = field.Text?.Trim() ?? "";
        if (value.Length == 0) throw new ArgumentException($"请填写{name}。");
        return value;
    }

    protected static void ClearSecrets(params TextBox[] fields)
    {
        foreach (TextBox field in fields) field.Clear();
    }

    protected async Task<string?> PickFile(string title, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("窗口尚未就绪。");
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = patterns.Length == 0 ? null : [new FilePickerFileType("支持的文件") { Patterns = patterns }]
        });
        return files.Count == 1 && files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : null;
    }

    protected async Task<IReadOnlyList<string>> PickFiles(string title, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("窗口尚未就绪。");
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = true,
            FileTypeFilter = patterns.Length == 0 ? null : [new FilePickerFileType("支持的文件") { Patterns = patterns }]
        });
        return files.Where(x => x.Path.IsAbsoluteUri).Select(x => x.Path.LocalPath).ToArray();
    }

    protected async Task<string?> PickFolder(string title)
    {
        var top = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("窗口尚未就绪。");
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count == 1 && folders[0].Path.IsAbsoluteUri ? folders[0].Path.LocalPath : null;
    }

    protected async Task<string?> PickSave(string title, string suggestedName, string extension = "*")
    {
        var top = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("窗口尚未就绪。");
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, SuggestedFileName = suggestedName,
            FileTypeChoices = [new FilePickerFileType(extension == "*" ? "所有文件" : extension) { Patterns = [extension == "*" ? "*" : "*." + extension] }]
        });
        return file?.Path.IsAbsoluteUri == true ? file.Path.LocalPath : null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        operation?.Cancel();
        base.OnDetachedFromVisualTree(e);
    }
}

public static class Ui
{
    public static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#D95F32"));
    public static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#657180"));
    public static readonly IBrush Page = new SolidColorBrush(Color.Parse("#F3F5F7"));

    public static TextBlock Text(string text, double size = 13, bool muted = false) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap,
        Foreground = muted ? Muted : Brushes.Black
    };

    public static TextBox Field(string watermark = "", string value = "", bool password = false) => new()
    {
        Watermark = watermark, Text = value, MinWidth = 220,
        PasswordChar = password ? '●' : '\0'
    };

    public static Button Button(string text, Func<Task> action, bool primary = false)
    {
        var button = new Button { Content = text, Classes = { primary ? "action" : "secondary" } };
        button.Click += async (_, _) => await Invoke(button, action);
        return button;
    }

    public static Button Button(string text, Func<Task<string?>> action, bool primary = false)
    {
        var button = new Button { Content = text, Classes = { primary ? "action" : "secondary" } };
        button.Click += async (_, _) => await Invoke(button, async () => { _ = await action(); });
        return button;
    }

    private static async Task Invoke(Button button, Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            if (TopLevel.GetTopLevel(button) is Window owner) await ErrorDialog.Show(owner, ex.Message);
        }
    }

    public static StackPanel Actions(params Control[] controls)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 10, 0, 0) };
        foreach (Control control in controls) panel.Children.Add(control);
        return panel;
    }

    public static WrapPanel Fields(params Control[] controls)
    {
        var panel = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 10, LineSpacing = 10 };
        foreach (Control control in controls) panel.Children.Add(control);
        return panel;
    }

    public static Border Card(string title, Control content)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15 });
        panel.Children.Add(content);
        return new Border { Classes = { "card" }, Child = panel, Margin = new Thickness(0, 0, 0, 12) };
    }

    public static Control Scroll(Control content) => new ScrollViewer
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };

    public static string NewPath(string input, string suffix, string? extension = null)
    {
        string full = Path.GetFullPath(input);
        string directory = Path.GetDirectoryName(full)!;
        string ext = extension ?? Path.GetExtension(full);
        string name = Path.GetFileNameWithoutExtension(full) + suffix;
        string candidate = Path.Combine(directory, name + ext);
        for (int i = 2; File.Exists(candidate); i++) candidate = Path.Combine(directory, $"{name}-{i}{ext}");
        return candidate;
    }
}

public static class ErrorDialog
{
    public static Task Show(Window owner, string message)
    {
        var window = new Window
        {
            Title = "操作失败", Width = 520, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var close = new Button { Content = "关闭", Classes = { "action" } };
        close.Click += (_, _) => window.Close();
        window.Content = new StackPanel
        {
            Margin = new Thickness(24), Spacing = 18,
            Children = { Ui.Text(message, 13), close }
        };
        return window.ShowDialog(owner);
    }
}

public static class ToolLocator
{
    public static string? Find(string name)
    {
        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        string? direct = Environment.GetEnvironmentVariable("FOXSUITE_" + name.ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(direct) && File.Exists(direct)) return Path.GetFullPath(direct);
        var directories = new List<string>();
        if (Environment.GetEnvironmentVariable("FOXSUITE_TOOLS") is string tools && tools.Length != 0) directories.Add(tools);
        if (Environment.GetEnvironmentVariable("FOXOFFICE_TOOLS") is string legacy && legacy.Length != 0) directories.Add(legacy);
        directories.Add(Path.Combine(AppContext.BaseDirectory, "tools"));
        return directories.Select(directory => Path.Combine(directory, file)).FirstOrDefault(File.Exists);
    }
}
