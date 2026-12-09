# FoxLedger

FoxOffice 的可验证审计底座，也可独立作为 CLI/Go 库使用。它提供追加式哈希链、Ed25519 签名检查点、Merkle 包含证明与跨检查点一致性证明。

## 核心保证

- 每条记录绑定序号、Unix 时间、前一条记录哈希和最多 4 MiB 的负载。
- Merkle 叶使用 `SHA256(0x00 || recordHash)`，内部节点使用 `SHA256(0x01 || left || right)`。
- 检查点签名覆盖日志大小、Merkle 根和头记录哈希；验签必须提供外部可信公钥。
- 包含证明证明指定记录位于签名树的指定位置。
- 一致性证明利用旧头记录在新树中的包含证明；旧头记录又通过哈希链绑定整个旧前缀。
- 写入使用进程锁、文件 `fsync` 和原子检查点替换。崩溃后存在未签名后缀时，验证明确分别报告记录总数与签名大小。
- 私钥由 scrypt＋AES-256-GCM 保护，密码通过无回显终端或文件描述符输入。

## 使用

```sh
go build -trimpath -o foxledger ./cmd/foxledger

printf '%s\n' "$KEY_PASSWORD" | ./foxledger keygen --passphrase-fd 0 audit-key
./foxledger init --dir audit-log --public audit-key.pub
printf '%s\n' "$KEY_PASSWORD" | ./foxledger append --dir audit-log \
  --private audit-key.sec --payload 'release created' --passphrase-fd 0
./foxledger verify --dir audit-log --public audit-key.pub
./foxledger prove --dir audit-log --public audit-key.pub --index 0 --output inclusion.json
./foxledger verify-proof --public audit-key.pub --proof inclusion.json
```

将旧 `checkpoint.json` 保存后，可生成并验证新旧状态的一致性证明：

```sh
./foxledger consistency --dir audit-log --public audit-key.pub \
  --old old-checkpoint.json --output consistency.json
./foxledger verify-consistency --public audit-key.pub --proof consistency.json
```

## 验证

```sh
go test ./...
go test -race ./...
go vet ./...
```

已实际覆盖 1–128 条记录的每个 Merkle 位置、错误根/短路径、空日志、签名日志、包含与一致性证明、证明篡改、错误密码、未签名后缀、历史记录篡改和 10 个并发写入者；另执行了真实 CLI 密钥生成、追加、验证及两类证明流程。

## 边界

- 这是签名透明日志，不是区块链或多写者共识系统。签名者仍能创建分叉视图，防分叉需要外部见证/ gossip。
- 当前加载和签名复杂度随记录数线性增长，内存保存当前日志；后续将增加增量 Merkle frontier 与分片。
- Linux 使用 `flock`，Windows 使用 `LockFileEx` 与 `MoveFileEx`；不承诺 NFS 或 SMB 网络文件系统的锁与原子替换语义。Windows 标准输入密码读取和原生 CLI 工作流已验证，任意非零文件描述符输入仍仅支持 Linux `/proc/self/fd`。
- 证明格式是本项目自定义格式，不冒充 RFC 6962 兼容。
- 未经独立安全审计；Go 字符串与运行时内存不承诺完全擦除。

许可：MIT。
