# DSH 数据搬家（DSH-Mover）

<p align="center">
  <img src="assets/icon.png" width="96" alt="DSH 数据搬家图标">
</p>

**DeepSeek Harness 专用的数据目录迁移工具**

把 `DSH_HOME` 从 C 盘（或其他位置）安全搬到一个新目录。它使用 DSH 官方支持的 `DSH_HOME` 环境变量，不需要管理员权限，不修改 DSH 的程序文件。

- 主数据整体复制并校验：插件、插件数据、会话、设置、凭据和运行时
- 可选迁移默认工作区、Electron 用户数据、更新缓存等附加数据
- 迁移后默认要求重启，未重启前锁定修改操作
- 旧目录不自动删除，清理前会再次验证并确认

[下载最新版](https://github.com/123stopreal-dev/dsh-home-mover/releases/latest)

> 这是一个第三方社区工具，不是 DeepSeek 官方产品。

## 界面预览

示意图使用示例路径，不是实际用户数据。

![迁移首页](assets/screenshot-migration.png)

![附加数据](assets/screenshot-extras.png)

<p align="center">
  <img src="assets/screenshot-restart.png" width="420" alt="需要重启电脑提示">
</p>

## 0.2.0 的主要变化

- 全面改版界面：深色侧边导航、浅色卡片、蓝色主按钮，参考了新的设计配色。
- 新增“迁移完成后必须重启电脑”的重启要求。默认开启，迁移成功后会锁定修改操作，直到检测到电脑已经重启。
- 新增“附加数据”页面：可以选择迁移 DSH_HOME 之外的数据。
- 插件、插件数据、插件配置都在 `DSH_HOME` 内，会随主迁移整体带走。

## 迁移范围

### 主数据（必须）

`DSH_HOME` 整个目录，包括：

- 插件、插件数据与插件配置
- 会话、设置、凭据和配置文件
- 附件、缓存、运行时和其他目录

当前默认数据位置由 DSH 的 `DSH_HOME` 决定；没有设置时是 `%USERPROFILE%\.dsh`。

### 附加数据（可选，独立页面）

这些位置不在 `DSH_HOME` 内，默认不会被主迁移带走：

| 数据 | 默认位置 | 说明 |
|---|---|---|
| 默认工作区 | `Documents\deepseek-harness\default-workspace` | DSH 首次使用的默认项目目录 |
| 桌面端用户数据（Electron） | `%APPDATA%\@deepseek-ai\dsh-desktop` | 窗口状态、本地存储、缓存和插件操作记录 |
| 更新缓存 | `%LOCALAPPDATA%\@deepseek-aidsh-desktop-updater` | 已下载的安装包缓存，可重新下载 |
| 共享 Agent 配置 | `~/.agents` 或 `DSH_AGENTS_HOME` | 全局 `AGENTS.md` 与 `skills`，也被其他 agent 工具读取 |

在“附加数据”页勾选后，工具会复制到“附加数据根目录”，校验通过后把原位置改名为 `*.dsh-mover-old` 备份，并在原位置创建目录联接（Junction）。DSH 仍通过原路径访问，不需要重启；确认 DSH 正常后可点击“清理旧备份”。

## 必须重启电脑

默认开启。开启后：

1. 主迁移复制并校验完成后，会设置用户级 `DSH_HOME`，然后立即弹出“需要重启电脑”的提示，提供“立即重启”和“稍后重启”。
2. 重启前，工具会锁定开始迁移、恢复、清理旧目录、移动附加数据和清理旧备份等修改操作，避免在环境变量尚未完全生效时误操作。
3. 每次在重启前重新打开工具，都会再次提示重启。
4. 工具会在下次启动时比较 Windows 的启动时间；检测到已经重启后自动清除重启要求。
5. 重启后请启动 DeepSeek Harness，确认会话、设置和插件正常，再回来清理旧目录。

不允许立即重启时可以选择“稍后重启”，但状态会保持“需要重启”，并持久化到本机配置中。重启要求可以在“设置”页关闭；关闭后迁移完成只会提示建议重启，不锁定操作。

## 使用

1. 完全退出 DeepSeek Harness，包括右下角系统托盘里的图标。
2. 运行 `DSH-Mover.exe`。
3. 在“迁移首页”选择新的数据目录，点击“开始迁移主数据”。
4. 工具复制、校验，然后设置 `DSH_HOME`。如果开启了重启要求，会弹出重启提示。
5. 重启电脑后启动 DeepSeek Harness，确认数据都在。
6. 确认正常后完全退出 DSH，再回到工具点击“清理旧目录”。

如果需要迁移默认工作区、Electron 数据或更新缓存，打开左侧“附加数据”页，选择存放位置和要移动的项目，点击“移动选中的附加数据”。移动后 DSH 仍能按原来的路径访问；确认正常后可以清理 `*.dsh-mover-old` 备份。

## 安全规则

主迁移会拒绝以下情况：

- DSH 仍在运行
- 当前数据目录不存在、是磁盘根目录，或者是符号链接/目录联接
- 当前数据目录中包含符号链接/目录联接
- 新目录和当前目录相同、互相嵌套，或目标路径是文件
- 目标目录已存在且非空（只允许上次未完成的迁移副本）
- 目标磁盘剩余空间不足

复制使用 robocopy（`/E /COPY:DAT /DCOPY:DAT /XJ /XX`），随后用 `robocopy /L` 做只读校验。校验通过后才写入 `DSH_HOME`；失败时旧目录和环境变量都不变。

附加数据移动额外要求：来源不能是已有的目录联接、不能包含符号链接/目录联接、目标为空或不存在、备份路径未被占用。移动过程中 DSH 被启动时会中止，不修改当前项的来源。

旧目录与附加数据备份都不会自动删除：

- “清理旧目录”需要检测到迁移后 DSH 向新目录写入过文件，并要二次确认。
- “清理旧备份”需要 DSH 未运行，并要二次确认。

## 中断与恢复

- 复制或校验失败：`DSH_HOME` 不会改变，旧目录保留。
- 复制期间 DSH 启动：不设置 `DSH_HOME`，目标目录保留续传标记，下次选择同一目录即可继续。
- 迁移完成后想撤销：点击“恢复上次”。新目录中的副本会保留，不会删除。
- 附加数据移动中途失败：已经成功移动的项保持目录联接和备份，未成功的项保持原样，可退出 DSH 后重试。失败时工具会尽量清理未完成的目标副本。
- 附加数据备份的恢复需要手动处理：移除原位置的目录联接，再把 `*.dsh-mover-old` 改回原名。

## 构建

需要 Windows 10/11 x64 和 .NET Framework 4.8（Windows 10/11 通常已自带）。项目使用 .NET Framework 自带的 C# 编译器，不需要安装 Visual Studio 或 .NET SDK。

```bat
build.cmd
```

生成 `dist\DSH-Mover.exe`。

运行核心逻辑自测：

```bat
selftest.cmd
```

自测覆盖：环境变量识别、超过 260 字符的路径、只读文件、复制校验、增量续传、目录联接检测与安全拒绝规则、重启状态设置、附加数据剪切式移动（复制校验、改名备份、创建目录联接、旧备份清理）。

运行界面与业务流程集成测试：

```bat
tests\run-integration.cmd
```

集成测试使用可控的 DSH 进程检测替身，在隔离目录中走通完整迁移成功路径，不依赖关闭当前 DSH。覆盖：

- 通过 `MainForm.ExecuteMigrationSync` 完成完整主迁移，校验环境变量、状态记录、文件内容和重启要求。
- DSH 正在运行时拒绝主迁移和附加数据移动。
- 两项附加数据的移动、原位置目录联接、备份保留与清理。
- 用真实的 `MainForm` 控件验证重启前迁移、恢复、清理、设置和附加数据的选择项均被锁定，重启要求解除后恢复可用。
- 同一启动会话不会误解锁，较早的启动时间记录会被识别为已经重启并保存。

注意：该测试会临时把当前用户的 `DSH_HOME` 指向 `E:\DSH-Mover\obj` 下的测试目录，并在 `finally` 中恢复；它不会移动真实的 DSH 数据。测试代码不会修改真实的附加数据，测试结束后会删除临时目录。

## 项目结构

```text
assets\      图标
src\         源码
  Program.cs             程序入口
  MainForm.cs            窗口、页面和控件布局
  MainForm.Actions.cs    事件处理、迁移/恢复/清理/附加数据流程
  UiKit.cs               圆角卡片、按钮、复选框、导航和进度条
  RestartDialog.cs       重启提示对话框
  DshEnvironment.cs      DSH_HOME 读取、设置、恢复
  DshProcesses.cs        DSH 进程检测
  DataMigrator.cs        主数据的路径检查、robocopy 复制与校验
  OptionalData.cs        附加数据检测、Junction 移动、备份记录与清理
  LongPath.cs            长路径扫描/删除、符号链接检测
  StateStore.cs          迁移状态、重启要求、设置和附加数据记录
  MoverStorage.cs        本地状态目录解析（测试可重定向）
  SystemState.cs         Windows 启动时间与重启检测
  SelfTest.cs            自测
  App.manifest           asInvoker、DPI、长路径
  AssemblyInfo.cs        版本信息
tools\       图标生成脚本（开发时使用）
tests\       集成测试与 DSH 进程检测替身
```

## 已知限制

- 仅支持 Windows x64；界面为中文。
- 主数据不支持包含符号链接/目录联接的 `DSH_HOME`；附加数据项也不支持来源中已有符号链接/目录联接。
- 附加数据通过目录联接实现，会保留 `*.dsh-mover-old` 备份，直到用户确认后清理。
- 当前版本不会自动改写插件配置中保存的旧 `DSH_HOME` 绝对路径；如果某个插件在迁移后找不到工具或文件，请检查插件配置并改成新路径。
- 程序未签名，首次运行时 Windows SmartScreen 可能显示“未知发布者”。
- 只处理 `DSH_HOME` 与附加数据，不会修改 DSH 的程序安装目录。

## 版本

当前版本：`0.2.0`。历史版本见 [CHANGELOG.md](CHANGELOG.md)，发布流程见 [RELEASING.md](RELEASING.md)。

## 许可

[MIT](LICENSE)
