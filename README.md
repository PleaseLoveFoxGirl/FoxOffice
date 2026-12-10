# FoxSuite 0.6.0

FoxSuite 将结构化办公、PDF、认证加密容器、混合后量子封装、签名与摘要、二进制静态检查、可验证审计、本地隐私维护和网络隔离入口整合为一个单体项目。

## 当前主线

- `src/FoxSuite.App`：Avalonia 跨平台桌面界面，包含工作台、办公、PDF、FoxBlock／FoxVault、PQSeal、VeraCryFox、FOXENC2、随机与密钥、系统字体、签名、XYZ 检查、FoxLedger、隐私历史与 FoxGate 页面。
- `src/FoxOffice.Core`：办公、安全与本地索引核心；命名空间保持兼容。
- `src/FoxOffice.Cli`：跨平台 `foxoffice` 命令行，新增 `scan-xyz`、`encrypt`、`decrypt`、`random`、`uuid`、`password`、`key-generate`、`sign`、`verify`。
- `src/FoxOffice.App`：旧 Windows WPF 参考界面，不再是跨平台主线。
- `components/PQSeal`、`components/FoxLedger`、`components/FoxGate`：统一维护的原生组件。
- `components/VeraCryFox`：上游 Lifox C 引擎；`components/FoxEntropy`：OS CSPRNG 与可选 x86 RDRAND 异或混合适配器。

缺失的外部工具会在工作台明确显示，不会被伪装为可用。界面所有输出默认写入新副本并拒绝覆盖；密码不持久化，也不进入外部工具命令行参数。

## 功能范围

### 办公与 PDF

- TXT、Markdown、JSON、XML、HTML、CSV；DOCX／DOTX 正文、XLSX 第一张工作表、PPTX／FODECK 标题与正文；可指定系统字体。
- DOC／DOT 通过明确配置的 LibreOffice 转换为 DOCX 后读取或另存；没有转换器时明确报不可用，不伪装成原生支持。
- 表格保留公式原文并单独显示结果，支持引用、区域、IF 短路和常用函数；后台重算带过期结果防护。
- PDF 信息、文本、合并、抽页、旋转、水印、页码与密码保护。
- Core／CLI 另保留元数据与批注清理、修订处理、邮件合并、透视、全文索引、Brotli 历史链和恢复、SMTP 发送、深度归档等既有功能。

当前 Office 是结构化内容编辑器，不是完整 Word／Excel／PowerPoint 排版引擎。复杂样式、图表、宏、任意 PDF 对象编辑、OCR 与完整高保真往返尚未完成。

### 二进制与安全

- 通用流式 SHA-256／SHA-512、Shannon 熵、PE／ELF／Mach-O 等文件头识别及限量 ASCII／UTF-16LE 字符串提取。
- XYZ 文件与流静态扫描：X=字节／指令与 shellcode 启发式，Y=ZIP／OOXML 嵌套、宏、外部关系、嵌入对象与历史层，Z=Authenticode 与可选 ClamAV。
- FOXENC2：64 字节认证头、PBKDF2-HMAC-SHA256 600k、AES-256-GCM 分块；认证块序号、结束标志和明文长度，完整验证后才提交输出。
- VeraCryFox `.vcfvolume`：Lifox AEAD、加密清单与 ZIP payload、逐条 SHA-256，支持面板挂载、导入、提取和另存新卷。
- FoxBlock：固定桶、PBKDF2-HMAC-SHA256、AES-256-GCM、可选 RSA-PSS 布局签名。
- FoxVault：固定双区域、随机数据密钥、加密包裹密钥与原子更新。
- PQSeal：X25519＋ML-KEM-768、HKDF-SHA256、AES-256-GCM 分块认证加密，scrypt 私钥保护。
- RSA-3072、ECDSA P-256／P-384、Ed25519 密钥及分离签名／验签；FOXKEY 私钥使用 PBKDF2 600k 与 AES-256-GCM 保护。Twofish256 仅生成 256 位对称密钥。
- 随机字节、Base32／Base64／Base64Url、密码、UUIDv4；自定义 `FOX-B128/7` 是 7 位二进制分组而非通用文本标准，界面和 CLI 输出其 HEX。
- X.509 使用系统根证书链，可选在线整链吊销检查；证书公钥支持 RSA-PSS 和 ECDSA 分离验签。
- Windows 系统完整字体以只读目录清单提供，应用不复制、不再分发专有字体，也不提供删除操作；内嵌 Inter 仍随 Avalonia 提供。
- FoxLedger：Ed25519 签名检查点、哈希链、Merkle 包含与一致性证明。
- FoxGate：界面仅提供静态诊断和命令预览，不自动安装规则或断网。

静态特征、高熵或签名有效都不等于恶意判定、现实身份可信或系统信任结论；ClamAV 未命中不等于安全，吊销不可用时不得声称已完成吊销检查。FoxVault 与 VeraCryFox 研究卷都不是 VeraCrypt 驱动器或操作系统挂载文件系统。RDRAND 仅与 OS CSPRNG 异或混合，不单独作为密钥来源，也不声称已通过物理熵认证。所有安全模块均未经过独立安全审计、形式化验证或合规认证。

## Windows 成品

解压后运行 `FoxSuite.exe`；根目录 `foxoffice.cmd` 调用随包 CLI。`tools/lifox.dll` 与 `tools/foxentropy.dll` 必须保持随包目录结构。Windows 包不要求安装 .NET 运行时。

```powershell
.\FoxSuite.exe
.\foxoffice.cmd --version
.\foxoffice.cmd scan-xyz .\FoxSuite.exe
```

LibreOffice 与 ClamAV 是可选外部依赖，分别通过 `FOXSUITE_LIBREOFFICE`、`FOXSUITE_CLAMSCAN` 或标准安装位置配置。本包不包含 Windows 专有字体、VeraCrypt 驱动、LibreOffice 或 ClamAV。

## Linux 成品

解压后保持目录结构，运行：

```bash
./FoxSuite
./foxoffice --version
./foxoffice scan FILE
```

`tools/pqseal` 依赖系统 OpenSSL 3 的 `libcrypto.so.3`；FoxLedger 为独立 Go 可执行文件。桌面运行还需要常规 X11／图形运行库。工具路径可用 `FOXSUITE_TOOLS`、`FOXSUITE_PQSEAL`、`FOXSUITE_FOXLEDGER` 覆盖；旧 `FOXOFFICE_TOOLS` 仍兼容。

## 构建与验收

要求 .NET 10 SDK、Go、CMake／Ninja、C11 编译器及 OpenSSL 3 开发文件。

```bash
dotnet restore FoxSuite.slnx
bash scripts/build-native.sh
dotnet test tests/FoxOffice.Tests/FoxOffice.Tests.csproj -c Release
dotnet test tests/FoxSuite.UiTests/FoxSuite.UiTests.csproj -c Release
dotnet build FoxSuite.slnx -c Release
bash tests/cli-roundtrip.sh

(cd components/FoxLedger && go test ./... && go test -race ./... && go vet ./...)
bash components/FoxLedger/tests/cli_roundtrip.sh

cd components/PQSeal
bash ./scripts/bootstrap.sh
```

PQSeal 的 liboqs 固定为提交 `94b421ebb82405c843dba4e9aa521a56ee5a333d`。网络受限时可先自行准备该提交的最小静态构建，再按组件 README 指定 `OQS_ROOT`。

生成 Linux x64 自包含目录和压缩包：

```bash
PQSEAL_BIN=/path/to/pqseal bash scripts/package-linux.sh /desired/output/FoxSuite-0.6.0-linux-x64
```

脚本重新发布 Avalonia 应用和 CLI、构建 FoxLedger、复制工具与说明，并检查版本、动态依赖、CLI 静态扫描及组件启动。它拒绝覆盖已有目录或归档。

Windows 使用 `scripts/build-native.ps1` 构建 Lifox／FoxEntropy，再运行 `scripts/package-windows.ps1 -OutputDir <新目录>` 生成 win-x64 自包含 ZIP；脚本会执行版本和 CLI 冒烟检查，并拒绝覆盖。

## 已执行与待验收

本次 Windows 验收：Core 71／71、Avalonia 无头界面 6／6、解决方案构建 0 警告／0 错误；自包含包 CLI 13 项端到端检查通过，包括随机编码、Ed25519 生成／签名／正负验签、XYZ 与 FOXENC2 往返；真实交互会话逐页调用 14／14 个导航页面，应用保持响应并正常退出。

本次未实机验证 DOC／DOT 的 LibreOffice 转换和 ClamAV 真实特征扫描，因为构建机未安装这两项可选依赖；缺失依赖路径必须明确报告，不能描述为已转换或已杀毒。仍待完成：PQSeal Windows 可执行成品、FoxGate BPF／WFP 隔离环境复验、完整 Office 高保真编辑及独立安全审计。不要把远程生产机作为 FoxGate 首次测试对象；没有带外控制台时，错误防火墙规则可能永久切断远程访问。

许可证为 MIT；第三方组件遵循各自许可证，见 `THIRD_PARTY_NOTICES.md`。
