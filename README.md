# Subnautica 2 Resource ESP

Subnautica 2（UE 5.7）单机物资 ESP / 外置叠加层。读取游戏进程中的世界 Actor 与资源目录，在游戏画面上绘制矿物、植物、科技碎片、生物材料与补给箱标记，并提供三级物资筛选、样式规则和即时状态统计。

本项目为外部程序，不修改游戏文件，不注入 DLL。支持游戏版本 `0.2.0.2-142521`，并保留 `0.2.0.1-141370` 的布局。

![物资菜单](docs/screenshot-menu.png)

## 功能

- 世界物资目录：198 个可识别物资类，包含当前区域已加载对象与游戏安装目录 `Manifest_UFSFiles_Win64.txt` 中的世界生成资产。未进入的区域显示“未加载”，可提前勾选。
- 三级筛选：分类总开关 → 类型（小矿 / 散落物、中矿 / 资源节点、大矿脉 / 矿床）→ 独立物品。上级关闭时下级全部隐藏，重新打开后保留勾选。
- 补给箱处理：`SupplyCrate` 显示为“野生箱子”，按 `CrateHasBeenOpened` 过滤已开启箱子；`BP_WorldSupplyLocker_C` / `BP_WorldSupplyLocker_Blighted_C` 显示为“野生储存箱子”，读取物品真值表，空箱直接过滤。
- 蓝图过滤：科技分类读取 `SN2RecipesListViewModel.UnlockedRecipes` 与 `UnlockedBuilderActions`，按蓝图签名比对，已解锁的科技目标不再显示；未解锁碎片保留。
- 显示样式：点 / 菱形 / 图标三种形状；金属、矿物、植物、科技、生物材料五套内置分类图标；自定义颜色、距离、大小、透明度。
- 自定义规则：按关键词匹配类名或中文名，支持逗号 / 分号分隔、单条距离、PNG 图标导入；规则只影响样式，不绕过分类与物品开关。
- 实时状态：`status.json` 输出连接状态、资源数、扫描耗时、过滤计数、目录规模；托盘菜单可开关显示、打开菜单、退出。

## 环境要求

- Windows 10 / 11 x64。
- .NET Framework 4.x（Windows 10/11 自带；构建使用 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）。
- 管理员权限：程序需要读取游戏进程内存并绘制置顶叠加层，`app.manifest` 声明 `requireAdministrator`。
- 游戏进程：`Subnautica2-Win64-Shipping.exe`。启动器 `Subnautica2.exe` 只负责拉起游戏，ESP 连接的是 Shipping 进程。

已验证游戏版本与哈希：

| 文件 | SHA-256 |
| --- | --- |
| `Subnautica2.exe`（`0.2.0.2-142521`） | `464059FBA2A71A20F694FD699E6002D3BC63648046E057F2C9E531843DA375BF` |
| `Subnautica2-Win64-Shipping.exe`（`0.2.0.2-142521`） | `5EDE90F7161734C41E56F6712FC694C7F676D6D5254DFD178DCCC14EDCECDC10` |

## 构建

```powershell
Set-Location <仓库目录>
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

成功输出：

```text
BUILD_OK <仓库目录>\ResourceESP.exe
```

`build.ps1` 以脚本所在目录为根目录，编译 `src\*.cs`，生成单文件 `ResourceESP.exe`。无需 Visual Studio、NuGet 或联网。非管理员构建会给出警告，`launch.ps1` 提权后会重新设置高完整性标签。

## 运行

1. 先启动游戏并进入存档。
2. 双击 `启动物资ESP.cmd`，在 UAC 提示中点“是”。
3. 菜单首次启动自动打开；也可以按 `Insert`、`F6`、`F9` 或 `Home`。
4. 退出：菜单里的“退出 ESP”，或托盘图标右键“退出”。

`launch.ps1` 会先写入 `quit.request` 让旧实例退出，再以管理员权限启动新实例；`stop.ps1` 只发送退出请求，不会结束游戏进程。

### 按键

| 按键 | 作用 |
| --- | --- |
| `Insert` / `F6` / `F9` / `Home` | 打开 / 收起菜单 |
| `F10` | 开关物资标记 |
| `F7` | 立即重新扫描 |

### 命令行

```powershell
.\ResourceESP.exe --self-test   # 无游戏环境下运行投影、筛选、设置、渲染自检
.\ResourceESP.exe --diagnose    # 连接当前游戏，输出 evidence\diagnostic.json 与三套形状截图
.\ResourceESP.exe --pid <PID>   # 指定游戏进程
```

## 工作方式

程序通过 `OpenProcess` + `ReadProcessMemory` 读取游戏内存：

1. 枚举 `Subnautica2-Win64-Shipping.exe`，校验进程路径。
2. 通过内置布局匹配 `FName` 名称池与 `GUObjectArray`。校验 `FName` 首项为 `None`，再按对象表数量选择布局。
3. 遍历 `UWorld` / `ULevel` 的 Actor 数组，读取类名、根组件坐标与状态字段。
4. 从 `UWESeededResourceSpatialData.ResourceData` 与 `Manifest_UFSFiles_Win64.txt` 合并世界物资目录。
5. 用 GDI+ 绘制到 32 位 DIB，再通过 `UpdateLayeredWindow` 输出透明叠加层；菜单为无边框 WinForms 窗口。

### 读取布局

| 游戏版本 | `FName` 名称池 RVA | `GUObjectArray` RVA |
| --- | --- | --- |
| `0.2.0.2-142521` | `0xC43EE00` | `0xC50D250` |
| `0.2.0.1-141370` | `0xC445E00` | `0xC514250` |

两版仅这两处 RVA 变化，其余字段偏移不变。启动时若两套都不匹配，状态栏提示“需更新读取配置”。

### 关键字段偏移

| 对象 | 字段 | 偏移 |
| --- | --- | --- |
| `BP_WorldSupplyLocker_C` | `StartupItems` / `Inventory` / `SaveComponent` / `bStartupItemsHaveBeenAdded` | 728 / 752 / 760 / 768 |
| `UWEInventoryComponent` | `InventoryId` / `MaxItems` | 296 / 308 |
| `UWEInventoryStorage` | `StorageContainers`（噪声）/ 物品真值表 | 752 / `0x410` |
| 物品表元素（0x40） | `InventoryId` / `ItemType` / 数量 / flags | `+0x0C` / `+0x20` / `+0x28` / `+0x2C` |
| `BP_*` 科技实体 | `UWEAssetData` 组件 | 760（按类名解析） |
| `UWEAssetDataComponent` | `AssetUserData`（TArray） | 128 |
| `UWEAssetUserData` | `DataAssets`（TArray，元素为 `UWEScanData`） | 40 |
| `SN2RecipesListViewModel` | `UnlockedRecipes` / `UnlockedBuilderActions` | 168 / 264（元素 0x10，`+0x00` 对象指针） |
| `UWESeededResourceSpatialData` | `ResourceData` | 40（TArray；元素 0x100；元素内 ASCII 指针指向 `PersistentLevel.BP_*_C_UAID_*`） |

## 世界物资目录

v1.9 目录由三部分合并：

- 当前存档已加载的 `BlueprintGeneratedClass`；
- `UWESeededResourceSpatialData.ResourceData` 中的 44 个世界生成类（原始 45，过滤 `WaterSlugWorldPopProxy`）；
- 游戏安装目录 `Manifest_UFSFiles_Win64.txt` 中资源 / 植物路径下的 `BP_*` 资产，接受 145 类。

当前构建：`catalog=198`（矿物与金属 59、植物 114、生物材料 16、其他 6、科技 3）。目录解析跳过 `Deprecated`、`Base`、`Parent`、`Proxy`、`Spawner`、`ScanFilterTagged`、`Destructible` 等非世界 Actor。

## 文件说明

| 路径 | 说明 |
| --- | --- |
| `src\*.cs` | 全部 C# 源码（Engine / Menu / Models / Native / Program / Renderer / FilterChecks） |
| `build.ps1` | 使用系统 `csc.exe` 编译 |
| `launch.ps1` | 自动 UAC 提权、旧实例退出、高完整性标签、启动 |
| `stop.ps1` | 写入 `quit.request`，请求当前实例退出 |
| `启动物资ESP.cmd` | 双击入口 |
| `app.manifest` | `requireAdministrator` 与 PerMonitorV2 DPI |
| `tools\probe.py` | 开发工具：读取 UE 对象表、FName、属性偏移，输出 `evidence\probe.json` |
| `tools\verify_ui.py` | 开发工具：触发界面筛选回归并截图 |
| `tools\verify_keyboard.py` | 开发工具：触发真实按键回归 |
| `docs\USAGE.zh-CN.md` | 详细使用说明与版本记录 |

运行时生成（不纳入版本控制）：`settings.json`、`status.json`、`ResourceESP.log`、`evidence\`、`icons\`、`error.txt`、`*.request`。

## 开发工具

`tools\` 下的脚本为开发期辅助工具，不是运行 ESP 的依赖。需要 Python 3.9+ 与：

```powershell
python -m pip install pefile capstone pillow
```

`probe.py` 还需要游戏侧安装 UE4SS 并生成 `ue4ss\UE4SS.log`：

```powershell
python .\tools\probe.py --pid <Shipping进程PID> --game-dir "<游戏>\Subnautica2\Binaries\Win64"
```

## 版本记录

- v1.4：`SupplyCrate` 统一显示为“野生箱子”，按 `CrateHasBeenOpened` 过滤已开启箱子。
- v1.5：适配 `0.2.0.2-142521`；界面改为左侧竖向导航（显示设置 / 物资筛选 / 自定义规则），深色半透明、无系统边框、可拖动。
- v1.6：`BP_WorldSupplyLocker_C` / `_Blighted_C` 显示为“野生储存箱子”，读取 `UWEInventoryStorage` 物品真值表过滤空箱。
- v1.7：科技分类按已解锁蓝图过滤，蓝图签名去掉 `DA/BP/ScanData/Recipe/Fragment/...` 结构词后比对。
- v1.8：物资筛选改为世界目录，不再只列当前加载区域；接入 seeded 数据与 manifest。
- v1.9：manifest 接受类 85 → 145，目录 139 → 198；补齐 SparsePlains、AnemoneHills、CoralGarden、JellyPlateaus、OvergrownRuins、Tendril、Clamthulu 等区域植物与矿物。

更完整的界面说明、筛选逻辑与实测记录见 [`docs/USAGE.zh-CN.md`](docs/USAGE.zh-CN.md)。

## 已知限制

- 游戏更新会改变 `FName` / `GUObjectArray` RVA 或字段偏移；需要重新探测并更新布局表。
- 仅支持 x64 Windows 与 .NET Framework 4.x；不支持 Linux / Wine。
- 管理员权限是硬性要求；非管理员启动会被 UAC 拦截。
- 世界目录来自当前安装的 manifest，模组新增资产需要重新扫描或手动加入规则。

## English overview

External resource ESP overlay for **Subnautica 2** (single-player, UE 5.7). It reads the running `Subnautica2-Win64-Shipping.exe` process, enumerates world actors and the seeded/manifest resource catalog, then draws resource markers in a transparent overlay. Features include a 198-class world catalog, three-level category/type/item filters, opened-crate and empty-locker filtering, unlocked-blueprint filtering, custom style rules, and a dark borderless menu.

Requirements: Windows 10/11 x64, .NET Framework 4.x, administrator rights, game build `0.2.0.2-142521` (legacy `0.2.0.1-141370` layout also included). Build with `powershell -ExecutionPolicy Bypass -File .\build.ps1`, then run `启动物资ESP.cmd` or `launch.ps1`. Hotkeys: `Insert`/`F6`/`F9`/`Home` menu, `F10` toggle markers, `F7` rescan.

## License

MIT License. See [`LICENSE`](LICENSE).
