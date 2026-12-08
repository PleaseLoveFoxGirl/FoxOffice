# FoxOffice 0.2.0

FoxOffice 是一款 Windows 桌面安全办公套件原型，将文档、表格、演示、文件加密、数字签名、可验证审计与常用文档工具放入多标签、多窗口界面。它不是把菜单做成截图的演示程序：核心格式转换、密码学操作、签名验证、元数据清理和外部安全组件调用均有真实实现。

## 功能

- 文档：TXT、Markdown、JSON、XML、HTML、DOCX 的读取与保存；DOCX 支持正文段落，不保留复杂样式。
- 表格：CSV、XLSX 第一张工作表；编辑、增删行列由 WPF 表格控件完成；XLSX 写出为内联字符串。
- 演示：原生 `.fodeck` JSON 格式，支持多页标题与正文编辑。
- 工作方式：多标签、独立窗口、标签拆分、拖放打开、最近文件、模板中心、打印、自动恢复写入、深色主题设置。
- FoxBlock：1/4/16/64/256 MiB 固定尺寸泛格式安全块；AES-256-GCM 认证加密、随机填充、迟绑定类型、4096 相对偏移对齐及 RSA-PSS 布局签名；可直接把当前编辑标签加入安全块。
- PQSeal：X25519 + ML-KEM-768 混合密钥建立、HKDF-SHA256、AES-256-GCM 分块文件加密；图形化密钥生成、加密、解密和批量加密。
- FoxLedger：Ed25519 签名检查点、哈希链和 Merkle 证明；图形化初始化、签名追加和验证。
- RSA 数字签名：RSA-3072、SHA-256、RSA-PSS 分离签名与验证；私钥使用 AES-256-CBC 的加密 PKCS#8 PEM，PBES2 迭代 600,000 次。
- 文件校验：流式 SHA-256 / SHA-512 计算和期望值比较。
- 元数据清理：为 DOCX/XLSX/PPTX 创建副本，移除包属性和自定义属性，不覆盖原文件。
- 格式转换：TXT ↔ DOCX、CSV ↔ XLSX。
- 文档对比：TXT/DOCX 行级 LCS 对比；最大 400 万个动态规划单元，超限明确拒绝而不是耗尽内存。
- 叠印统计：从纸张、红章、黑字和叠印四个 ROI 拟合 alpha 合成与光密度模型；结果明确区分“统计倾向”和“无法判断”，不作法律真伪结论。
- 专注展示：F11 全屏置顶、Esc 退出；不实施系统级键鼠锁或隐蔽屏幕监控。

详细安全原理与边界见 [FoxBlock 与叠印分析](docs/SECURITY_BLOCK.md)。

## 运行

发布包面向 64 位 Windows 10/11（Windows Server 2025 亦可），自包含 .NET 10 运行时，无需另装开发环境。

1. 解压整个目录，不要只复制主程序。
2. 保持 `FoxOffice.exe` 与 `tools/pqseal.exe`、`tools/foxledger.exe` 的相对位置。
3. 启动 `FoxOffice.exe`；可直接拖入办公文件。

`FOXOFFICE_TOOLS` 环境变量可覆盖安全组件目录。密码仅通过子进程标准输入传递，不进入命令行；参数通过 .NET `ArgumentList` 传递，不经过 shell 拼接。安全工具运行超过两分钟会被终止，标准输出/错误有大小限制。

## 从源码构建

需要 .NET 10 SDK。Windows 上：

```powershell
dotnet restore FoxOffice.slnx
dotnet test tests/FoxOffice.Tests/FoxOffice.Tests.csproj -c Release
dotnet build src/FoxOffice.App/FoxOffice.App.csproj -c Release
```

Linux 可交叉编译 WPF（项目启用了 `EnableWindowsTargeting`），但 WPF 界面仍需在 Windows 上运行。将已验证的 `pqseal.exe`、`foxledger.exe` 放入 `src/FoxOffice.App/tools` 后，构建系统会自动带入输出目录。

## 测试与已知边界

当前自动化覆盖 CSV 引号/Unicode/多行字段、非法 CSV、原子写入与备份、演示模型、DOCX/XLSX 往返、RSA 签名及篡改拒绝、禁止覆盖、哈希、元数据清理、行级对比、FoxBlock 固定尺寸/错误密码/密文篡改/布局验签/迟绑定保存、叠印模型和缺失安全组件处理。共 15 项测试通过。PQSeal 另有 Linux 全量篡改/截断/尾随/重排测试；PQSeal 与 FoxLedger 均已在 Windows Server 2025 实机完成密钥生成及原生加解密/审计验证工作流。FoxLedger 另通过 Linux 竞态测试。

这是 0.2 原型，不是完整 Microsoft Office/WPS 替代品：

- DOCX/XLSX 转换以文本和单元格值为主，不是高保真排版、公式或宏引擎。
- 暂不兼容 PPTX 编辑、PDF 编辑、宏、协作云文档和插件市场。
- 连续固定内存仅用于 FoxBlock 安全暂存和写盘；WPF/OOXML 的常规托管对象仍存在，不能声称消除全部内存分布特征或抵御进程转储。
- 元数据清理不是取证级隐私擦除，不能承诺清除批注、修订、图片 EXIF 或嵌入对象中的全部信息。
- RSA 签名有效仅证明文件与签名及所持公钥匹配，不等于签名者现实身份可信，也不能识别图片印章的法律真伪。
- 当前发布未经过独立安全审计、形式化验证或合规认证；没有“绝对安全”的承诺。
- .NET 密码字符串与 WPF PasswordBox 存在托管内存生命周期限制；高价值密钥仍建议使用硬件密钥或独立密码管理器。

## 架构

`FoxOffice.Core` 包含格式、密码学、原子文件和进程隔离逻辑；`FoxOffice.App` 只负责 WPF 界面与交互。安全工具独立进程运行，主界面不加载原生密码库。详细算法和威胁模型见随源码提供的 PQSeal、FoxLedger 项目文档。

许可证：MIT。第三方组件遵循各自许可证。
