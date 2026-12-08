# 第三方组件声明

FoxOffice 自身源码采用 MIT 许可证。以下依赖不被声明为 FoxOffice 自研成果：

- DocumentFormat.OpenXml 3.3.0：MIT；.NET Foundation and Contributors。
- PDFsharp 6.2.4：MIT；empira Software GmbH。许可证按实际 v6.2.4 标签及 NuGet 元数据保存，未采用主分支后续 AGPL/商业双授权版本。
- UglyToad.PdfPig 1.7.0-custom-5：Apache-2.0；完整许可证及 PDFBox、FontBox、Adobe AFM/CMap 声明见 `licenses/PdfPig-LICENSE.txt`。
- MailKit 5.0.0 与 MimeKit.Core 5.0.0：MIT；.NET Foundation and Contributors。完整许可证见 `licenses/MailKit-MimeKit-LICENSE.txt`。4.14.x 的已知漏洞版本未采用。
- System.Security.Cryptography.Pkcs 10.0.15：.NET Runtime 组件，MIT。
- .NET 10 运行时及基础库：Microsoft / .NET Foundation，MIT；自包含发布另附运行时自带声明。
- PQSeal 使用 OpenSSL 与 liboqs；FoxLedger 使用 Go 标准库。各自发布物沿用其对应组件许可证。

许可证文本位于 `docs/licenses/`。PDFsharp 6.5.0 曾因运行时许可证检查被排除；项目固定 6.2.4，不通过抑制警告或注入许可证绕过检查。
