# 电池充电上限 · Battery Charge Limit（Windows 版 v1.1.0）

**仅适用于 REDMI Book Pro 16 2025（TM2409，Bitland MIFS 固件）本机型号**的 Windows 充电阀门与性能模式工具，
是 Linux 版 `battery-charge-limit`（`acpi_call` + `power 80`）的 Windows 原生实现。**不支持其他机型。**

![主界面](docs/ui-battery.png)

- **Windows 11 Fluent 界面**：浅色 Mica 风格、跟随系统强调色（本机为微软蓝 `#0078D4`）、`Segoe UI Variable` + 微软雅黑 UI、设置卡片、单选/开关/按钮均按 WinUI 规格；左侧导航为 电池 / 性能 / 诊断 / 关于。
- **充电上限**：六档（40 / 50 / 60 / 70 / 80 / 100%），写入后从固件回读校验；后台守护服务每 2 秒校验一次，开机、唤醒、电源切换或 EC 重置后自动恢复。
- **性能模式**：读取并切换固件性能档位（`CMD 0x08`），写入后回读；档位按供电与适配器能力提供——**电池：智能 / 快速 / 节能；100W PD 等非 140W 适配器：安静 / 智能 / 快速；140W 适配器：安静 / 智能 / 狂暴**。详见 [性能模式说明](docs/performance-modes.md)。
- **单文件 EXE 安装器**：`BatteryChargeLimit-Setup-1.1.0.exe` 内嵌主程序、CLI、LICENSE 与 DISCLAIMER.md；标准安装向导（欢迎 → 许可协议 → 安装选项 → 进度 → 完成）。安装选项页可**直接编辑或用“浏览…”选择安装目录**（默认 `C:\Program Files\BatteryChargeLimit`），默认创建**桌面图标**、开始菜单快捷方式，并注册到 Windows“应用和功能”。
- **命令行 `bcl`**：普通终端即可使用（无需管理员），支持充电上限、性能模式、自动应用、状态、自检、重新应用。
- **无需内核驱动 / DKMS / Secure Boot / MOK / WebView**：只调用厂商 ACPI-WMI 接口 `MiCommonInterface.MiInterface`。

> 已在 **REDMI Book Pro 16 2025（TM2409）**、Windows 11 26100、BIOS `RMAAR6B0P0808` 上实测：
> 充电 40/50/60/70/80/100 全部回读正确；80% 上限时充电电流从约 7.6 W 降为 0，切回 100% 后恢复充电；
> 性能模式三阶段全部在界面中实测通过——电池（智能 / 快速 / 节能）、100W PD（安静 / 智能 / 快速）、140W（安静 / 智能 / 狂暴），每档均回读一致。

> [!IMPORTANT]
> **支持范围（仅限本机型号）**：本项目仅针对 **REDMI Book Pro 16 2025（TM2409）** 开发并在该机实测，
> 不对其他小米 / REDMI 机型或不同 BIOS 固件提供兼容保证，也不接受其他机型的适配请求。
>
> **许可与免责声明**：本项目源码公开，仅限**个人学习、研究与非商业用途**使用、修改和分发，**严禁任何商业用途**（见 [LICENSE](LICENSE)，NCL-1.0）。本软件直接写入固件/EC 接口，可能造成硬件或保修方面的风险，**按「现状」提供、无任何担保**，使用前请完整阅读 [免责声明](DISCLAIMER.md)。

---

## 一、安装（标准 EXE 安装流程）

双击 **`BatteryChargeLimit-Setup-1.1.0.exe`**（发布压缩包内），按向导完成：

1. **欢迎页** → “下一步”；
2. **许可协议**：阅读非商业许可协议（NCL-1.0）摘要与免责提示，勾选“我接受非商业许可协议并已知悉免责声明”后才能继续；
3. **安装选项**：确认或修改安装位置（默认 `C:\Program Files\BatteryChargeLimit`；可在输入框中直接编辑，或点击“浏览…”选择任意可写目录，例如 `D:\software\UserApps\BatteryChargeLimit`），选择“创建桌面快捷方式”“创建开始菜单快捷方式”（默认都勾选）；
4. **安装**：UAC 管理员授权 → 释放程序文件、`LICENSE`、`DISCLAIMER.md`、bcl.exe，注册并启动守护服务，创建快捷方式，写入“应用和功能”卸载项，复制卸载程序；
5. **完成页**：可勾选“启动 电池充电上限”，点击“完成”打开应用。

![安装向导 · 许可协议页](docs/setup-license.png)

安装器会：

- 自动关闭正在运行的旧版界面并停止旧守护服务（升级/覆盖安装时）；
- 保留已有设置、日志与自动应用状态；首次安装默认上限 **80%**、自动应用开启；
- **支持自定义安装目录**：安装选项页的“安装位置”可编辑/浏览选择；所选目录写入卸载注册表的 `InstallLocation`，服务可执行文件、快捷方式、`bcl.exe` 与卸载程序都使用该目录。更改目录重新安装时，会迁移程序并清理旧目录中属于本软件的文件；
- 复制 `BatteryChargeLimit.Setup.exe` 到安装目录，作为未来的标准卸载程序；
- 在注册表 `HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit` 注册：显示名、版本、发布者、图标、安装位置、卸载命令、预计大小等。

### 桌面图标与快捷方式

- 安装后桌面出现 **“电池充电上限”** 图标（使用应用图标，目标为安装目录中的 exe）；开始菜单 Programs 下同样创建。桌面快捷方式会同时写入公共桌面与当前用户的实际桌面（例如桌面被重定向到 `D:\files\desktop` 时，两处都会创建）；开始菜单同理同时写入公共与当前用户 Programs。
- 可通过安装选项页取消（默认创建）；**静默安装始终创建桌面与开始菜单快捷方式**。
- 升级/重装会刷新快捷方式；卸载会移除它们。

### 静默 / 自动安装

```powershell
# 静默安装（默认创建桌面+开始菜单快捷方式，不自动启动界面）
.\BatteryChargeLimit-Setup-1.1.0.exe --silent
# 静默安装到指定目录（不指定 --dir 时沿用上次安装目录，首次安装为 Program Files 默认目录）
.\BatteryChargeLimit-Setup-1.1.0.exe --silent --dir "D:\software\UserApps\BatteryChargeLimit"
# 静默卸载（保留设置与日志）
"D:\software\UserApps\BatteryChargeLimit\BatteryChargeLimit.Setup.exe" --uninstall --silent
# 静默卸载并删除设置与日志
"D:\software\UserApps\BatteryChargeLimit\BatteryChargeLimit.Setup.exe" --uninstall --silent --purge
```

静默模式返回码：`0` 成功，`1` 失败；日志写入 `C:\ProgramData\BatteryChargeLimit\setup.log` 与 `install.log`。
图形卸载：设置 → 应用 → 已安装的应用 → **电池充电上限** → 卸载（或运行安装目录的 `BatteryChargeLimit.Setup.exe --uninstall`）。

### 安装位置与文件

> 默认安装目录为 `C:\Program Files\BatteryChargeLimit`；安装选项页可改为任意可写目录（如 `D:\software\UserApps\BatteryChargeLimit`）。实际目录记录在 `HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit` 的 `InstallLocation`，下文用 `<安装目录>` 表示。

| 路径 | 作用 |
| --- | --- |
| `<安装目录>\BatteryChargeLimit.exe` | Fluent 图形界面 + 托盘；`--service` 为服务入口 |
| `<安装目录>\bcl.exe` | 命令行客户端 |
| `<安装目录>\BatteryChargeLimit.Setup.exe` | 安装/卸载程序（“应用和功能”卸载项调用） |
| `<安装目录>\LICENSE` | 非商业许可协议（NCL-1.0）全文 |
| `<安装目录>\DISCLAIMER.md` | 免责声明全文 |
| `C:\ProgramData\BatteryChargeLimit\settings.json` | 充电上限与自动应用开关 |
| `C:\ProgramData\BatteryChargeLimit\status.json` | 守护服务状态（约每 2 秒更新） |
| `C:\ProgramData\BatteryChargeLimit\guard.log` | 守护/充电/性能操作日志（>1 MB 轮转 `.1`） |
| `C:\ProgramData\BatteryChargeLimit\install.log` / `setup.log` | 服务注册与安装器日志 |
| 服务 `BatteryChargeLimitGuard` | LocalSystem、开机自启、失败自动重启（5s/15s/30s） |
| 命名管道 `BatteryChargeLimit.Pipe` | 本机 GUI/CLI 与服务之间的 JSON RPC |

---

## 二、图形界面

界面采用自绘 Fluent 控件（GDI+），按逻辑像素编写，启动时按显示器 DPI / 工作区自适应缩放。

### 电池页

- **电池状态**：大号电量、供电/充电状态（如“已接通电源 / 已达上限 / 充到 80% 后停止充电”）、带 80% 刻度标记的电量条，以及固件上限、电池健康、电池型号。
- **充电上限**：6 个 WinUI 风格单选项（40/50/60/70/80/100%）。选择后点击右侧“应用”写入；按钮禁用时显示“已生效”。底部状态行给出来自固件的回读结果或差异提示，不再只显示“你点了什么”。
- **自动重新应用**：WinUI ToggleSwitch。开启时守护服务每 2 秒核对固件，发现被重置立即写回并回读；失败 10 秒后重试，读取失败 15 秒后重试；暂停后不再自动恢复。
- 蓝色 InfoBar 说明充电截止由 EC 固件执行、关闭窗口不会停止守护。

### 性能页

![性能页与智能模式说明](docs/ui-performance.png)

- 按当前供电/适配器能力展示 **三个** 档位，点击即切换并回读，不需要额外“应用”：
  - 未接通电源（电池）：**智能模式 / 快速模式 / 节能模式**；
  - 已接通非 140W 适配器（如 100W PD）：**安静模式 / 智能模式 / 快速模式**；
  - 已接通 140W 适配器：**安静模式 / 智能模式 / 狂暴模式**。
- 当前供电文本、可选档位、固件当前模式与回读状态显示在卡片内；“智能模式是怎么工作的？”InfoBar 解释供电策略与 DTT 机制。
- 若设备拒绝或回读不一致，会弹出错误提示并在状态行显示“切换失败”；不会假装成功。
- 页面不提供任意 TDP 瓦数，也不会修改 Windows 电源模式；Fn+K 或小米电脑管家改动后界面在 2 秒内同步显示固件实际值。
- 更完整的协议、档位实测、智能模式分析与公开代码清单见 **[docs/performance-modes.md](docs/performance-modes.md)**。

**性能模式一览**

| 代码 | 本应用名称 | 常见别名 | 何时提供（小米电脑管家策略） | 说明 |
| --- | --- | --- | --- | --- |
| `0x02` | 安静模式 | Quiet | 插电（非 140W / 140W） | 更低噪音的风扇策略 |
| `0x03` | 快速模式 | Turbo / Fast / Quick | 电池、非 140W 适配器 | 100W PD 等场景的快速模式 |
| `0x04` | 狂暴模式 | Extreme / Full-Speed / Beast | 仅 140W 适配器（需插电） | 最高性能释放 |
| `0x09` | 智能模式 | Auto / Smart | 所有场景 | 固件 + Intel DTT 自动功耗策略（默认） |
| `0x0A` | 节能模式 | Eco / Saver | 电池 | 优先续航，降低性能释放 |
| `0x01` | 均衡 | Balance | TM2409 不提供 | 固件接受写入但会忽略，本应用不提供 |

> 固件对部分“当前策略不提供”的代码也会接受（例如电池下写 `0x04` 可回读 `0x04`）；应用按 OEM 产品策略只显示应提供的三档。CLI 的 `bcl perf quiet` 等可作为高级用法显式写入任意受支持代码。

### 诊断页

![诊断与自检](docs/ui-diagnostics.png)

- 只读自检：后台服务、设备信息、WMI 实例、充电阈值读取、电池读取、性能模式、配置文件、自动应用状态、设定与固件一致性、最近一次应用（10 项；刚重启且无写入记录时为 9 项）。
- 按钮：打开日志、重新检测、立即重新应用（重新写入充电上限并再次自检）。
- 发现故障时给出黄色/红色状态与说明，不修改任何设置（“立即重新应用”除外）。

### 关于页

应用图标与版本、简介、快捷按钮“打开安装目录 / 打开日志目录”，以及设备与运行信息（机型、BIOS、守护服务账户、数据目录、版本）。

### 托盘与键盘

- 关闭窗口只退出前端，**守护服务继续运行**；最小化后托盘图标保留，右键可快速切换充电上限、开关自动应用、打开诊断或退出界面；首次最小化会有气泡提示。
- 键盘：电池页 `←`/`→` 切换档位、`1`–`6` 直接选择、`Enter`/`Space` 应用、`G` 开关自动应用、`F5` 刷新、`F1` 打开诊断、`Esc` 从诊断/性能页返回；性能页点击档位即可切换。

---

## 三、“智能模式”是怎么个智能法？

结论：**它是“EC 固件档位 + Intel DTT 动态功耗/散热策略”，不是识别具体应用的 AI。**

- `0x09` 只是 `CMD 0x08` 的一个预设：EC 把档位值交给 **Intel DTT（Dynamic Tuning Technology，前身 DPTF）**；据公开的 Linux 内核补丁讨论，固件把该值作为 OEM design variable 传给 DTT，DTT 按电源来源（AC/电池）为每个模式设置持续功耗（PL1）等策略。
- DTT 再依据平台供电、温度与负载在设定范围内动态调整 CPU/GPU 功耗预算与频率/散热，因此“智能”下实际 PL1 是浮动的，在性能与噪音/续航之间取折中。
- 公开社区测量（`AbyssMoon/micontrol-linux`，TM2409）：AC 下安静/智能/快速/狂暴的 DTT 持续功耗约为 **33 / 49–64 / 75 / 95 W**，电池下约为 **25 / 70 / 70 / 70 W**（智能档约 70W）。这些数值会随 BIOS、适配器、温度、驱动版本变化；本项目未独立测量功耗曲线。
- 它不读取“你正在用什么软件”，也不预测用户意图；小米宣传的“AI 调度”属于更高层的系统级软件概念，与 `0x08` 的智能档不是同一层面。
- 本应用只改 `0x08`，**不写 DTT 表、不改 Windows 电源模式、不设置任意 TDP 瓦数**；性能模式可能因重启、Fn+K、拔插电或小米电脑管家而变化，本应用不会在后台强制覆盖，以免与 OEM 软件/热键冲突。
- 本机三阶段实测均通过（详见 [实测记录](docs/live-test-2026-12-28.md)）：
  - 电池供电（`PowerOnline=False`，`ChargerFlag=0x01`）：菜单为 智能 / 快速 / 节能，写入 `0x09` / `0x03` / `0x0A` 后回读一致；
  - 100W PD（`PowerOnline=True`，`ChargerFlag=0x01`，`Charger140=False`）：菜单为 安静 / 智能 / 快速，写入 `0x02` / `0x09` / `0x03` 后回读一致；未显示狂暴；
  - 140W 适配器（`PowerOnline=True`，`ChargerFlag=0x00`，`Charger140=True`）：菜单为 安静 / 智能 / 狂暴，写入 `0x02` / `0x09` / `0x04` 后回读一致；未显示快速；
  - 三个阶段均已恢复为智能模式；`0x01`（均衡）写入被忽略。

详细分析、协议纠错（mode 在 `InData[4]` 而不是 `InData[6]`）和代码参考见 [docs/performance-modes.md](docs/performance-modes.md)。

---

## 四、命令行 `bcl`

安装后位于 `<安装目录>\bcl.exe`。普通终端即可（无需管理员）；如需直接输入 `bcl`，把该目录加入 PATH 或使用完整路径。下面的 `$bcl` 会自动读取注册表中的实际安装目录（默认安装时为 `C:\Program Files\BatteryChargeLimit`）。

```powershell
$installDir = (Get-ItemProperty "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit").InstallLocation
$bcl = Join-Path $installDir "bcl.exe"

& $bcl status              # 设定/固件回读/性能模式/电量/守护状态
& $bcl 80                  # 限制充电到 80%
& $bcl 100                 # 取消充电限制（也可 bcl disable / bcl set 70）
& $bcl test                # 只读自检
& $bcl auto on|off         # 启用/暂停自动重新应用
& $bcl reapply             # 立即按设定值重新应用充电上限
& $bcl perf                # 查看当前性能模式与适配器能力
& $bcl perf fast           # 切换性能模式：eco / quiet / smart / fast / beast
& $bcl version
& $bcl help
```

说明：`bcl perf quiet` 等在电池下也会被固件接受（本机实测），但界面只展示 OEM 策略下当前供电对应的三档；`fast` 属于 100W PD 等非 140W 适配器场景，`beast` 属于 140W 适配器场景。

输出示例：

```text
电池充电上限（Battery Charge Limit v1.1.0）
  设定上限：80%（自动应用：已启用）
  固件回读：80%（代码 0x01，状态 0x80）
  性能模式：智能模式（代码 0x09）· 未接通电源
  当前电量：76% · 正在使用电池
  电池健康：100%
  守护服务：v1.1.0 · NT AUTHORITY\SYSTEM
  最近应用：2026-12-28 17:02:13 · 手动设置：目标 80%，固件回读 80%
```

（无写入记录时“最近应用”省略。）自检 `bcl test` 的“性能模式”项会同时显示当前档位、供电与适配器能力（140W / 非 140W / 未接通电源）。

---

## 五、工作原理

### 5.1 充电上限

- Windows 用小米 ACPI-WMI 映射 `ACPI\PNP0C14\MIFS` 暴露 `root\wmi:MiCommonInterface.MiInterface`。32 字节 `InData`：

```text
偏移:   0    1    2    3    4    5    6    7    8..31
       00   FB   00   10   02   06   值   00   00...   (SET 充电阈值)
       00   FA   00   10   02   00   00   00   00...   (GET 充电阈值/性能模式)
```

- 充电阈值：`SET 0xFB 00 10 02 00 code` → 等待 150ms → `GET` 两次（0xFA）使能 → `GET` 回读；关闭：`SET code=0` → 等待 → `GET`，最多 3 轮。回读 `OutData[1]==0x80` 且档位一致才算成功。
- 映射：40/50/60/70/80/100% → `0x08/0x07/0x06/0x05/0x01/0x00`；回读 `0x04` 也视作 80%。90% 固件不支持。
- 性能模式（`CMD 0x08`）的写入值在 `InData[4]`（arg），与充电组的 arg2（InData[6]）不同；写入后 GET 回读确认。详见 [docs/performance-modes.md](docs/performance-modes.md)。
- 达到充电上限后，Windows 显示“已接通电源，未充电/已达上限”是正常的；截止由 EC 执行。

### 5.2 架构

```text
┌────────────────────────────┐    本地命名管道 (JSON, 仅本机)    ┌──────────────────────────────────────┐
│ BatteryChargeLimit.exe     │ ───────────────────────────────▶ │ BatteryChargeLimitGuard (LocalSystem)│
│ Fluent GUI + 托盘          │ ◀─────────────────────────────── │  ├─ 守护线程：每 2s 校验/重应用充电上限 │
├────────────────────────────┤                                   │  ├─ 管道 RPC：status/set/setperf/...  │
│ bcl.exe 命令行             │ ───────────────────────────────▶ │  └─ MiCommonInterface (WMI)          │
└────────────────────────────┘                                   └──────────────────────────────────────┘
                                                                              │
                                                                              ▼
                                                             EC 固件（充电阈值 / 性能档位）
```

- 所有 WMI 访问与充电配置写入都在服务里用一把锁串行执行；GUI/CLI 不直接写 EC。
- 守护循环只在 `AutoApply=true` 时校验/写入充电上限；**性能模式不做后台自动覆盖**。每次状态采集还会读取性能模式与适配器标志。
- 设置保存于 `settings.json`：`{"LimitPercent":80,"AutoApply":true}`；服务重启后沿用。

---

## 六、自检与排查

```powershell
$installDir = (Get-ItemProperty "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit").InstallLocation
& (Join-Path $installDir "bcl.exe") test
```

自检为只读，不会改变阈值；正常时约 10 项全部 `[ OK ]`。`最近一次应用` 仅在本次服务启动后有写入时出现；“自动重新应用”在暂停时按设计显示 `[WARN]`，不算失败。GUI 诊断页提供同样信息与“立即重新应用”。

| 现象 | 原因 / 处理 |
| --- | --- |
| 界面显示“后台守护服务未运行” | 服务未安装或已停止。在引导页点击安装；管理员终端 `Start-Service BatteryChargeLimitGuard`；或重新运行 Setup（更新/修复）。 |
| 性能页在电池下只有三档 / 没有 140W 狂暴 | 设计如此：按供电与适配器能力提供选项；插电并满足适配器能力后菜单会自动变化（2 秒刷新）。 |
| 快速/狂暴切换失败 | 确认已插电且适配器能力满足（快速：非 140W，如 100W PD；狂暴：140W）；固件拒绝时会保留原档并提示，回读为准。 |
| 性能模式变化后过一会儿又变回去 | 可能是 Fn+K、小米电脑管家或其他工具在改；本应用不会自动覆盖性能模式。 |
| 设置充电上限失败 / 回读不一致 | 查看 `guard.log`、诊断页并重试“立即重新应用”；部分机型固件只接受部分档位（本机六档均实测可用）。 |
| 找不到 MiCommonInterface | 非受支持的机型/固件或 WMI 异常；管理员终端 `Get-CimInstance -Namespace root\wmi -ClassName MiCommonInterface` 检查。 |
| 安装/卸载失败 | 查看 `C:\ProgramData\BatteryChargeLimit\setup.log`、`install.log`；确认没有安全软件拦截；Setup 界面错误页会显示日志路径并可“重试”。 |
| “应用和功能”里图标/版本不对 | 重新运行 Setup 更新；注册表项由安装器写入。 |
| 安装后桌面没有图标 | 安装选项页是否取消了“创建桌面快捷方式”；重新运行 Setup 并勾选，或静默安装。快捷方式会同时写入公共桌面 `C:\Users\Public\Desktop\电池充电上限.lnk` 与当前用户的实际桌面（例如 `D:\files\desktop`）。 |

手动检查：

```powershell
sc.exe query BatteryChargeLimitGuard
Get-Content "$env:ProgramData\BatteryChargeLimit\guard.log" -Tail 20 -Encoding UTF8
Get-Content "$env:ProgramData\BatteryChargeLimit\status.json" -Raw -Encoding UTF8
Get-ItemProperty "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\BatteryChargeLimit"
Get-ChildItem $installDir
```

> Windows PowerShell 5.1 读取 UTF-8 无 BOM 的日志/状态时请加 `-Encoding UTF8`。

---

## 七、卸载

标准方式：**设置 → 应用 → 已安装的应用 → 电池充电上限 → 卸载**；Windows 会调用安装目录中的 `BatteryChargeLimit.Setup.exe --uninstall` 并弹出 Fluent 卸载向导。

- 卸载器会关闭运行中的界面、停止并移除守护服务、删除桌面与开始菜单快捷方式、删除程序文件与“应用和功能”注册项。
- **只删除本软件自己的文件**（`BatteryChargeLimit.exe`、`bcl.exe`、`BatteryChargeLimit.Setup.exe`、`LICENSE`、`DISCLAIMER.md`）；若安装目录中还有用户自己的其它文件，会原样保留，并且仅当目录为空时才移除该目录。
- 卸载页可勾选“同时删除设置与日志（C:\ProgramData\BatteryChargeLimit）”；默认保留设置与日志。
- 固件会保留当前充电上限与性能档位，卸载后不再自动维护；需要恢复 100% 充电时请先在应用中选择“不限制”并应用，或卸载后重装设为 100%。
- 卸载程序自身会在退出后删除自身文件，并在目录为空时移除安装目录（通过一个隐藏的延迟清理命令完成，不做递归删除）；若目录仍短暂存在，稍等几秒即可。
- 命令行：`"...\BatteryChargeLimit.Setup.exe" --uninstall [--silent] [--purge]`。

---

## 八、安全性与权限

- 守护服务以 `LocalSystem` 运行（访问受 ACL 保护的 WMI 固件接口需要）；它只执行：应用充电上限、读取状态/性能模式/电池、受限的本机 RPC。没有 Shell、文件或通用 WMI 执行接口。
- GUI 与 CLI 以普通用户运行，通过命名管道提交白名单命令（`status`、`set`、`setautoapply`、`reapply`、`setperf`、`selftest`）；性能模式只接受 5 个代码。
- 命名管道授权给已认证的本机用户；服务读取请求前调用 `GetNamedPipeClientComputerName` 并拒绝非本机来源，故只接受本机客户端；不监听 TCP/UDP 端口。
- 安装器为单文件 EXE，内嵌程序/CLI/LICENSE，不下载任何内容；需要一次 UAC 提权（注册服务、写 Program Files 与快捷方式）。
- 未签名；请核对发布包 SHA-256（`SHA256SUMS.txt` 与压缩包哈希）后使用。
- 私有 ACPI-WMI 接口由小米固件提供；升级 BIOS 后若方法变化可能失效。

---

## 九、源码与构建

```powershell
# 需要：Windows 10/11 自带 .NET Framework 4.8 (csc.exe) 与 PowerShell 5.1+
.\build.ps1            # 生成 dist\BatteryChargeLimit-Setup-1.1.0.exe 与 BatteryChargeLimit-Windows-v1.1.0.zip
.\build.ps1 -SkipZip   # 只构建，不打包
```

- 编译器：`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（C# 5）；无需 .NET SDK、Node、Rust、Go。
- 运行时：.NET Framework 4.8（Windows 11 自带）。
- 依赖：仅 .NET Framework 自带程序集（WinForms、System.Management、System.ServiceProcess、System.Web.Extensions 用于 JSON、Microsoft.CSharp 用于 WScript.Shell 快捷方式 COM）。
- 目录：

```text
src\Core\      协议(充电+性能)、模型、设置/日志、电池读取、守护服务、管道、服务安装助手
src\Ui\        Fluent 主题/绘图/图标（主程序与安装器共用）
src\Gui\       Fluent 界面（电池/性能/诊断/关于）、托盘、输入、入口
src\Cli\       bcl 命令行
src\Setup\     单文件 EXE 安装器（引擎 + Fluent 向导：许可/选项/完成/卸载）
assets\        app.ico、预览 PNG、图标生成脚本、资产说明
docs\          新界面截图、性能模式协议与分析
dist\          构建产物（Setup 安装器 + 文档）
```

### 设计取舍与已知限制

- **支持范围（仅限本机型号）**：只支持 **REDMI Book Pro 16 2025（TM2409）** 的 Bitland MIFS `MiCommonInterface` 协议，本机已实测充电与电池下性能三档。其他机型的档位集合与协议实现不同（例如有的只接受 Balance/Quiet），本应用针对 TM2409 固定呈现策略，**不支持其他型号，也不提供跨机型适配**；如非本机型号，错误会显示固件/回读结果。
- **性能模式仅在当前供电策略下展示三档**；固件实际接受更多代码（CLI 可显式写），不提供任意 TDP。
- **未在本次测试中验证**：各性能档位的实际 PL1/CPU 功耗、温度与风扇噪音曲线（仅验证档位写入、固件回读与充电状态；充电功率不等同于 CPU PL1）；性能模式的自动恢复（未设计，避免冲突，防与 Fn+K/小米电脑管家冲突）。
- **标准安装器的 GUI 点击测试**：受提权窗口自动化限制，安装向导的欢迎/许可/完成页已实际渲染检查；带可编辑安装路径与“浏览…”按钮的选项页、最终“完成→启动”点击未逐步自动化。自定义路径的选择结果由安装引擎通过 `--dir` 端到端验证（见下方验证摘要）；GUI 选项页与静默模式共用同一套 `SetupEngine.Install` / `ValidateInstallDir`。
- **界面为中文**；浅色主题，跟随系统强调色；不提供深色主题切换。自绘 UI 无 UI Automation 控件树（键盘快捷键已提供）。
- **卸载/重装清理**：安装器与卸载器通过隐藏 cmd 延迟删除自身/目录，某些安全软件可能拦截；若残留安装目录，稍后手动删除即可（README 排查节说明）。

---

## 十、验证摘要（2026-12-28，本机）

- **安装器 v1.1.0（自定义安装目录）**：从 `C:\Program Files\BatteryChargeLimit` **静默迁移安装**到 `D:\software\UserApps\BatteryChargeLimit`（`--dir`）；保留设置（80%、自动开启）；服务 `BatteryChargeLimitGuard` 的 `binPath`、卸载注册表 `InstallLocation` / `DisplayIcon` / `UninstallString` / `QuietUninstallString`、应用内“打开安装目录”均解析到新目录；旧目录中本软件文件已清理且空目录已移除；4 个快捷方式（公共桌面、实际桌面 `D:\files\desktop`、公共/用户开始菜单）全部指向新 exe；`bcl test` 9 项全部通过。
- **卸载安全与重装**：安装目录内放置 `user-keep.txt` 后运行安装目录内 `Setup.exe --uninstall --silent`，服务、卸载注册表、4 个快捷方式、本软件文件与本程序自身均被移除，`user-keep.txt` 原样保留且目录不被递归删除；配置/日志按默认保留。随后重装到同一目录，`user-keep.txt` 仍保留，服务和快捷方式恢复；测试文件已手动清理。
- **安装器早期验证**：从 v1.0.0 旧安装静默升级成功；桌面/开始菜单快捷方式指向安装目录 exe；卸载注册信息正确；`BatteryChargeLimit.Setup.exe` 复制到安装目录。
- **标准卸载**：旧版 `Program Files` 安装的静默卸载已验证服务、安装目录、快捷方式、卸载注册项全部移除，配置/日志按默认保留。
- **充电上限**：六档全部回读一致；80% 时充电约 7.6 W → 0，恢复 100% 后重新充电；外部改写后约 1 秒内自动恢复 80%。
- **性能模式（三阶段现场实测，界面点击 + 服务/固件回读）**：
  - 电池供电：菜单 智能 / 快速 / 节能；点击快速 → `0x03`、节能 → `0x0A`、智能 → `0x09`，全部通过；
  - 100W PD：`PowerOnline=True`、`ChargerFlag=0x01`、`Charger140=False`；菜单 安静 / 智能 / 快速；安静 → `0x02`、智能 → `0x09`、快速 → `0x03`，全部通过；没有出现狂暴；
  - 140W 适配器：`PowerOnline=True`、`ChargerFlag=0x00`、`Charger140=True`；菜单 安静 / 智能 / 狂暴；安静 → `0x02`、智能 → `0x09`、狂暴 → `0x04`，全部通过；没有出现快速；
  - 每阶段结束恢复智能模式；充电上限在 140W 阶段 79% 时正确停止充电（上限 80%）。完整记录见 [docs/live-test-2026-12-28.md](docs/live-test-2026-12-28.md)。

---

## 十一、来源与致谢

协议与机型结论参考了以下公开资料及本机实测；代码为本项目独立实现，未复制第三方源码：

- 本机 Linux 版 `battery-charge-limit`（`acpi_call` + `WMAA`）与 Arch Wiki [Xiaomi RedmiBook Pro 16 2025 — Charge Limit](https://wiki.archlinux.org/title/Xiaomi_RedmiBook_Pro_16_2025#Charge_Limit)
- [poglazov/redmi-book-charge-limit](https://github.com/poglazov/redmi-book-charge-limit)：同机型 80/100 行为与 `MiCommonInterface` 序列交叉确认
- [Oksion/XiControl](https://github.com/Oksion/XiControl)：MIFS WMI 协议、档位与字段文档（GPL-3.0；项目已独立实现）
- [xmdhs/micontrol](https://github.com/xmdhs/micontrol)、[Momo-ProMax/mitool](https://github.com/Momo-ProMax/mitool)：性能模式与守护思路参考
- [tdvk-hue/redmibook-pro-16-2025-linux](https://github.com/tdvk-hue/redmibook-pro-16-2025-linux)：TM2409 专用 WMI 协议表与模式编码
- [AbyssMoon/micontrol-linux](https://github.com/AbyssMoon/micontrol-linux)：TM2409 的 DTT 功耗测量与模式说明
- 公开 Linux 内核补丁讨论 `platform/x86: bitland-mifs-wmi`（2026-11）：固件把 `SystemPerMode` 作为 OEM design variable 传给 Intel DTT
- [ZhaoBan1124/Xiaomi-LocalPerformance](https://github.com/ZhaoBan1124/Xiaomi-LocalPerformance)：TM2409 上复用原厂组件的方案参考
- 其他：`Xiaomi PC Manager Lite` 等社区项目

### 贡献者（Contributors）

- **DeepSeek** — 本项目开发协助

### 许可与免责声明

本项目采用 [非商业许可协议（NCL-1.0）](LICENSE)：源码公开，允许个人学习、研究、审计及**非商业用途**下的使用、修改与分发；**禁止任何商业用途**（销售、收费分发、商用集成、付费托管/SaaS、企业商业部署等），商业使用需另行取得书面授权。因限制商业用途，本许可不属于 OSI 认证的开源许可。

本软件按「现状」提供，不附带任何担保；直接读写固件/EC 接口存在电池、系统与保修风险，作者不承担任何责任。完整条款见 [LICENSE](LICENSE) 与 [DISCLAIMER.md](DISCLAIMER.md)。

---

## 十二、版本

- **v1.1.0（2026-12-28）**：Fluent（Windows 11 风格）界面；新增 **性能**页与 `bcl perf` 命令（电池：智能/快速/节能；100W PD：安静/智能/快速；140W：安静/智能/狂暴）；单文件 Fluent `Setup.exe` 标准安装向导（许可协议、安装选项、桌面/开始菜单快捷方式、应用和功能注册、图形卸载器）；正确使用 `CMD 0x08` 的 `InData[4]` 参数并回读；更新文档/截图。
- **v1.0.0（2026-12-28）**：首个 Windows 版本（深色界面、旧脚本安装器、充电上限与守护、CLI、诊断）；已被本版取代。
