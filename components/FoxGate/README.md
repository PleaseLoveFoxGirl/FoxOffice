# FoxGate 0.1

FoxGate 是可选的应用网络隔离组件。Windows 使用系统 Windows Filtering Platform 持久规则；Linux 使用 cgroup v2 eBPF 内核对指定 cgroup 的 ingress/egress 数据包直接丢弃。默认构建和检查不会安装或启用任何断网规则。

## Windows（WFP）

需要 Windows PowerShell 5.1+、NetSecurity 模块及管理员权限。保持 Windows Defender Firewall 服务启用。

```powershell
# 先预览，不写规则
.\windows\FoxGate.ps1 -Action Install -Program 'C:\FoxOffice\FoxOffice.exe' -WhatIf
# 显式安装两个持久阻断规则
.\windows\FoxGate.ps1 -Action Install -Program 'C:\FoxOffice\FoxOffice.exe'
.\windows\FoxGate.ps1 -Action Status -Program 'C:\FoxOffice\FoxOffice.exe'
.\windows\FoxGate.ps1 -Action Remove -Program 'C:\FoxOffice\FoxOffice.exe'
```

规则按规范化绝对路径的 SHA-256 前缀命名，安装幂等，移除只匹配本程序生成的两个名称。Windows 的 Block 规则优先于 Allow；规则由系统防火墙在启动阶段加载，不需要 FoxOffice 或第三方服务常驻。没有自制 `.sys`，因此不引入未签名驱动、内核内存破坏或自定义 callout 的蓝屏面。

边界：修改或替换 exe 路径、以其他可执行文件代理流量、利用已有允许的系统服务或内核代理都不在该路径规则之外自动受控。规则不加密流量，也不审计内容。

## Linux（cgroup v2 eBPF）

依赖 clang、LLVM binutils、bpftool、bash、runuser、已挂载的 unified cgroup v2 与 bpffs。内核必须允许对应 cgroup skb hooks；某些 VPS 的定制内核不可用。

```bash
cd linux
make check
sudo make install
sudo /usr/local/sbin/foxgate install
sudo /usr/local/sbin/foxgate status
# 在进入 cgroup 后 exec，确保新 socket 归属于隔离 cgroup
sudo /usr/local/sbin/foxgate run /usr/local/bin/foxoffice --help
sudo /usr/local/sbin/foxgate remove
```

`run` 以 root 进入 cgroup，再切回调用 `sudo` 的原用户；不能把它当普通用户的免密提权工具。先进入 cgroup 再 exec 是必要条件：把已有进程移入 cgroup 不一定改变既有 socket 的 cgroup 归属。cgroup 后代继承隔离，ingress 与 egress 均返回 0，DNS、TCP、UDP 和回环 IP 包同样被丢弃。

确认有带外控制台后再安装启动单元：

```bash
sudo make install-service
sudo systemctl daemon-reload
sudo systemctl enable --now foxgate.service
```

eBPF 只覆盖 IP 数据包，不阻止文件、剪贴板、打印、共享内存、UNIX domain socket、DBus、信号或恶意用户直接操作其他进程。它不识别“秘密”，只执行隔离。若需要进程间 IPC 也受限，应另外配置 IPC namespace、服务和最小权限账户。

## 安全与验收

- 默认只做编译、语法和静态规则检查；不对当前云主机执行安装或断网。
- GitHub Actions 编译真实 BPF ELF 并校验两个 section；Windows 解析脚本并运行 Status/WhatIf。
- 首次实机必须在有带外恢复能力的测试机验证：安装前连接基线、安装后 IPv4/IPv6/回环失败、移除后恢复、重启后规则仍符合预期。
- 不要把远程生产机作为首次测试对象。没有带外控制台时，一条错误防火墙规则可能永久失去远程访问。

## 许可证

项目脚本与 C 源码采用 MIT。BPF 对象声明 GPL 许可证字符串以满足内核生态约定；clang、bpftool、Windows WFP 和系统工具均不是 FoxGate 自研成果。
