# Csaver 便携版图形界面

Csaver 是一款原生 Windows 10/11 桌面应用，用于将配置的目录迁移到其他 NTFS 卷，并在原路径创建经过验证的目录联接（Junction）。它提供迁移预览、事务式迁移与修复、基于审计记录的回滚、配置编辑、历史记录导入以及只读隔离区查看功能。

## 主要特性

- 原生 .NET 10 WPF 图形界面，支持 English 和简体中文，并可选择浅色、深色或跟随 Windows 的主题；两项设置在重启后保留。
- 面向 `win-x64` 的自包含单文件 `Csaver.exe`，无需安装 .NET 运行时。
- 不调用 PowerShell、`cmd` 或 `robocopy`。
- 页面包括：迁移（解释配置、预览、运行与恢复）、配置（文件夹选择器、Guard 选择器与 JSON 视图）、修复、历史记录（回滚）、隔离区、日志和设置。
- 支持选择单个任务或应用程序分组。
- 提供列表加详情的配置编辑器；“高级”区域包含任务 ID、分组、禁用、Guard、受信任链接和通配符源路径。“JSON”视图以文本形式显示整个配置；“应用”把文本载入编辑器，只有“验证并保存”才会写入文件。
- 支持导入兼容的历史迁移清单和 journal。
- 迁移、修复和回滚使用事务 journal、快照验证和源目录暂存机制。
- 不会直接删除回滚前的原目标目录，而是将其保留在隔离区。

## 安全说明

- 预览命令不会修改迁移路径，也不会创建迁移 journal 或 manifest。
- 保存或执行前，会检查配置字段类型、重复任务标识、Guard 正则表达式和路径安全性。
- 运行修改操作时，Csaver 会请求管理员权限，并启动同一个 EXE 的 worker 模式。
- 提权 worker 会重新加载配置，并独立检查路径、卷格式、重解析点、进程占用和宽泛根目录确认状态。
- 只有目标与配置目标完全匹配的 Junction 才会被视为健康联接。
- 创建 Junction 前，源目录会先移动到同卷暂存目录；只有联接验证成功后才会清理暂存目录。
- 目标目录中原有、但源目录没有的文件会被保留，迁移过程不会删除它们。
- Tencent、Google 和 kingsoft 等宽泛根目录需要单独确认，因为其中可能包含无关应用或个人数据。
- 首个版本不提供隔离区清理功能，保留的数据可用于恢复和审查。

## 使用方法

1. 将发布 ZIP 解压到可写目录。
2. 启动 `Csaver.exe`。首次运行会在 EXE 同级创建以下目录：

   ```text
   config\\
     migration-tasks.json
   data\\
     history\\
     imports\\
   logs\\
   ```

3. 打开“设置”选择语言（English 或简体中文）和主题（跟随 Windows、浅色或深色）；两项设置在重启后保留。
4. 打开“配置”页面，检查或编辑 `migration-tasks.json`。用“添加文件夹…”添加任务，用“选择文件夹…”修改路径，并在“高级”中设置任务 ID、分组、禁用、Guard、受信任链接和通配符源路径。
5. 在“迁移”页面勾选任务，先点击“解释配置”查看解析后的路径和警告（不修改文件），再点击“预览迁移”。关闭 Guard 匹配的相关应用程序。
6. 点击“运行迁移”并批准 UAC 请求。若联接指向别处，或数据仍在普通文件夹中，请使用“修复”：先“预览修复”，再“运行修复”。
7. 在“历史记录”页面检查每条记录的源目录、目标目录、时间、状态、文件数量、大小、journal 和回滚资格。勾选“可以回滚”可列出符合条件的迁移，然后对所选记录执行“预览回滚”或“运行回滚”。
8. 回滚完成后，可在“隔离区”页面查看保留的原目标目录，并在“日志”页面打开工作进程日志。

如果提示目录不可写，请将整个 Csaver 文件夹移动到用户可写的位置。不要直接从 ZIP 压缩包内运行，也不要将它放在 `Program Files` 等受保护目录中。

## 配置文件

默认配置位于：

```text
config\\migration-tasks.json
```

支持以下两种顶层格式：

```json
[
  {
    "TaskId": "example",
    "Group": "Example",
    "Root": "Home",
    "Rel": ".example",
    "Guard": "example"
  }
]
```

或者：

```json
{
  "DestRoot": "D:\\AppDataMoved",
  "Tasks": [
    {
      "TaskId": "example",
      "Group": "Example",
      "Root": "Home",
      "Rel": ".example",
      "Guard": "example",
      "Disabled": false
    }
  ]
}
```

支持的 `Root` 值包括：

- `Local`：`%LOCALAPPDATA%`
- `Roaming`：`%APPDATA%`
- `Home`：`%USERPROFILE%`
- `Documents`：`%USERPROFILE%\\Documents`
- `Absolute`：`Rel` 直接作为绝对源路径
- 将绝对路径作为字面基目录

目标目录选择优先级为：

```text
单条任务 Dest > 操作目标根 > JSON DestRoot > 自动选择非 C 固定磁盘 > D:\\AppDataMoved
```

保存配置时，Csaver 会先进行验证，并为已有配置创建带时间戳的 `.bak` 备份。如果已有配置格式错误，Csaver 不会自动使用内置默认配置覆盖它。

在“配置”页面，“添加文件夹…”会先打开文件夹选择器，选择器会显示隐藏文件夹（例如 `AppData`）。“关联进程模式”（Guard）可通过“从运行中的程序选择…”填入。离开页面或关闭窗口时若有未保存的更改，Csaver 会询问“放弃未保存的更改？”。

## 历史记录

Csaver 会在 `data\\history` 中保存新的历史记录，并以只读方式从已注册目标根导入兼容记录，包括：

- `_migration_manifest.csv`
- `_repair_manifest.csv`
- `_rollback_manifest.csv`
- `_migration_manifest.legacy-adoptions.csv`
- `.csaver-journal` 下的兼容 journal
- `%USERPROFILE%\\.appdata-moved\\roots.json` 中登记的目标根

历史记录支持“全部”和“可以回滚”两种筛选、详情窗格和 CSV 导出。如果旧记录无法可靠提供历史文件数量或大小，界面会显示 `Unknown`，不会用当前目录大小冒充历史数据。

提权 worker 退出前会把终态结果原子写入 `data\worker-results\<OperationId>.json`，界面在断连时用它还原真实结果并消费该文件；工作端诊断日志追加到 `logs\worker-<OperationId>.log`。两者都不属于迁移事务状态。

## 构建

需要 `global.json` 中固定的 .NET 10 SDK 和 Windows 10/11。解决方案级的 `-r win-x64` 会被拒绝（`NETSDK1134`），只在项目级的 publish/run 命令中指定 RID。

```text
dotnet restore Csaver.Gui.slnx
dotnet test Csaver.Gui.slnx -c Release
dotnet publish src/Csaver.App/Csaver.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish
dotnet run --project tools/Csaver.Packaging/Csaver.Packaging.csproj -c Release -- artifacts/publish artifacts/Csaver-win-x64.zip
```

发布 ZIP 包含：

- `Csaver.exe`
- `config/migration-tasks.json`
- `config/migration-tasks.schema.json`
- `README.md`
- `README.zh-CN.md`
- `LICENSE`
- `SHA256SUMS.txt`

Csaver 图标已作为 Win32 应用图标嵌入 `Csaver.exe`，发布包不再附带独立的图标文件。

GitHub 文件夹和发布 ZIP 都不得包含任何 `.ps1` 文件。仓库的设计和运维细节位于 `docs/`，但不会复制到发布 ZIP 中。

## 代码签名

本地构建默认不签名。若配置以下环境变量，打包工具可以使用 Windows SDK SignTool 进行 SHA-256 Authenticode 签名、时间戳处理和签名验证：

```text
CSAVER_SIGNTOOL_PATH
CSAVER_SIGN_CERT_THUMBPRINT
CSAVER_TIMESTAMP_URL
```

不要将证书、私钥或密码提交到 Git。未签名程序可能触发 Windows SmartScreen 提示；签名可以证明发布者身份并检测篡改，但不能保证立即获得 SmartScreen 声誉。

## 故障处理

- **目录不可写**：将整个解压目录移动到用户可写位置。
- **UAC 被取消**：本次操作会安全结束，不会继续修改文件。
- **发现未完成 journal**：不要删除源目录、目标目录或暂存目录；保留 Csaver 显示的路径，并在重试前先进行恢复检查。
- **任务被跳过**：检查 Guard 匹配的应用程序是否仍在运行，然后运行预览命令查看具体原因。
- **回滚不可用**：需要已提交的 journal 和匹配的已提交清单行，迁移时记录的 Guard 对应的应用必须已关闭，并且迁移后的目标目录仍然存在。回滚会把目标目录当前的内容恢复到源目录，原目标保留在 `.csaver-quarantine`。
- **界面提示「遇到不安全的重解析点：」（状态 `PREFLIGHT_FAILED`）**：目录树中存在 Junction 或符号链接，复制与删除路径会拒绝跟随。若原路径已是 `LinkType=Junction` 且 `Target` 与配置目标一致，说明该任务已完成：不要删除应用自带的联接，不要手动删除目标根，在无未完成 journal 时也不要运行恢复命令；改为取消勾选该任务或设为 `"Disabled": true`。复核命令：`Get-Item -LiteralPath "<原路径>" -Force | Select-Object LinkType, Target` 与 `fsutil reparsepoint query "<原路径>"`。已完成任务现在会显示 `SKIP_ALREADY_LINK` 而非预检失败；`TrustedReparsePoints` 可为只读检查声明树内链接（默认拒绝）。
- **界面提示「提升权限的工作进程在返回最终结果前断开连接；文件系统状态未知。」（状态 `STATE_UNKNOWN`）**：提权 worker 的终帧未通过命名管道送达，界面保守标记"状态未知"，并不代表数据被改动。先查看 `data/history` 中对应 `OperationId` 的记录（`journalPath`、`manifestPath` 为空且 `rollbackEligible=false` 表示预检即中止，没有复制、删源、建/改联接或写清单），再用上面的命令复核源与目标的链接状态，确认后才决定是否重试；不要为了"清理"而删除源或目标目录。当前版本会在校验操作标识与 nonce 后，从 `data/worker-results/<OperationId>.json` 还原 worker 落盘的真实结果，因此只有无有效结果文件时才会显示 `STATE_UNKNOWN`；断连原因见 `logs/worker-<OperationId>.log`，并会附在还原后的结果消息里（管道 EOF、IO 失败、启动失败或连接超时）。

- **“请至少勾选一项”与“所选任务均已被禁用”**：前者表示没有任何任务被勾选；后者表示勾选的任务全部为 `"Disabled": true`，被 GUI 过滤。请在「配置」中启用对应任务、保存并刷新后再执行。
- **界面提示「复制校验失败：」后接差异说明（如 `Metadata/content differs (acl)`，状态 `FAIL_TRANSACTION`）**：复制已完成，但有效 ACL 与源不一致，通常是跨盘迁移时目标继承了新父目录的权限，而不是源目录的权限。校验是 fail-closed：不会删源、不会创建联接。当前版本会保护目标 DACL，并把源的有效访问规则重建为显式 ACE，使有效权限一致；括号中的字段会标明确切差异（`acl`、`lastWriteTime`、`attributes`、`content`）。验证失败会在 `<DestRoot>\.csaver-journal` 留下 `RecoveryRequired` journal，请先在“迁移”页面对该任务点击 **恢复**，再重新预览与迁移。

- **另一台电脑反复失败（界面显示状态「拒绝恢复」`RECOVERY_REFUSED`，并伴随 `FileSystemRights -536805376`、`Access ... is denied` 等 .NET 原文）**：应用自建目录的 DACL 可能含旧版本无法重建的原始 `GENERIC_*` 掩码；失败后还会留下只读／受限残留文件，或源文件仍被应用占用。当前版本以受保护的原始安全描述符复制 DACL、自动覆盖受限残留、在被占用时提前于切换阶段失败，并给出完整路径。根因与逐步脱困步骤见 `docs/user-guide.zh-CN.md`；不要通过删除 journal 绕过 `RECOVERY_REFUSED`。

- **界面提示「复制校验失败：」后接差异说明（如 `Metadata/content differs (lastWriteTime)`，状态 `FAIL_TRANSACTION`）**：受 Guard 保护的应用（例如豆包在 `.skills` 下的 xlsx/doc 模板）在 Csaver 复制期间重写了自己的文件。校验仍严格 fail-closed：不忽略任何差异、不自动重拷；当前版本会在错误信息里列出变化条目、差异计数和需要关闭的 `Guard` 进程。源目录保持原样、未创建联接、journal 也没有快照证据。请先完全退出该应用，在“迁移”页面点击 **恢复**，再重新「预览迁移」「运行迁移」。**不要用「运行修复」处理复制校验失败**：修复只适用于应用更新或重装把联接替换成真实目录的场景。详见 `docs/user-guide.zh-CN.md`。
- **界面提示「事务记录的状态转换无效：SourceStaged -> LinkValidated」（状态 `REPAIR_NEEDS_REVIEW`）**：旧版本在修复切换阶段漏了 `JunctionCreated` 这一步，导致每次修复都在暂存后失败，并反复列出同样的冲突文件。当前版本按 `Merging → Verified → SourceStaged → JunctionCreated → LinkValidated → Committed` 完整链路提交；此前失败留下的冲突归档按「不删除数据」原则保留。若修复仍返回 `REPAIR_NEEDS_REVIEW`，请按详情中的具体原因处置，不要删除 journal、源、目标或暂存目录。

- **源目录反复变动（界面提示「复制前源目录尚不稳定」或「复制期间源目录发生了变化」，状态 `FAIL_TRANSACTION`）**：当前版本在复制前要求连续两次源快照一致，并在复制期间周期性复检 `Guard` 进程与源文件数/字节数，一旦发现源仍在写入就提前中止。仍严格 fail-closed：不自动重拷、不忽略任何差异。请先完全退出应用，在“迁移”页面点击 **恢复** 后重新迁移。若后台辅助进程仍持续改写文件，请在 **Windows 安全模式** 下迁移；`docs/user-guide.zh-CN.md` 提供进入与退出安全模式的详细步骤。

## 许可证

本项目使用 MIT License，详见 `LICENSE`。
