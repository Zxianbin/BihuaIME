# BihuaIME — 笔画输入法（Windows 绿色小工具）

BihuaIME 是 Windows 10/11 下的绿色单文件笔画输入小工具：用全局键盘钩子 + 候选窗 + `SendInput` 实现，不写系统输入法列表。
双击 `BihuaIME.exe` 就能用（普通用户权限即可，不需要管理员）；支持横、竖、撇、点、折五种笔画输入和通配键，键位可自定义。

**关键词 / Keywords**：BihuaIME · 笔画输入法 · 笔画输入 · 笔画打字 · 候选键设置 · 数字选字 · 字母选字 · Windows 10/11 · 绿色单文件 · 免安装 · 免管理员 · 通配键 · 自定义键位 · 全局键盘钩子 · 候选窗 · .NET WinForms · Chinese stroke input method

## 下载

[**下载最新版 BihuaIME.exe**](https://github.com/Zxianbin/BihuaIME/releases/latest)（绿色单文件；更新时下载新版覆盖旧 exe 即可，`keymap.ini` 会保留）

> 想第一时间知道更新：点仓库右上角 **Watch → Custom → Releases only**，发布新版本时会收到通知。

![BihuaIME 介绍图](assets/bihuaime-intro.png)

> **位置要求**：放在普通目录运行。不要放在带 `Low Mandatory Level` 标签的目录（某些沙盒/工作区）里——从那里启动的
> 进程会变成低完整性，Windows 会挡掉普通窗口（Medium）的按键。

- 常驻托盘：右下角通知区域自动显示「笔」图标（登录自启）；左键开 / 关，关掉即回到系统输入
- 托盘图标状态：开启时显示正常彩色「笔」图标，关闭时显示灰色；切窗口后会自动重挂键盘钩子，不会失效
- 右键菜单：笔画输入 / 系统输入（当前项打勾）、按键设置、候选键设置、开机自启、使用说明、退出
- 模式锁定：开启后不会因为打字、按 Esc、切换窗口或打开按键设置而关闭；要关闭只能手动再点托盘图标/菜单（或已有的快捷方式图标）
- 共存：没有被设成笔画键的按键照常送给当前程序/系统输入法；映射键始终优先当笔画
- 笔画：默认 `1` 横、`2` 竖、`3` 撇、`4` 点（捺）、`5` 折；托盘「按键设置…」可自定义这五个键
- 通配：`PgDn` 键（可在设置里自定义）代替任意一笔；例 `1?3` 匹配第一笔横、第三笔撇的三画字（带通配时只匹配总笔画数相同的字）
- 改键范围：除 Ctrl/Alt/Shift/Win 这些纯修饰键和鼠标键外，键盘按键都能设（含 Insert/Home/PgUp/Delete/End/PgDn/Backspace/Enter/Tab/方向键/F1-F24/小键盘/标点等）；笔画键优先于原功能键
- 选字：空格 / 回车选高亮候选，Tab、方向键移动，PageUp/PageDown、`-` `=`、`[` `]` 翻页，鼠标点候选（只有当前有笔画时这些控制键才用于候选）
- 候选键设置：托盘右键 →「候选键设置」→ `1-9（数字）` / `q-o（Q W E R T Y U I O）` / `a-l（A S D F G H J K L）`，分别对应候选栏从左到右 1–9 号位；当前项打勾。候选每格左上角显示当前方案的键，切换立即生效并保存到 `keymap.ini` 的 `candidatekeys`。数字方案还支持小键盘 1–9（需 NumLock 开）；候选键只在有当前笔画时用于选字，若某个键被设成笔画/通配键则仍优先当笔画
- 取消当前笔画：Esc（没被设成笔画键时）只取消正在输入的笔画，不关闭模式；没有当前笔画时 Esc 照常送给当前程序
- 任务栏快捷方式（可选）：桌面快捷方式带 `--toggle`，固定到任务栏后点图标开 / 关
- 详细用法见 [使用说明.txt](使用说明.txt)

## 文件

| 文件 | 说明 |
|---|---|
| `BihuaIME.exe` | 编译好的程序（.NET Framework 4.x，Win10/11 自带） |
| `使用说明.txt` | 用户手册，托盘「使用说明」会打开它 |
| `BihuaIME.cs` | 全部源码（C#，WinForms） |
| `bihua-data.txt` | 字库：每行 `汉字<TAB>五笔画码<TAB>字频<TAB>拼音` |
| `gen-data.js` | 从 cnchar 笔顺 + SUBTLEX-CH 字频重新生成 `bihua-data.txt` |
| `app.ico` | 程序图标 |
| `keymap.ini` | 可选：自定义笔画键（虚拟键码）和候选键方案（`candidatekeys`），第一次保存设置时生成 |
| `package.json` / `package-lock.json` | 生成字库用到的 npm 依赖 |
| `assets/bihuaime-intro.png` | 介绍图（README 配图） |

桌面上的 `笔画输入法.lnk`（不在本文件夹）带 `--toggle` 参数，供固定到任务栏用（可选）。

## 托盘图标、按键设置与任务栏开关

- 常驻托盘：启动时建 `NotifyIcon`，并把 Windows 11 的 `HKCU\Control Panel\NotifyIconSettings\<id>`
  里 `ExecutablePath` 等于本 exe 的条目写上 `IsPromoted=1`（DWORD），这样「笔」图标会直接显示在
  右下角通知区域，而不是藏进 ^ 折叠区。若 shell 还没把条目建出来，用定时器重试几次。
- 左键单击「笔」图标开 / 关；关掉后按键回到系统输入法。右键菜单用两个打勾项「笔画输入」/「系统输入」
  表示当前模式，另有按键设置、候选键设置、开机自动启动、使用说明、退出。
- 开机自启：HKCU Run 的 `BihuaIME` 项（本机已开）；登录后自动出现图标。
- 托盘菜单「按键设置…」打开设置面板；默认 1 横 / 2 竖 / 3 撇 / 4 点 / 5 折 / PgDn 通配，每个笔画配一个键。
  除 Ctrl/Alt/Shift/Win 这些纯修饰键（和鼠标键）外，键盘上的键都能设：Insert、Home、PgUp、Delete、End、PgDn、
  Backspace、Enter、Tab、方向键、F1-F24、小键盘、标点等；笔画键和通配键不能重复。点某行按钮后按新键，
  再点一次本行按钮可取消捕捉；Esc 也能当笔画键（设置里不再用 Esc 取消捕捉）。
  点「确定」后立即生效并写入 `keymap.ini`（Windows 虚拟键码）。设置对话打开期间键盘钩子暂停，
  但当前「开 / 关」状态保持；`OpenSettings()` 只清当前笔画，不再关闭模式。
- 托盘菜单「候选键设置」提供三种方案：`1-9（数字）`（主键盘和小键盘，小键盘需 NumLock 开）、
  `q-o（Q W E R T Y U I O）`、`a-l（A S D F G H J K L）`，按顺序对应每页 9 个候选；当前方案打勾，
  点击立即生效并保存到 `keymap.ini` 的 `candidatekeys=1-9|q-o|a-l`。候选栏每格左上角实时显示当前方案的键；
  修改方案不会关闭模式或清掉正在输入的笔画。候选键只在有当前笔画时用于选字；若与笔画/通配映射冲突，
  映射优先，切换方案时程序会提示冲突的键。
- 按键优先级与共存：钩子里先查笔画映射；没有当前笔画时，其它键全部照常送给当前程序/系统输入法，
  不关闭模式。有当前笔画时，Esc 只取消当前笔画（模式仍开），候选键/翻页/删画等功能键处理候选，
  其它键先取消当前笔画，再照常送给当前程序。设置里映射到原功能键时状态栏会给出提醒。
- `Ctrl+Alt+B` 热键切换已移除（2026-12-17）；手动开关只走托盘图标（左键 / 右键菜单）和已有的
  `--toggle` 快捷方式，键盘输入不会再改变模式。
- 单实例：第二次启动 `BihuaIME.exe` 会打开命名事件 `Local\BihuaIME.Toggle` 通知第一个实例切换开 / 关，然后退出。
  桌面快捷方式带 `--toggle`：程序不在时启动并直接开启；已在运行时每点一次切换。
- Windows 11 不允许程序自己把图标固定到任务栏：桌面快捷方式右键 →「固定到任务栏」
  （或「显示更多选项」里找，或直接拖到任务栏）。固定后点击图标即可开关。

## 拷到别的电脑（绿色便携）

- 可移植：复制整个文件夹即可运行；`BihuaIME.exe` 是 AnyCPU 的 .NET Framework 4.x 程序，
  仅依赖 Windows 自带的 `System.Windows.Forms` / `System.Drawing`，不需要安装、不联网。
  Win10/11 一般自带 .NET Framework 4.8，32/64 位 Windows 都能跑；更老的系统需装 .NET Framework 4.x。
  只复制 exe 也能运行，但会没有 `使用说明.txt` 和你的 `keymap.ini`。
- 迁移状态：`keymap.ini` 会随文件夹走（本机当前是 Insert/Home/PgUp/Delete/End + PgDn 通配，候选键默认 `1-9`；要默认键位就删掉它）。
  开机自启（HKCU Run）、托盘 `IsPromoted` 设置和历史、桌面/任务栏 `--toggle` 快捷方式
  （.lnk 里是本机绝对路径）都不会随文件夹走；新电脑上要自己在托盘菜单勾「开机自动启动」，
  需要的话重新创建快捷方式。托盘图标常驻显示由程序自己设置，不用手动固定。
- 权限：普通使用不需要管理员，放在可写的普通用户目录（不要放 Low Mandatory Level 的沙盒/工作区目录）。
  若要在“以管理员身份运行”的窗口里捕获按键，本程序也要以管理员身份启动；部分全屏游戏/反作弊/
  受保护窗口和安全软件可能拦截全局键盘钩子。exe 目前没有数字签名。

## 重新生成字库

```powershell
npm install
node gen-data.js
```

数据来源：

- 笔顺：[cnchar](https://github.com/theajack/cnchar) 的 `cnchar-order`（6939 个汉字）
- 字频：[SUBTLEX-CH-CHR](https://www.npmjs.com/package/subtlex-ch-chr)（字幕语料字频，缺字频的字排后面）

五笔画归并：横/提 → 1，竖/竖钩 → 2，撇 → 3，点/捺 → 4，其余带转折、钩的复合笔画 → 5。

## 重新编译

本机 Windows 自带 .NET Framework 4 的 `csc.exe`，直接：

```powershell
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /target:winexe /out:BihuaIME.exe /codepage:65001 `
  /resource:bihua-data.txt,bihua-data.txt /win32icon:app.ico `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll BihuaIME.cs
```

## 调试

设置环境变量 `BIHUA_DEBUG=1` 再启动（或加命令行参数 `--debug`），会在 exe 同目录写
`bihua-debug.log`（异步写，不拖慢钩子）。平时不用设。`BihuaIME.exe --selftest 输出文件`
可以只跑字库加载 / 候选排序自检并退出。`--toggle` 让首次启动直接开启笔画模式。

## 实现上踩过的坑（改代码前先看）

- **不要给候选窗加 `WS_EX_NOACTIVATE`**：这台机器上给同一个进程的隐藏窗体加
  `WS_EX_NOACTIVATE` 后，整个进程的键盘输入会消失（低级钩子也收不到）。
  不抢焦点改用 `ShowWithoutActivation` + 拦截 `WM_MOUSEACTIVATE` 即可。
- 低级钩子回调必须极快：不要在里面写文件、更新托盘文字、弹窗。
  界面更新统一走 `BeginInvoke`，托盘文字也在 `UpdateUi` 里改。
- `SendInput` 发 Unicode（`KEYEVENTF_UNICODE`）会被自己的钩子看成 `VK_PACKET`
  （vk=231）；选字后发送时要用 `injecting` 标志让钩子跳过，否则选完一个字模式就退出了。
- 低级钩子回调会跑在安装它的线程（UI 线程）上，且钩子委托要保存在静态字段里。
- 候选窗创建时预建句柄（`window.Handle`），这样窗口没显示时也能 `BeginInvoke`。
- 取字库的字频排序时，编码完全相同的排最前，再按字频降序，日常首选字才顺手。
- **低完整性目录坑**：DSH 工作区目录带 `Mandatory Label\Low Mandatory Level`，从那里
  启动的 exe 进程是 Low(0x1000)，低级钩子收不到 DSH(Medium, 0x2000) 的按键。
  用 `icacls 目录` 看标签；把程序放到普通目录（本机 `文档\BihuaIME`）启动就是 Medium。
  不要为此加 `requireAdministrator` manifest：每次弹 UAC，还在这台机器上被 SmartScreen
  卡住；普通权限 + 普通目录就够用。
- 任务栏开关 = 单实例 + 命名事件：第一个实例创建 `EventWaitHandle("Local\\BihuaIME.Toggle")`
  并起后台线程等待；第二个实例（快捷方式带 `--toggle`）在 mutex 抢失败后 `OpenExisting` + `Set` 就退出，
  第一个实例 `BeginInvoke` 到 UI 线程调用 `ToggleMode()`。第一次带 `--toggle` 启动则直接 `StartActiveMode()`。
- 设置面板打开时把 `paused=true`、`ClearComposition()`（以前是 `ExitMode()`），否则在对话框里按的键会被
  全局钩子吞掉；现在模式保持开启，设置完继续生效。保存后 `KeyMap.Keys` 立即生效，钩子用
  `KeyMap.StrokeForVk(vk)` 查表。旧的固定别名 H/S/P/D/Z 已去掉，需要的话由用户在设置里自行映射。
- 全键映射：`KeyMap.IsAllowed` 只挡鼠标键、Ctrl/Alt/Shift/Win 纯修饰键和 `VK_PACKET`；`KeyLabel` 给
  Insert/Home/PgUp/Delete/End/PgDn/Backspace/Enter/方向键/F1-F24 等键帽名。钩子里笔画映射判定在 Esc/功能键之前，
  所以映射到功能键时优先当笔画；设置面板对映射功能键会给出提醒。设置里取消捕捉改成“再点一次本行按钮”，
  故 Esc 也能被捕捉；Esc 被映射后只当笔画键，不能再取消当前笔画。提示始终显示点托盘图标切回系统输入。
  提示条最大宽度放宽到屏幕工作区（容纳长键名），候选窗宽度不受影响。
- 候选键：`KeyMap.candidateMode` 保存当前方案（0=`1-9`、1=`q-o`、2=`a-l`，旧配置缺省为数字）；
  `CandidateIndexForVk` 在数字方案下同时接受主键盘/小键盘数字，在字母方案下只接受对应的一排字母；
  `CandidateKeyLabel` 供候选窗画标签。钩子里先查 `StrokeForVk` 再判 `IsCommandKey`，所以映射仍优先。
  `TrySetCandidateMode` 保存 `candidatekeys=` 时走完整配置写入，保留当前六个笔画键；`TryApply` 保存笔画时也会保留候选方案。
- **Win11 新托盘图标默认折叠在 ^ 里**：只建 `NotifyIcon` 不够；在 `HKCU\Control Panel\NotifyIconSettings`
  找 `ExecutablePath` 等于本 exe 的子键，写 `IsPromoted`=1（DWORD）。本机实测写完后图标立即出现在
  QQ 旁边的通知区域（可再 `tray.Visible=false/true` 触发重注册）；shell 首次建条目需要重试。
- 任务栏中间那个「笔」是桌面快捷方式钉上去的，不是托盘 NotifyIcon；右键它出来的是 Windows 自带的
  快捷方式菜单。QQ 式输入模式菜单在右下角通知区域的「笔」图标上。
- Win11 托盘可见性（`IsPromoted`）做的参考：[Fleet — Show the Fleet Desktop icon in the Windows taskbar](https://fleetdm.com/guides/show-fleet-desktop-tray-icon-on-windows)。
- 模式锁定（2026-12-17）：`active` 只在 `ToggleMode()` 里改；键盘回调里已删除“其它键退出”和 Esc 退出，
  `Ctrl+Alt+B` 热键分支也删了。新增 `ClearComposition()` 只清 code/candidates/提示，不动 active；
  没有当前笔画时非映射键全部 `CallNextHookEx`；有当前笔画时 Esc 清当前笔画并吞掉 Esc，其它非命令键清当前笔画后
  仍放行（和系统输入法共存），原命令键继续选字/翻页/删画。设置窗口打开只 `paused`+清当前笔画，`active` 保持。
  回调里加 `swallowUp.Contains(vk)` 防止按住 Esc 等键时自动重复穿透。

## 许可证

本项目以 [GNU General Public License v3.0](LICENSE) 发布。

字库数据由 cnchar-order 与 SUBTLEX-CH 生成，归各自原作者所有。
