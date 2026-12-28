# REDMI Book Pro 16 2025（TM2409）性能模式：协议、档位策略与“智能模式”分析

> 更新：2026-12-28 · 本机：REDMI Book Pro 16 2025（TM2409），BIOS RMAAR6B0P0808，Windows 11 26100

## 1. 结论

- 这台笔记本确实可以通过 **`root\wmi:MiCommonInterface.MiInterface` 的 `CMD 0x08`** 调节性能档位，和充电上限走同一套 Bitland MIFS 固件接口，无需内核驱动。
- 本项目 **v1.1.0 已集成性能模式**：应用内有“性能”页，`bcl perf` 命令也可用；写入后以再次 `GET 0x08` 的回读值为准。
- 档位不是固定的五选一，而是随供电与适配器能力提供三个选项（与小米电脑管家一致）：

  | 供电 / 适配器 | 提供的三个选项 | 说明 |
  | --- | --- | --- |
  | 电池供电（未插电） | **智能 / 快速 / 节能** | 用户确认的产品策略；本机电池状态下已实测可切换这三档 |
  | 已插电，非 140W 适配器（如 100W PD） | **安静 / 智能 / 快速** | 100W PD 等用快速模式；需插电 |
  | 已插电，140W 适配器 | **安静 / 智能 / 狂暴** | 140W 适配器才解锁狂暴模式 |

- **本应用按上述策略只展示当前供电下应提供的三个档位**。固件本身目前对更多代码也接受（例如本机在电池下写入 `0x04` 也会回读为 `0x04`），所以“哪些档位可用”是小米电脑管家的产品策略，不是固件强制限制；应用按策略隐藏不应出现的档位，避免与 OEM 行为不一致。
- “智能模式”（`0x09`）**不是识别前台应用或预测用户意图的 AI**。从公开逆向资料看，它是固件预设档位：EC 把档位值交给 **Intel DTT（Dynamic Tuning Technology）**，由 DTT 按供电、温度、负载动态调整 CPU/GPU 持续功耗（PL1 等）与散热策略，在性能与噪音间自动取值。详见第 4 节。

## 2. 协议细节（含一个关键修正）

### 2.1 CMD 0x08 性能模式

32 字节请求（`InData`）：

```text
offset:   0    1    2    3    4    5    6    7    8..31
GET :    00   FA   00   08   00   00   00   00   00...
SET :    00   FB   00   08  mode  00   00   00   00...
```

- **关键：mode 放在 `InData[4]`（arg），不是 `InData[6]`。** 这是本机调试时踩过的坑：放在 `InData[6]` 时固件仍回 `0x80`，但实际忽略写入，`GET` 始终返回原模式。修正到 `InData[4]` 后，写入立即生效并可回读。
- `GET 0x08` 成功响应示例：`[00 80 00 08 09 00 00 00]` → `OutData[1]=0x80` 成功，`OutData[3]=0x08` 回显命令，`OutData[4]=mode`。
- `SET 0x08` 成功时 `OutData[1]=0x80`；但 **不要**用 SET 响应的其它字节判断当前模式，必须再发一次 GET 看 `OutData[4]`。
- 模式代码：

  | 代码 | 本应用名称 | 其它项目/别名 | 说明 |
  | --- | --- | --- | --- |
  | `0x02` | 安静模式 | Quiet | 低噪音风扇策略 |
  | `0x03` | 快速模式 | Turbo / Fast / Quick | 100W PD 等非 140W 适配器场景 |
  | `0x04` | 狂暴模式 | Extreme / Full-Speed / Beast | 140W 适配器场景；公开资料称 Linux 端 Full-Speed/Extreme 需 140W+ |
  | `0x09` | 智能模式 | Auto / Smart | 固件 Auto/Smart，见第 4 节 |
  | `0x0A` | 节能模式 | Eco / Saver | 降低性能释放；可能伴随键盘背光/亮度变化 |
  | `0x01` | 均衡 | Balance | 在 TM2409 上写入被接受但回读仍为原值（被忽略）；本应用不提供该档 |

### 2.2 适配器能力标志

- `GET 0x10/0x03`（充电组 sub 3）：`OutData[6]` 为适配器能力标志。
  - `0x00`：接入 **140W 或更高**的适配器；
  - `0x01`：较弱适配器或未接适配器（本机电池状态下读到 `0x01`）。
- 本应用用 `PowerOnline`（电池供电状态）+ 该标志决定性能页的可用档位：未插电 → 智能/快速/节能；插电且标志 `0x01` → 安静/智能/快速；插电且标志 `0x00` → 安静/智能/狂暴。
- `GET 0x10/0x06`（适配器瓦数）在本机 TM2409 上读取返回非 `0x80`（不可用），因此不依赖它；只用能力标志。
- 140W/100W 档位策略与 Linux 项目、用户确认一致；**2026-12-28 傍晚已完成三阶段现场实测**：
  - 100W PD：`PowerOnline=True`、`ChargerFlag=0x01`、`Charger140=False` → 菜单 安静 / 智能 / 快速，无狂暴；
  - 140W 适配器：`PowerOnline=True`、`ChargerFlag=0x00`、`Charger140=True` → 菜单 安静 / 智能 / 狂暴，无快速。

## 3. 本机实测记录（2026-12-28）

### 3.1 电池供电（2026-12-28 17:39–17:42）

环境：电池供电（`PowerOnline=False`，电量约 64–65%），`GET 0x10/0x03 => 0x01`。

```text
GET perf (0x08)              => status=80 out4=09      (智能)
SET arg=02 (安静)             => status=80; GET => 02
SET arg=03 (快速)             => status=80; GET => 03
SET arg=04 (狂暴)             => status=80; GET => 04
SET arg=0A (节能)             => status=80; GET => 0A
SET arg=09 (智能)             => status=80; GET => 09
SET arg=01 (均衡)             => status=80; GET => 09  (未改变，被忽略)
```

（以上 SET 均使用 `InData[4]=mode`。）

- CLI 实测：`bcl perf fast` → 回读 `0x03`；`bcl perf eco` → `0x0A`；`bcl perf quiet` → `0x02`；`bcl perf smart` → `0x09`；最后恢复智能。
- 界面实测（电池供电）：性能页只显示 **智能模式 / 快速模式 / 节能模式** 三行；点击逐一切换并回读正确（快速 0x03 → 节能 0x0A → 智能 0x09）；服务端日志记录每次成功写入。
- 结论：**电池三档已在本机实测可用**。
- 当日 16:45 左右在电池下曾出现全部 SET 回读不变的现象，根因是当时把 mode 写到了 `InData[6]`；与供电无关，修正为 `InData[4]` 后恢复。

### 3.2 100W PD（2026-12-28 17:45–17:49）

- 接入 100W PD 后：`PowerOnline=True`、`Charging=True`、`ChargerFlag=0x01`、`Charger140=False`，充电功率约 49–62 W（电池充电功率，不是 CPU PL1），电量约 65–69%。
- 界面自动从“智能 / 快速 / 节能”切换为 **安静模式 / 智能模式 / 快速模式**，**没有狂暴模式**；卡片标题显示“当前供电：已接通非 140W 适配器（如 100W PD）”。
- 点击实测：安静 → 回读 `0x02`；智能 → 回读 `0x09`；快速 → 回读 `0x03`；全部成功，恢复智能。

### 3.3 140W 适配器（2026-12-28 17:51–17:57）

- 换上 140W 适配器后：`PowerOnline=True`、`Charging=True`、`ChargerFlag=0x00`、`Charger140=True`，充电功率约 87–95 W，电量约 70–79%。
- 界面自动切换为 **安静模式 / 智能模式 / 狂暴模式**，**没有快速模式**；卡片标题显示“当前供电：已接通 140W 适配器”。
- 点击实测：安静 → 回读 `0x02`；智能 → 回读 `0x09`；狂暴 → 回读 `0x04`；全部成功，恢复智能。
- 恢复智能时电量 79%、充电已被 80% 上限截止（`Charging=False`），验证了 140W 供电下充电守护也正常。

完整逐次记录见 [live-test-2026-12-28.md](live-test-2026-12-28.md)。

## 4. “智能模式”到底怎么个智能法？

### 4.1 我掌握的事实

1. **它是固件档位，不是应用层 AI。** `0x09` 只是 `CMD 0x08` 的一个预设值；调用后寄存器/EC 状态回到智能档。应用无法通过 `0x08` 指定 PL1/PL2 瓦数或识别某个程序。
2. **固件把档位交给 Intel DTT。** 公开的 Linux 内核补丁讨论（`platform/x86: bitland-mifs-wmi`，2026-11）明确提到：这类固件将 `SystemPerMode` 的档位值作为一个 **OEM design variable** 传给 Intel DTT；DTT 数据表中的模式名称与各模式的持续封装功耗（PL1）按电源来源（AC / 电池）设置。
3. **DTT 负责“动态”部分。** Intel Dynamic Tuning Technology（DTT，前身 DPTF）运行在 Windows 上（Linux 侧为 `intel_dptf`/`thermald` 等），依据平台功耗、温度、负载、供电状态等遥测，在固件/BIOS 给定的约束内动态调整 CPU/GPU 功耗预算、频率与散热策略。因此“智能”档下实际 PL1 会随负载、温度、适配器能力浮动，而不是一个固定瓦数。
4. **TM2409 的公开量化数据（来自 `AbyssMoon/micontrol-linux` README，待独立复核）：**

   | 电源 | 安静 | 智能（Auto） | 快速（Turbo） | 狂暴（Maximum） |
   | --- | --- | --- | --- | --- |
   | 插电（AC） | ~33 W | ~49–64 W（动态） | ~75 W | ~95 W |
   | 电池 | ~25 W | ~70 W | ~70 W | ~70 W |

   这些是社区在 TM2409 上读取 DTT 策略得到的 PL1 大致值；实际值会随 BIOS、适配器、温度、功耗设置与 OS 驱动版本变化。本项目没有在本机独立测量各档的 PL1/温度/噪音曲线。
5. **它与 Windows 电源模式独立。** 本应用只改 `0x08`，不会写 Windows 电源计划 / Overlay / EPP；两者可以组合使用，但效果不是简单相加。Fn+K 或小米电脑管家也可以改 `0x08`，本应用不会在后台强制覆盖性能模式。
6. **“AI 调度”是更高层的营销/软件概念。** 小米宣传的 AIPC 引擎/AI 调度可能包含应用感知、场景识别、线程/前台调度等系统级功能（这些不由 `0x08` 暴露）；本项目没有证据表明 `0x09` 本身会识别前台应用。把 `0x09` 理解为“固件 + DTT 的自动功耗策略”更准确。

### 4.2 一句话回答

“智能模式”是让 **EC 固件 + Intel DTT** 代替用户手动选档：固件告诉 DTT 当前是智能档，DTT 在 OEM 设置的功耗/热约束内，根据负载、温度与供电情况动态调整持续功耗和散热，得到一个性能与噪音/续航的折中。它不读取“你正在用什么软件”，也不预测用户意图；离真正的应用感知 AI 调度还有距离。

> 局限：Intel DTT 的具体算法、TM2409 的 DTT 数据表与固件内部阈值并非公开文档；以上基于公开逆向/内核讨论与社区测量，不是厂商官方说明。

## 5. 可参考 / 可用的公开代码

| 项目 | 语言/平台 | 与本机关系 | 备注 |
| --- | --- | --- | --- |
| [tdvk-hue/redmibook-pro-16-2025-linux](https://github.com/tdvk-hue/redmibook-pro-16-2025-linux) | Rust/C + Linux 驱动 | **直接针对 TM2409** | `redmi_tm2409` DKMS 驱动 + `redmi-ctrl perf saver/quiet/smart/turbo/extreme`；README 有完整 TM2409 WMI 表；GPL-2.0。 |
| [AbyssMoon/micontrol-linux](https://github.com/AbyssMoon/micontrol-linux) | Linux (Rust/Qt) | 测试机型包含 **TM2409**（BIOS P0707/P0808） | 提供 TM2409 的 AC/电池 DTT 持续功耗测量（第 4 节数据来源）；支持性能档、充电上限等；GPL-3.0。 |
| [Oksion/XiControl](https://github.com/Oksion/XiControl) | C#/.NET, Windows 托盘 | Bitland MIFS 通用；作者主测 TM2424，更新日志提到 TM2409 用户 | 最完整的 Windows 参考：性能档（含开机恢复/电源配置）、充电、OSD、监控；`docs/01-wmi-protocol.md`；GPL-3.0。 |
| [xmdhs/micontrol](https://github.com/xmdhs/micontrol) | Go + MyGo，Windows GUI+CLI | 小米/红米 Bitland ODM 通用 | 免驱动性能模式 + 充电上限 + ChargeGuard；`internal/mifs/protocol.go` 可读协议。 |
| [Momo-ProMax/mitool](https://github.com/Momo-ProMax/mitool) | C#/.NET 8 CLI | 通用 Bitland MIFS | 只做“均衡/高性能”简化档位（`0x01` 在本机 TM2409 会被忽略），更适合参考代码，不适合直接当 TM2409 的完整档位工具；MIT。 |
| [CHHHHHHEN/xiaomi_pc_manager_lite](https://github.com/CHHHHHHEN/xiaomi_pc_manager_lite) | Rust + egui，Windows | 基于 Redmibook Pro 14 2025 开发 | WMI + WinRing0 双后端，性能/风扇策略等；README 提醒非该系列机型谨慎，TM2409 非主要目标。 |
| [ZhaoBan1124/Xiaomi-LocalPerformance](https://github.com/ZhaoBan1124/Xiaomi-LocalPerformance) | Windows 应用 | README 明确支持 **TM2409** | 依赖已安装的小米电脑管家 5.8.1.140 + MiService 4.1.1.778，复用原厂组件实现性能模式、Fn+K 等；不是纯 WMI 免依赖方案。 |

另：Linux 内核 [bitland-mifs-wmi 文档](https://docs.kernel.org/wmi/devices/bitland-mifs-wmi.html)、[XiControl WMI 协议文档](https://github.com/Oksion/XiControl/blob/main/docs/01-wmi-protocol.md)。

> 注意：通用 `bitland-mifs-wmi` 驱动把 `0x08` 当 `0..3`，而 TM2409 实际是 `0x01..0x0A`，Linux 下可能导致 `platform_profile` 异常甚至影响 s2idle；Windows 直接调用 WMI 没有该驱动语义，按 `OutData[4]` 原值解析即可。

## 6. 本项目的集成方式（v1.1.0）

- `src/Core/Protocol.cs`：新增 `CmdPerf=0x08`、`GetPerfMode()`、`SetPerfMode(int)`（**mode 放 arg/offset 4**；写入后 GET 回读，失败重试一次）、`GetChargerFlag()`（`0x10/0x03`）。
- `src/Core/ServiceHost.cs`：`DeviceState` 增加 `PerfMode/PerfOk/PerfError/ChargerFlag/Charger140`；管道命令 `setperf`；自检新增“性能模式”检查（含供电/适配器能力）。
- 界面“性能”页：根据 `PowerOnline` + `Charger140` 显示当前供电下的三个档位（电池：智能/快速/节能；非 140W：安静/智能/快速；140W：安静/智能/狂暴），点击即写入并回读；下方 InfoBar 内置“智能模式是怎么工作的？”说明。
- CLI：`bcl perf` / `bcl perf fast|eco|quiet|smart|beast`（兼容旧别名 `turbo/fullspeed/extreme` 及数字/十六进制代码）。
- **不自动覆盖性能模式**：它可能在重启、Fn+K、拔插电或小米电脑管家操作后变化；应用只显示并手动切换，不引入“性能守护”去和 OEM/热键打架。充电上限的自动守护保持独立。

## 7. 仍待验证 / 限制

- 三阶段菜单解锁、档位切换与回读均已在本机实测通过（电池 / 100W PD / 140W）；未测量各档真实 CPU PL1、温度与风扇噪音，第 4 节瓦数为 AbyssMoon 项目的社区测量，不是本项目独立测量。
- 各档位在本机的真实 PL1/PL2、温度、风扇与续航差异未实测；第 4 节数值是 AbyssMoon 项目的社区测量，不是本项目独立测量。
- 小米电脑管家/第三方工具同时写档位时以最后写入为准；本应用不参与冲突仲裁。
- 固件对不在菜单中的档位（例如电池下 `0x04`）也会接受；应用按 OEM 策略隐藏，命令行也限制为五个代码（含 battery 下的 `quiet` 会写入成功但不显示在电池菜单——这是 CLI 的显式高级用法，不保证与 OEM UI 一致）。

---

*本文外部事实来自所列公开仓库/文档与本机探针；本机测试只读与写入性能模式 `0x08`，未改动充电上限以外设置。第三方代码未复制进本项目。*
