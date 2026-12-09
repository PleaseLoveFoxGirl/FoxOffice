# 更新记录

## 0.5.0

- 新增 Avalonia 跨平台 FoxSuite 单体界面，保留 FoxOffice.Core 与 foxoffice CLI 兼容入口。
- 接入真实 PQSeal、FoxLedger CLI、FoxBlock／FoxVault、RSA-PSS、PDF、隐私历史和通用二进制检查。
- 修复表格公式被显示值覆盖、后台线程访问界面状态及 OOXML 新副本意外覆盖问题。
- FoxLedger 补齐真实 CLI、密钥确认、证明流程和负向集成测试。
- 新增可重复 Linux 自包含打包脚本、无头界面测试及明确投产边界。

## 0.2.0

- 新增固定尺寸 `.foxblock` 泛格式认证加密容器。
- 支持当前编辑标签直接加入安全块，类型迟绑定，重新保存时落定。
- 新增 RSA-PSS 规范布局签名：绑定相对偏移、对齐和内容哈希，不绑定绝对地址。
- 新增红章／黑字叠印 alpha 与光密度模型分析，明确不可判定和法律边界。
- 新增 F11 专注展示模式，Esc 退出；不实施全局输入锁或隐蔽截屏。
- 自动化测试增至 15 项；Windows Server 2025 实机启动通过。

## 0.1.0

- 首个 WPF 多标签、多窗口版本。
- DOCX／XLSX、CSV、TXT、FODECK、PQSeal、FoxLedger、RSA 签名、文件校验、元数据清理、格式转换、文档对比和模板中心。
