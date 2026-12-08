# FoxOffice 0.4.0

FoxOffice 是安全办公套件原型：文档、表格、演示、多标签、多窗口、数字签名、认证加密、可验证审计与跨平台命令行共用一套核心实现。

## 工作台

- 文档：TXT、Markdown、JSON、XML、HTML、DOCX 正文段落；表格：CSV、XLSX 第一张工作表；演示：多页 `.fodeck` 与简化 PPTX 标题/正文。
- 表格公式栏保留原公式并显示计算结果，支持引用、区域、绝对坐标、四则运算、比较、文本连接、IF 短路、SUM/AVERAGE/MIN/MAX/COUNT/ROUND/POWER/SQRT/ABS/LEN/UPPER/LOWER/CONCAT/TEXTJOIN；保存 XLSX 时回写公式而非仅写结果。
- PDF 工作室：信息、文本提取、合并、按页抽取、90° 旋转、斜向水印、页码及密码保护副本；全部输出新文件，默认拒绝覆盖。
- 本地全文检索：TXT/Markdown/CSV/DOCX/XLSX/PPTX/FODECK/PDF，空格分词按 AND 匹配；索引含来源路径、时间、长度和 SHA-256，不跟随目录符号链接。
- 文档隐私清理：DOCX/XLSX/PPTX 标准元数据、Word 批注及 PDF Info/XMP 元数据；只写新副本，不冒充正文或图片内容脱敏。
- 邮件发送：SMTP SSL/STARTTLS、抄送密送、附件和逐收件人结果；密码不持久化、不进入命令行参数，默认强制证书校验。
- 数据透视：CSV/XLSX 分组 Count/Distinct/Sum/Average/Min/Max，确定性排序、数值校验与公式注入中和。
- 版本历史：Brotli 快照、哈希链篡改检测、恢复为新副本；邮件合并：CSV 到 DOCX，支持跨 Run 占位符和格式保留；Word 批注：按原文锚定并保留 Run 格式，支持插入/删除修订的接受或拒绝。
- 多标签、多窗口、标签拆分、拖放打开、最近文件、模板、打印、自动恢复和深色主题。
- 标签左右拖拽显示真实插缝与“插入第 N 页”；悬停生成固定尺寸像素化内容预览，切换或关闭后释放预览引用。
- “窗口 → 二进制与深度观察器”同步当前标签：原始字节、结构令牌、Brotli 压缩层、64 KiB 分块 SHA-256。GUI 的“原始字节”指当前编辑序列化快照；DOCX/XLSX 分别是正文/CSV，不冒充原始 OOXML 包。CLI 的 `depth-create` 则直接读取原文件字节。
- 十六进制视图按 2048 字节分页，不把整个文档转换为巨型字符串；GUI 同步快照上限 16 MiB。
- 镜像、灰度、对比度、斜切投影与光栅深度仅改变观察器预览，不修改文档、安全块或签名状态。斜切投影是二维仿射效果，不冒充三维透视。

## 安全功能

- FoxBlock：1/4/16/64/256 MiB 固定尺寸泛格式安全块；PBKDF2-HMAC-SHA256、AES-256-GCM、随机填充、迟绑定类型、4096 相对偏移对齐和 RSA-PSS 布局签名。
- FoxVault：固定双区域加密容器，每区 1/4/16 MiB；两个独立密码可打开不同文件集合，未使用区域也以认证密文填充。PBKDF2-HMAC-SHA256 600,000 次派生密钥加密密钥，随机数据密钥使用 AES-256-GCM 包裹；区域认证绑定完整头部，条目有独立 SHA-256。GUI 解锁后 5 分钟无操作自动锁定，更新采用临时文件、备份和原子替换。
- 分层入块：把当前快照写成原始数据、结构令牌、Brotli 数据、分块哈希和 JSON 清单五个有序条目；清单绑定原始长度、SHA-256、算法和各层摘要。
- PQSeal：X25519 + ML-KEM-768 混合密钥建立、HKDF-SHA256、AES-256-GCM 分块文件加密。
- FoxLedger：Ed25519 签名检查点、哈希链、Merkle 包含与一致性证明。
- RSA-3072/SHA-256/PSS 分离签名、SHA-256/512 校验、OOXML 元数据清理、TXT↔DOCX、CSV↔XLSX、行级文档对比。
- 红章/黑字四 ROI 叠印统计，只报告模型倾向或无法判断，不作法律真伪结论。
- F11 全屏置顶专注展示，Esc 退出；不实施系统级键鼠锁或隐蔽屏幕监控。

详细边界见 [安全块与叠印分析](docs/SECURITY_BLOCK.md)、[深度归档格式](docs/DEPTH_ARCHIVE.md) 和 [0.4 模块与格式](docs/OFFICE_MODULES.md)。

## Linux / Windows CLI

`FoxOffice.Cli` 使用相同 Core，不接受密码命令行参数。交互输入隐藏密码；自动化通过 `--password-stdin` 从标准输入读取。

```bash
foxoffice block-create --output data.foxblock --bucket 4 --password-stdin file1 file2
foxoffice block-inspect --input data.foxblock --password-stdin --json
foxoffice block-extract --input data.foxblock --output-dir restored --password-stdin
foxoffice depth-create --input file.bin --output depth.foxblock --bucket 64 --password-stdin
foxoffice depth-verify --input depth.foxblock --password-stdin
foxoffice hash --sha512 file.bin
foxoffice vault-create --output data.foxvault --bucket 4 --decoy --password-stdin file1 file2
foxoffice vault-list --input data.foxvault --password-stdin --json
foxoffice pdf-merge --output merged.pdf first.pdf second.pdf
foxoffice pdf-extract --input merged.pdf --output pages.pdf --pages 1,3-5
foxoffice pdf-protect --input merged.pdf --output protected.pdf --password-stdin
foxoffice pptx-create --input deck.fodeck --output deck.pptx
foxoffice formula-calc --input formulas.xlsx --output values.xlsx
foxoffice index-build --root documents --output documents.foxindex
foxoffice index-search --index documents.foxindex --query 'contract audit' --json
```

`depth-create` 单个原始文件上限 64 MiB；桶必须能同时容纳原始层和压缩层。CLI 在分配缓冲前检查条目数、对齐后容量和单文件上限，读取失败会清零临时缓冲。

## 运行与构建

Windows 包自包含 .NET 10，解压后运行 `FoxOffice.exe`，保留 `tools/pqseal.exe` 和 `tools/foxledger.exe`。`FOXOFFICE_TOOLS` 可覆盖组件目录。

```powershell
dotnet restore FoxOffice.slnx
dotnet test tests/FoxOffice.Tests/FoxOffice.Tests.csproj -c Release
dotnet build FoxOffice.slnx -c Release
dotnet publish src/FoxOffice.Cli/FoxOffice.Cli.csproj -c Release -r linux-x64 --self-contained true
```

Linux 可原生运行 Core、Tests 和 CLI，也可交叉编译 WPF；Linux GUI 尚未提供。Windows GUI 的密码经子进程标准输入传递，外部工具参数使用 `ArgumentList`，并设超时与输出限制。

重复集成验收：

```bash
tests/cli-roundtrip.sh
```

```powershell
# 仅在隔离的 Windows 交互测试会话运行
powershell -ExecutionPolicy Bypass -File tests/gui-smoke.ps1 -AppPath C:\FoxOffice\FoxOffice.exe -OutputDir C:\FoxOfficeSmoke
```

## 测试和边界

当前 51 项核心测试通过，覆盖 CSV/OOXML、PPTX 与公式保留、原子写入、演示、RSA、哈希、元数据、对比、FoxBlock、FoxVault 双配置/篡改/更新、公式计算与错误/循环引用、PDF 合并/抽取/旋转/加密、索引持久化与符号链接边界、历史链、邮件合并、批注锚定和修订处理、元数据/批注/PDF 隐私清理、SMTP 本机认证收发与附件、透视聚合与公式注入中和、PDF 水印与页码，以及四层归档往返和逐层篡改拒绝。Linux 原生 CLI 端到端脚本另验证保险库双密码、公式、PPTX、PDF、索引、历史恢复、邮件合并、批注和错误密码拒绝。0.3 的 Windows GUI 拖排、观察器与五层入块验收证据保留；0.4 新窗口尚待 Windows 交互复验。

- DOCX/XLSX/PPTX 以正文、单元格和标题/正文为主；复杂排版、样式、图表、宏与完整 Office 高保真编辑仍未完成。PPTX/PDF 不是全功能视觉编辑器，PDF 无 OCR 和任意对象编辑。
- FoxVault 不是 VeraCrypt 驱动器挂载或隐藏分区；双区域设计不承诺对容器存在、容量、访问时序的不可见性，也不能替代操作系统的防转储与防冷启动保护。
- 实时云协作、插件市场、复杂 Word 修订（移动/属性）、完整 Office 高保真和 Linux GUI 尚未完成。
- 连续固定内存只保护 FoxBlock 与观察快照的特定缓冲；WPF、OOXML、字符串和临时预览位图仍存在，不能抵御进程转储或声称消除全部内存特征。
- 像素化/镜像等是临时视图，不是隐写签名、内容加密或屏幕防泄漏。关闭时释放引用，但托管 GC 与 GPU/显示副本不受固定缓冲清零保证。
- 固定桶隐藏精确长度和条目数量，不隐藏容量档、文件存在、访问时序或备份。
- 数字签名有效不等于现实身份可信；扫描印章统计不等于司法鉴定。
- 尚未经过独立安全审计、形式化验证或合规认证，不承诺“绝对安全”。

架构：`FoxOffice.Core` 为跨平台核心，`FoxOffice.App` 为 WPF，`FoxOffice.Cli` 为跨平台命令行。许可证 MIT，第三方组件遵循各自许可证。
