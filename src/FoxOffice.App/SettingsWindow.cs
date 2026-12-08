using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class SettingsWindow : Window
{
    public SettingsWindow(OfficeSettings settings)
    {
        Title = "首选项"; Width = 480; Height = 260; ResizeMode = ResizeMode.NoResize; var panel = new StackPanel { Margin = new Thickness(24) };
        var dark = new CheckBox { Content = "深色主题（新窗口生效）", IsChecked = settings.DarkTheme, Margin = new Thickness(6) }; var auto = new CheckBox { Content = "启用崩溃恢复自动保存", IsChecked = settings.AutoSave, Margin = new Thickness(6) };
        var interval = new TextBox { Text = settings.AutoSaveSeconds.ToString(), Width = 80, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6) }; panel.Children.Add(dark); panel.Children.Add(auto); panel.Children.Add(new TextBlock { Text = "自动保存间隔（10–600 秒）" }); panel.Children.Add(interval);
        var save = new Button { Content = "保存", HorizontalAlignment = HorizontalAlignment.Right }; save.Click += (_, _) => { if (!int.TryParse(interval.Text, out int seconds) || seconds is < 10 or > 600) { MessageBox.Show(this, "间隔必须为 10–600 秒。"); return; } settings.DarkTheme = dark.IsChecked == true; settings.AutoSave = auto.IsChecked == true; settings.AutoSaveSeconds = seconds; DialogResult = true; Close(); }; panel.Children.Add(save); Content = panel;
    }
}
