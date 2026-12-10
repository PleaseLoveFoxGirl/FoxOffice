# 第三方组件

FoxSuite 0.6.0 使用下列主要组件；传递依赖以其上游包清单为准。版本号描述本项目构建输入，不表示上游审计或背书 FoxSuite。

- .NET 10 与 WPF：MIT，https://github.com/dotnet/runtime
- Avalonia 11.3.23、Avalonia.Controls.DataGrid 11.3.13：MIT，https://github.com/AvaloniaUI/Avalonia
- Inter 字体：SIL Open Font License 1.1，https://github.com/rsms/inter
- Open XML SDK 3.3.0：MIT，https://github.com/dotnet/Open-XML-SDK
- NSec.Cryptography 26.4.0：MIT，https://github.com/ektrah/nsec
- VeraCryFox Lifox，上游提交 `2c4902a2e7161652d46e7e2c9778eef066a0857a`：GPL-2.0-only，https://github.com/PleaseLoveFoxGirl/VeraCryFox 。源码保留于 `components/VeraCryFox/`，许可证见 `licenses/VeraCryFox-LICENSE.txt`。
- PDFsharp 6.2.4：MIT，https://github.com/empira/PDFsharp
- UglyToad.PdfPig 1.7.0-custom-5：Apache-2.0，https://github.com/UglyToad/PdfPig
- MailKit 5.0.0：MIT，https://github.com/jstedfast/MailKit
- System.Security.Cryptography.Pkcs 10.0.15：MIT，https://github.com/dotnet/runtime
- SkiaSharp 2.88.9、HarfBuzzSharp 8.3.1.1 及本机原生依赖：MIT 与各原生库附带许可，https://github.com/mono/SkiaSharp
- MicroCom.Runtime 0.11.0、Tmds.DBus.Protocol 0.21.3：MIT，分别遵循其 NuGet 包版权说明。
- xUnit、Microsoft.NET.Test.Sdk、Avalonia.Headless.XUnit：仅用于测试，分别遵循各自上游许可证。
- OpenSSL 3.x：Apache-2.0，https://github.com/openssl/openssl 。Linux PQSeal 动态使用系统 `libcrypto.so.3`，不固定宣称某个补丁版本。
- liboqs 0.14.0，固定提交 `94b421ebb82405c843dba4e9aa521a56ee5a333d`：MIT，https://github.com/open-quantum-safe/liboqs
- Go 运行时及 `golang.org/x/crypto`、`golang.org/x/term`、`golang.org/x/sys`：BSD-3-Clause，https://go.dev/LICENSE

发布包应在 `licenses/` 保留随包运行组件的版权和许可文本。各组件不表示其上游审计了 FoxSuite。
