using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using FoxOffice.Core;

namespace FoxSuite.App;

public sealed class DashboardPage : WorkspacePage
{
    private readonly TextBlock diagnostics = Ui.Text("正在检查…", 13, true);

    public DashboardPage(Action<string> navigate)
    {
        var quick = new WrapPanel { ItemSpacing = 12, LineSpacing = 12 };
        quick.Children.Add(QuickCard("办公文档", "正文、工作表公式、演示标题与正文；保存为新副本。", "打开办公工作台", () => navigate("office")));
        quick.Children.Add(QuickCard("二进制检查", "流式 SHA-256／SHA-512、熵、PE／ELF 元数据与限量字符串。", "检查文件", () => navigate("inspector")));
        quick.Children.Add(QuickCard("可验证审计", "Ed25519 签名检查点、Merkle 包含与一致性证明。", "打开审计账本", () => navigate("ledger")));
        var diagnosticCard = Ui.Card("组件诊断", new StackPanel
        {
            Spacing = 10,
            Children =
            {
                diagnostics,
                Ui.Actions(Ui.Button("重新检查", () => { Refresh(); return Task.CompletedTask; }))
            }
        });
        var boundary = Ui.Card("投产边界", Ui.Text(
            "Core 与 CLI 保留原命名空间。DOCX／XLSX／PPTX 当前是结构化文本编辑，不是高保真排版引擎。数字签名有效不等于现实身份可信；静态扫描不等于恶意判定；FoxVault 不是驱动器挂载。所有安全功能尚未经过独立安全审计。", 13, true));
        InitializePage("工作台", "办公与二进制安全共用一套经过测试的本地核心。", Ui.Scroll(new StackPanel
        {
            Children = { quick, diagnosticCard, boundary }
        }));
        Refresh();
    }

    private static Control QuickCard(string title, string description, string action, Action navigate)
    {
        var content = new StackPanel { Spacing = 8, Width = 360 };
        content.Children.Add(Ui.Text(description, 12, true));
        content.Children.Add(Ui.Button(action, () => { navigate(); return Task.CompletedTask; }, true));
        return Ui.Card(title, content);
    }

    private void Refresh()
    {
        string pq = ToolLocator.Find("pqseal") ?? "未安装";
        string ledger = ToolLocator.Find("foxledger") ?? "未安装";
        diagnostics.Text = $"FoxOffice.Core：已连接    系统：{RuntimeInformation.OSDescription}\n" +
                           $"PQSeal：{pq}\nFoxLedger：{ledger}\n" +
                           "FoxGate：仅提供状态／命令预览，不自动修改防火墙。";
        Status.Text = "诊断已刷新；组件缺失不会被伪装为可用。";
    }
}
