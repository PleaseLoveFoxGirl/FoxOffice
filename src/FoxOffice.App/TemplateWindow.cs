using System.Windows;
using System.Windows.Controls;
using FoxOffice.Core;

namespace FoxOffice.App;

public sealed class TemplateWindow : Window
{
    public TemplateWindow(Action<EditorTab> open)
    {
        Title = "模板中心"; Width = 580; Height = 420; var list = new ListBox { Margin = new Thickness(16), DisplayMemberPath = "Name" }; var templates = new[]
        {
            new TemplateItem("会议纪要", EditorKind.Text, "# 会议纪要\n\n日期：\n参会人：\n\n## 决议\n\n## 待办事项\n- [ ] 负责人 / 截止日期 / 事项\n"),
            new TemplateItem("项目计划", EditorKind.Spreadsheet, "任务,负责人,开始日期,截止日期,状态,风险\n需求确认,,,,未开始,\n开发与测试,,,,未开始,\n发布验收,,,,未开始,\n"),
            new TemplateItem("安全发布检查单", EditorKind.Text, "# 发布检查单\n\n- [ ] 依赖版本与哈希已锁定\n- [ ] 自动化测试全部通过\n- [ ] 签名与校验值已生成\n- [ ] 备份和回滚方案已验证\n- [ ] 敏感信息扫描完成\n"),
            new TemplateItem("产品提案", EditorKind.Presentation, new PresentationDeck().Serialize())
        }; list.ItemsSource = templates; var create = new Button { Content = "使用模板", Margin = new Thickness(16), HorizontalAlignment = HorizontalAlignment.Right }; var panel = new DockPanel(); DockPanel.SetDock(create, Dock.Bottom); panel.Children.Add(create); panel.Children.Add(list); create.Click += (_, _) => { if (list.SelectedItem is not TemplateItem t) return; open(EditorTab.FromContent(t.Kind, t.Content)); Close(); }; list.MouseDoubleClick += (_, _) => create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Content = panel;
    }
    private sealed record TemplateItem(string Name, EditorKind Kind, string Content);
}
