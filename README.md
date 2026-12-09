# FoxSuite 0.5.0

FoxSuite 将结构化办公、PDF、认证加密容器、混合后量子封装、签名与摘要、二进制静态检查、可验证审计、本地隐私维护和网络隔离入口整合为一个单体项目。

## 当前主线

- `src/FoxSuite.App`：Avalonia 跨平台桌面界面，包含工作台、办公、PDF、FoxBlock／FoxVault、PQSeal、签名、二进制检查、FoxLedger、隐私历史与 FoxGate 页面。
- `src/FoxOffice.Core`：办公、安全与本地索引核心；命名空间保持兼容。
- `src/FoxOffice.Cli`：跨平台 `foxoffice` 命令行，保留既有命令并新增 `scan`。
- `src/FoxOffice.App`：旧 Windows WPF 参考界面，不再是跨平台主线。
- `components/PQSeal`、`components/FoxLedger`、`components/FoxGate`：统一维护的原生组件。

缺失的外部工具会在工作台明确显示，不会被伪装为可用。界面所有输出默认写入新副本并拒绝覆盖；密码不持久化，也不进入外部工具命令行参数。

## 功能范围

### 办公与 PDF

- TXT、Markdown、JSON、XML、HTML、CSV；DOCX 正文、XLSX 第一张工作表、PPTX／FODECK 标题与正文。
- 表格保留公式原文并单独显示结果，支持引用、区域、IF 短路和常用函数；后台重算带过期结果防护。
- PDF 信息、文本、合并、抽页、旋转、水印、页码与密码保护。
- Core／CLI 另保留元数据与批注清理、修订处理、邮件合并、透视、全文索引、Brotli 历史链和恢复、SMTP 发送、深度归档等既有功能。

当前 Office 是结构化内容编辑器，不是完整 Word／Excel／PowerPoint 排版引擎。复杂样式、图表、宏、任意 PDF 对象编辑、OCR 与完整高保真往返尚未完成。

### 二进制与安全

- 通用流式 SHA-256／SHA-512、Shannon 熵、PE／ELF／Mach-O 等文件头识别及限量 ASCII／UTF-16LE 字符串提取。
- FoxBlock：固定桶、PBKDF2-HMAC-SHA256、AES-256-GCM、可选 RSA-PSS 布局签名。
- FoxVault：固定双区域、随机数据密钥、加密包裹密钥与原子更新。
- PQSeal：X25519＋ML-KEM-768、HKDF-SHA256、AES-256-GCM 分块认证加密，scrypt 私钥保护。
- RSA-3072 密钥生成、RSA-PSS／SHA-256 分离签名与验签。
- FoxLedger：Ed25519 签名检查点、哈希链、Merkle 包含与一致性证明。
- FoxGate：界面仅提供静态诊断和命令预览，不自动安装规则或断网。

静态特征、高熵或签名有效都不等于恶意判定、现实身份可信或系统信任结论。FoxVault 不是 VeraCrypt 挂载卷或隐藏分区。所有安全模块均未经过独立安全审计、形式化验证或合规认证。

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
PQSEAL_BIN=/path/to/pqseal bash scripts/package-linux.sh /desired/output/FoxSuite-0.5.0-linux-x64
```

脚本重新发布 Avalonia 应用和 CLI、构建 FoxLedger、复制工具与说明，并检查版本、动态依赖、CLI 静态扫描及组件启动。它拒绝覆盖已有目录或归档。

## 已执行与待验收

本次本地验收：Core 56／56、Avalonia 无头界面 6／6、解决方案构建 0 警告／0 错误、CLI 端到端 PASS；FoxLedger 单元、竞态、vet 与 CLI 集成 PASS；PQSeal Release ctest 2／2，此前同一源码的 ASan／UBSan ctest 2／2。最终自包含 Linux 成品已实际启动并逐页点击十个导航页面，应用存活且运行日志为空。

仍待完成：Windows 原生 Avalonia 交互复验、PQSeal Windows 可执行成品、FoxGate BPF 工具链编译与隔离测试机实测、Windows WFP 原生复验、完整 Office 高保真编辑、embedding_tls 面板及独立安全审计。不要把远程生产机作为 FoxGate 首次测试对象；没有带外控制台时，错误防火墙规则可能永久切断远程访问。

许可证为 MIT；第三方组件遵循各自许可证，见 `THIRD_PARTY_NOTICES.md`。
