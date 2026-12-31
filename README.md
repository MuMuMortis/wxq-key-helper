# 万象棋按键助手 (WXQ Key Helper)

**English**

A Windows x64 key helper for **王者万象棋** (WXQ). It does two things on the game window: a single key clicks a calibrated position (for example the battle button), and another key reads the player roster with **Windows OCR on this PC** to click a player's avatar row and switch boards. You calibrate the layout once from a screenshot; multiple resolutions and UI sizes are supported.

This is an **unofficial third-party tool**. It is not affiliated with, endorsed by, or supported by the game or its publisher. Use it at your own risk and follow the game's terms of service.

**中文**

「万象棋按键助手」是面向 Windows x64 的**王者万象棋**按键辅助工具。它在游戏窗口里做两件事：按一个键点击已标定的位置（例如「开战」按钮），按另一个键用 **Windows OCR 在本机**识别玩家昵称列，点击对应玩家的头像行来切换棋盘。首次使用时在截图上完成一次标定；支持多套分辨率与游戏 UI 大小方案。

本工具是**非官方第三方工具**，与游戏及发行方没有任何关联、认可或支持关系。使用风险自负，请遵守游戏的服务条款。

## 功能概览 / Features

- **快捷键点击**：默认按空格单击已标定位置（如右下角「开战」）；按住只触发一次。每次点击前记录鼠标位置，点击后回位；检测到鼠标移动、窗口切换、窗口遮挡或左键已按下时本次点击取消。
- **昵称切换棋盘**：默认按 X 在「目标玩家」和「我的名字」之间来回切换：识别昵称所在行，点击该行头像位置。完整昵称匹配（忽略空格与全角/半角差异），识别不到或出现多个同名时本次跳过。
- **截图标定**：对局中按 F8 截取游戏客户区画面，在标定窗口依次设置快捷键点击点、昵称范围、头像中心和同一行昵称中心，并预览 OCR 结果后保存方案。
- **多分辨率方案**：每个方案记录分辨率与标定数据；同分辨率可保存多套（对应不同游戏 UI 大小）。未保存的分辨率可选择「按比例换算坐标」（以画面高度换算，固定点按右下角、名单与头像按左上角为基准）。
- **两种主题**：右上角开关在「月之亮面」和「月之暗面」之间切换并记住选择；Windows 11 上标题栏同步深色外观。
- **快捷键自定义**：在「对局快捷键」中点击右侧键名，按下新键即可保存；两个操作必须使用不同单键，F8 保留给截图，Esc 取消录入；可「恢复默认」（空格 / X）。
- **系统托盘**：关闭窗口只隐藏到托盘，助手继续运行；双击蓝色键盘图标或右键「打开助手」重新显示；托盘菜单可暂停/恢复「启用快捷键」或「退出助手」。
- **随游戏启动 / 退出**：在界面点击「开启随游戏启动」注册 Windows 进程启动事件与事件触发任务；从官方启动器打开游戏时助手会在托盘启动。退出游戏后助手自动退出。可随时在界面点击「关闭随游戏启动」移除联动。
- **本机 OCR**：截图只用于当次识别，正常使用时不会保存成文件；识别由 Windows 自带 OCR 在本机完成，不联网、不上传。

**English (short)**

- **Hotkey click** — press **Space** (default) to click a calibrated point such as the bottom-right battle button. One click per press, with cursor restore and safety checks.
- **Board switch** — press **X** (default) to alternate between your target player and yourself: OCR the roster, click that player's avatar row. Exact-name match; skip on missing or duplicate names.
- **Screenshot calibration** — press **F8** in a match, then set the click point, name area, avatar center and row anchor in the calibration window and save a named profile.
- **Multiple profiles** — one per resolution and game UI size, with optional proportional scaling for uncalibrated resolutions.
- **Two themes** — 月之亮面 (light) and 月之暗面 (dark), remembered across restarts.
- **Custom shortcuts** — rebind both actions to any allowed single key; F8 is reserved, Esc cancels.
- **Tray behavior** — closing the window hides to the tray; double-click the blue keyboard icon or use the tray menu to reopen, pause hotkeys or exit.
- **Start/exit with the game** — opt-in from the UI; uses Windows process-start events and a task triggered by them. The helper exits when the game exits. Turn it off from the UI at any time.
- **Local OCR** — screenshots stay in memory; recognition runs in Windows OCR on this PC and nothing is uploaded.

## 运行要求 / Requirements

- **Windows 10 version 2004 (build 19041) or later, x64**（.NET 10 目标为 `net10.0-windows10.0.19041.0`）。Windows 11 上标题栏可跟随深色主题。
- **管理员权限**：程序清单要求 `requireAdministrator`。Windows 的跨进程输入（SendInput）需要与游戏同级权限；开启/关闭随游戏启动也要写入任务计划与 WMI 事件订阅。启动时请允许 UAC 提示。
- **Windows OCR 语言**：需要简体中文 OCR 语言包（`zh-Hans-CN`）；纯英文昵称还会尝试 `en-US`。若系统缺少 OCR 语言，可在「设置 → 时间和语言 → 语言和区域」中为该语言安装「光学字符识别」。
- **游戏**：王者万象棋官方启动器 / 游戏进程 `WXQ.exe`。助手会尝试自动发现官方快捷方式，也可在界面点「更换」手动选择启动器或快捷方式。

## 安装与运行 / Getting started

1. 从 [Releases](https://github.com/MuMuMortis/wxq-key-helper/releases) 下载最新 ZIP，解压到一个空文件夹。解压后根目录应有 `万象棋按键助手.exe`、`使用说明.md` 和 `源码\游戏联动.ps1`（随游戏启动需要该脚本在 `源码` 子目录中）。
2. 双击 `万象棋按键助手.exe`，在 UAC 提示时选择允许。程序会尝试打开官方启动器；游戏已在运行则直接使用现有窗口。
3. 首次使用先完成**截图标定**（见下），再切回游戏使用快捷键。

> 仓库源码位于 `源码` 目录；发布 ZIP 不包含 `设置.json`。首次运行会在 EXE 同目录生成自己的 `设置.json`，其中只保存启动器路径、昵称、标定方案、主题和快捷键，请勿把它提交或公开分享。

## 首次标定 / First calibration

1. 进入对局。在助手窗口点「截图标定」，切回游戏按 **F8**；再按 Alt+Tab 切回助手会看到标定窗口。
2. 在截图上点击右下角「开战」按钮中心（或快捷键要点击的其他位置）。
3. 框出左上角的昵称列，覆盖全部玩家的完整昵称；可向下留出其余玩家位置，尽量避开头像和旁边的文字。
4. 点击任一行的头像中心，再点同一行的昵称中心。助手按识别到的昵称所在行计算对应头像的点击位置。
5. 可点「预览识别结果」核对昵称；在「方案名」输入好记的名字，点「保存标定」。

**English** — In a match, click 截图标定, press **F8** in the game, then Alt+Tab back. In the calibration window click the battle button center, drag the roster name column, click one row's avatar center and then that row's name center, preview OCR if needed, name the profile and save.

## 对局快捷键 / In-match shortcuts

- **点击标定位置**：默认**空格**，单击标定位置，按住只触发一次。
- **切换棋盘**：默认 **X**，依次访问目标玩家、回到自己的棋盘。先填写并保存两个完整昵称；识别不到完整昵称或出现多个同名时本次跳过。可点「重置切换顺序」。
- 两个操作各用一个不同的单键；F8 保留给截图，Esc 取消录入；「恢复默认」恢复空格和 X。
- 每次点击前记录鼠标位置，移到目标后等 15 ms，按住左键 20 ms，松开后再等 15 ms 回位；如果你移动了鼠标或切到别的窗口，助手会保留你当时的鼠标位置并取消本次点击。
- 快捷键**只在游戏处于前台**时生效。可用主窗口右上方「启用快捷键」开关或托盘菜单暂停/恢复。
- 按住 Ctrl / Alt / Shift / Win 时不触发快捷键点击。

**English** — Click calibrated point: **Space** (one click per press). Switch board: **X** (alternates target player / your own board; both names must be saved; skips on no match or duplicate). Keys only work while the game is foreground and can be paused from the UI or tray. F8 is reserved for screenshot calibration.

## 系统托盘 / Tray behavior

- 点窗口右上角叉号会隐藏窗口，助手继续运行。
- 双击托盘里的**蓝色键盘图标**可重新打开，或右键选「打开助手」。
- 需要结束进程时，右键图标选「退出助手」。
- 托盘菜单还提供「启用快捷键」暂停/恢复快捷键。如果图标被收起，可点任务栏右下角的上箭头查看。
- **退出游戏后助手会一起退出**，托盘图标随之消失；切到其他窗口时助手暂停对局快捷键并继续驻留。

## 随游戏启动与退出 / Start and exit with the game

随游戏启动需要在软件内**手动开启**：点击主窗口「启动与托盘」区域中的「开启随游戏启动」。助手会运行 `源码\游戏联动.ps1 -Action Install`，使用 **Windows 进程启动事件（WMI `Win32_ProcessStartTrace`）** 订阅 `WXQ.exe` 启动，并用**任务计划程序**注册一个由该事件触发的任务；事件触发后以当前用户身份通过正常 UAC 路径启动助手。如果助手已在运行，会沿用现有实例。下次从官方启动器或游戏快捷方式打开游戏时，助手会在系统托盘中启动。

**关闭联动**：在界面「启动与托盘」区域点击「关闭随游戏启动」，助手会运行 `游戏联动.ps1 -Action Remove` 移除事件订阅、事件源和计划任务；「状态」可用 `-Action Status` 查询。移动了工具目录后，在新位置打开工具并重新开启一次即可。

- 游戏进程全部退出后助手会自动退出（`GameLifetime` 监视同一会话内的 `WXQ.exe`；若有多个进程，直到最后一个退出）。
- 联动设置需要管理员权限（程序本身已请求管理员）。

**English** — Starting with the game is **opt-in** from the UI: click 开启随游戏启动. The helper runs `源码\游戏联动.ps1 -Action Install`, which subscribes to Windows process-start events for `WXQ.exe` via WMI and registers a Task Scheduler task triggered by that event, launching the helper in the tray with its normal UAC path. Turn it off with 关闭随游戏启动 (removes the subscription, event source and scheduled task). When all game processes exit, the helper exits too. If you move the folder, open the helper in the new location and enable it again.

## 外观 / Appearance

点击主窗口右上方主题开关，在「月之亮面」和「月之暗面」之间切换，助手会记住上次选择。Windows 11 上标题栏同步深色外观。

**English** — Toggle between the light theme 月之亮面 and dark theme 月之暗面 from the top-right switch; the choice is remembered.

## 分辨率与游戏 UI 大小 / Resolutions and UI scale

- 给常用分辨率和游戏 UI 大小分别截图标定，存成多套方案（例如「超宽屏大 UI」与「1080p 小 UI」）。同一分辨率有多套方案时，在工具中选择与当前 UI 大小对应的方案。
- 当前尺寸只有一套已保存标定时会自动使用；保留当前选中的同尺寸方案时优先使用所选方案。
- 对没有保存过的新分辨率，可勾选「未保存的分辨率按比例换算坐标」：程序用画面高度换算，固定点击点以右下角为基准，玩家名单和头像列以左上角为基准。游戏内调整了 UI 位置或大小时，请重新截图并另存或覆盖方案。
- 在「画面标定」区域可切换或「删除方案」。

**English** — Save one profile per resolution and UI size; pick the matching one when several share a resolution. A single saved profile for the current size is used automatically. For unseen resolutions, optional proportional scaling derives coordinates from the picture height (click point anchored bottom-right, roster and avatar column anchored top-left). Re-calibrate after changing in-game UI layout or size.

## 数据与隐私 / Data and privacy

- 设置、标定方案、快捷键、昵称与主题保存在程序同目录的 `设置.json`（程序首次运行时创建；发布 ZIP 和仓库中**不包含**该文件，也不包含作者本机的昵称、坐标、路径或游戏文件）。
- 截图用于本次 OCR，只在内存中处理，正常使用时不保存成文件，也不会上传。
- 识别由 Windows OCR 在本机完成；程序不联网，不包含遥测或更新检查。
- `设置.json` 属于个人数据，分享工具时请不要附带；仓库的 `.gitignore` 已排除它。

## 从源码构建 / Build from source

需要 **.NET 10 SDK**（Windows）与 Windows SDK 引用包（`10.0.19041.57`，NuGet 还原）。在 `源码` 目录运行：

```powershell
# 构建自包含单文件 win-x64 EXE 并复制到仓库根目录
powershell -NoProfile -ExecutionPolicy Bypass -File .\构建.ps1

# 同时运行内置自测
powershell -NoProfile -ExecutionPolicy Bypass -File .\构建.ps1 -SelfTest

# 可选：用对局截图验证标定后的 OCR
powershell -NoProfile -ExecutionPolicy Bypass -File .\构建.ps1 -SelfTest -SampleImage .\sample.png
```

`构建.ps1` 使用 `dotnet publish --configuration Release --runtime win-x64 --self-contained true`，参数为 `PublishSingleFile=true`、`EnableCompressionInSingleFile=true`、`IncludeNativeLibrariesForSelfExtract=true`、`DebugType=None`，输出到 `源码\obj\单文件` 后复制为仓库根目录的 `万象棋按键助手.exe`。

**English** — Requires .NET 10 SDK on Windows. Run `构建.ps1` in `源码` to publish a self-contained single-file win-x64 EXE (same parameters as the project) and copy it to the repo root; add `-SelfTest` to run the built-in self-test, and optionally `-SampleImage <png>` for screenshot OCR verification. Output goes to `源码\obj\单文件` and then `万象棋按键助手.exe`.

## 项目结构 / Repository layout

```text
万象棋按键助手.exe      release build (not tracked in git; attached to Releases)
使用说明.md              end-user quick guide (shipped in the ZIP)
README.md                this document
LICENSE                  license (chosen by the author)
.gitignore               excludes settings, build output, logs and local data
源码/
  WXQHelper.csproj       C# WinForms .NET 10 project
  Program.cs             entry point, settings model, launcher discovery
  MainForm.cs            main window, hotkeys, tray, calibration trigger, game link
  CalibrationForm.cs     full-screen screenshot calibration window
  GameWindow.cs          foreground/client-area checks and SendInput click sequence
  GameLifetime.cs        watches WXQ.exe start/exit
  PlayerOcr.cs           Windows OCR roster recognition
  ShortcutPicker.cs      key capture dialog
  AppTheme.cs / AppVisuals.cs   light/dark themes and custom controls
  SelfTest.cs            built-in self-test
  app.manifest           requireAdministrator manifest
  构建.ps1               build script
  游戏联动.ps1           start-with-game event + scheduled task script
```

## 已知限制 / Known limitations

- 仅支持 **Windows x64**；不提供其他平台版本。
- 标定基于游戏客户区截图；**游戏内调整 UI 位置或大小后需要重新标定**。未保存的分辨率按比例换算只是近似。
- OCR 依赖 Windows 中已安装的识别语言；字体过小、特效遮挡或昵称不完整时可能识别失败，此时本次切换会跳过而不会点击错误位置。
- 快捷键只在游戏窗口处于前台且未被其他窗口遮挡时生效；本工具不模拟后台输入。
- 随游戏启动依赖任务计划程序与 WMI 事件；系统禁用相关服务、安全软件拦截或移动目录后需要重新开启。
- 游戏更新可能改变界面或进程名，导致标定失效或无法识别。

## 测试与验证 / Testing

自测由 `--self-test` 运行，覆盖：Windows OCR 识别与昵称匹配、快捷键捕获与保留键校验、设置读写与默认值恢复、深/浅主题应用、主窗口与托盘生命周期、最后一个游戏进程退出后助手自动退出。默认自测在 **Windows 11 x64 / .NET 10 SDK 10.0.100** 上全部通过（`PASS`）；带 `-SampleImage` 的截图验证取决于所用截图是否与标定数据匹配。

**English** — The built-in `--self-test` covers OCR recognition and name matching, shortcut capture and reserved-key validation, settings round-trip and defaults recovery, light/dark theme application, main window and tray lifecycle, and automatic exit after the last game process exits. The default self-test passes on Windows 11 x64 with .NET 10 SDK 10.0.100; `-SampleImage` verification depends on the supplied screenshot matching the calibration layout.

## 许可证 / License

许可证由作者确认，见 [LICENSE](LICENSE)。

**English** — License chosen by the author; see [LICENSE](LICENSE).

## 署名 / Credit

© 2026 MuMu_Mortis · GitHub — <https://github.com/MuMuMortis>
