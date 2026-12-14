# Subnautica 2 ESP

Subnautica 2（UE 5.7）物资 ESP  / 外置叠加层。读取游戏进程中的世界 Actor 与资源目录，在游戏画面上绘制矿物、植物、科技碎片、生物材料与补给箱标记，并提供三级物资筛选、样式规则、世界地图与自定义背包容量。世界地图叠加 108 个兴趣点与 12 个生物群系。

本项目为外部程序，不修改游戏文件，不注入 DLL。支持游戏版本 `0.2.0.2-142521`，并保留 `0.2.0.1-141370` 的布局。

## 下载即用（无需编译）

**[下载最新 Windows x64 完整程序包](https://github.com/7W5ME/Subnautica2ResourceESP/releases/latest)**，选择发布附件中名称为 `Subnautica2ResourceESP-*-win-x64.zip` 的文件，**不要选择 GitHub 自动生成的 Source code**。

1. 将完整 ZIP 解压到可写文件夹，保留 `data`、`docs` 和启动脚本，不要直接在压缩包里运行。
2. 启动游戏并进入存档，双击解压目录中的 `启动物资ESP.cmd`，确认管理员启动。
3. 按 `Insert` / `F6` / `F9` / `Home` 开关菜单；`F8` 打开地图。正常退出使用菜单“退出 ESP”或 `stop.ps1`。

完整包包含 `ResourceESP.exe`、启动 / 停止脚本、地图数据、说明及许可证；不包含开发者的配置、日志、存档或调试数据。发布页同时提供单独的 EXE 和 SHA-256 校验文件；首次使用建议下载完整 ZIP。

v2.3 包含视觉增强、无需物资合成与 1–100 倍材料拾取。拾取倍率已修正为游戏原生入包流程，并经用户确认左键拾取可用；详见 [使用说明](docs/USAGE.zh-CN.md)。

![物资菜单](docs/screenshot-menu.png)

![世界地图](docs/screenshot-map.png)

![导入 sn2map 配置后的地图](docs/screenshot-map-filtered.png)

![内存功能页](docs/screenshot-memory.png)

![玩家属性与工具电量](docs/screenshot-attributes.png)

![60 格背包](docs/screenshot-inventory-60.png)

## 功能
- 三级筛选：分类总开关 → 类型（小矿 / 散落物、中矿 / 资源节点、大矿脉 / 矿床）→ 独立物品。上级关闭时下级全部隐藏，重新打开后保留勾选。
- 世界地图（`F8`）：读取世界种子表，绘制 7312 个金属 / 矿物 / 植物 / 科技 / 生物材料点位；叠加 108 个兴趣点（沉船、废弃基地、黑匣子、外星结构、救生舱、改造舱、绽放节点、天使梳、利维坦）与 12 个生物群系多边形；实时显示玩家坐标、朝向与轨迹，支持拖动、缩放和图层开关。
- 地图配置：可导入 sn2map / MapGenie 风格用户配置的 `categoryVisible`，映射到 6 个官方向导分类；点击地图底部 POI 图例可随时单独开关任一分类。
- 内存功能（菜单第 5 页）：自定义背包容量。同时写入玩家 `UWEInventoryComponent.MaxItems`（`+0x134`）与 `UWEInventoryStorage.StorageContainers` 中对应条目的 `Capacity`（`+0x30`），把原版 23 格扩展到 5–500 格；只改前者会出现“格子变多但放不进物品”的假容量。输入框默认显示当前实际容量（原版 23，游戏内升级后更大）；“启用自定义背包容量”开关打开后写入并保持，关闭立即恢复游戏原始容量；提供读取当前容量与 50 / 100 / 200 快捷预设。
- 玩家属性与工具电量（v2.3）：无敌、无消耗饱食度、无消耗饥渴、无消耗氧气、不窒息五个开关；工具无限电量轮询全部存活电池与工具并顶满。只写当前进程内存，不修改存档。
- 移动与冲刺（v2.4）：自定义移动速度 0.10–10.00 倍（行走 / 游泳 / 蹲行），自定义冲刺距离 1–100 米；按游戏实测曲线（5000→约 8.7 米、11767→23.3 米、19500→约 47 米）反算 `GA_FinsDash_C.Dash Acceleration`，关闭后恢复原加速度。实际距离受地形与碰撞影响。
- 冲刺无冷却（v2.5）：清空冲刺能力实例的冷却效果绑定（原 5 秒 `GE_FinsDash_Cooldown_C`），可连续冲刺；关闭或退出时恢复原绑定。
- 长臂猿（v2.7）：无视交互与拾取距离。把 `GA_Interact_C.MaxDistance`、`GA_Pickup_C.MaxDistance`（厘米）与 `GA_Pickup_C.MaxPickupDistanceMeters`（米）写为 2–2000 米的设定值，准星对着远处目标即可互动 / 拾取；关闭或退出恢复原版 2 米。`status.json` 增加 `long_arm` 节点。
- 自动摸鱼（v2.8）：独立第 7 页“自动拾取”，带可勾选的鱼类列表与 3–300 米范围；不转视角、不按键。ESP 自动安装游戏内脚本 `ue4ss/Mods/ZZAutoFish`，由脚本在游戏线程调用玩家背包的 `UWEInventoryComponent.PickupItem(鱼Actor)`；ESP 只交换 `autofish.cfg` / `autofish.status`。需要已安装 UE4SS，首次安装后按一次 Ctrl+R 热重载或重启游戏。`status.json` 增加 `auto_pickup` 节点。
- 显示流畅度（v2.6）：先发布相机坐标再分片扫描（40ms/片），标记位图缓存、去掉文字阴影第二遍绘制、静止时跳过重绘与叠加层更新；状态行仍显示标记数量。
- 补给箱处理：空箱直接过滤。
- 蓝图过滤：已解锁的科技目标不再显示；未解锁碎片保留。
- 显示样式：点 / 菱形 / 图标三种形状；金属、矿物、植物、科技、生物材料五套内置分类图标；自定义颜色、距离、大小、透明度。
- 自定义规则：按关键词匹配类名或中文名，支持逗号 / 分号分隔、单条距离、PNG 图标导入；规则只影响样式，不绕过分类与物品开关。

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

维护者可在构建后运行 `package.ps1 -Version v2.3 -SourceCommit <40位提交ID>`，生成完整 ZIP、独立 EXE、SHA-256 校验文件和构建清单。脚本在独立目录执行三项回归测试，只有全部通过才生成 ZIP；`dist/` 为本地发布产物，不提交到源码历史，通过 GitHub Releases 分发。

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
| `F8` | 打开世界地图（定位玩家坐标） |
| `F10` | 开关物资标记 |
| `F7` | 立即重新扫描 |

### 命令行

```powershell
.\ResourceESP.exe --self-test   # 无游戏环境下运行投影、筛选、设置、渲染自检
.\ResourceESP.exe --diagnose    # 连接当前游戏，输出 evidence\diagnostic.json 与三套形状截图
.\ResourceESP.exe --pid <PID>   # 指定游戏进程
.\ResourceESP.exe --import-config <sn2map-user-config.json>  # 解析分类显隐，输出 evidence\sn2map-import-cli.json
.\ResourceESP.exe --inventory-capacity                    # 读取组件容量与容器容量
.\ResourceESP.exe --set-inventory-capacity 100            # 双写组件与容器容量（5–500），输出 evidence\inventory-capacity.json
.\ResourceESP.exe --inventory-probe                       # 枚举 UWEInventoryComponent 属性，输出 evidence\inventory-probe.json
```

## 工作方式

程序通过 `OpenProcess` + `ReadProcessMemory` 读取游戏内存，背包容量功能额外使用 `WriteProcessMemory`：

1. 枚举 `Subnautica2-Win64-Shipping.exe`，校验进程路径。
2. 通过内置布局匹配 `FName` 名称池与 `GUObjectArray`。校验 `FName` 首项为 `None`，再按对象表数量选择布局。
3. 遍历 `UWorld` / `ULevel` 的 Actor 数组，读取类名、根组件坐标与状态字段。
4. 从 `UWESeededResourceSpatialData.ResourceData` 与 `Manifest_UFSFiles_Win64.txt` 合并世界物资目录，并把种子坐标解算为世界地图点位。
5. 背包容量：从玩家 Pawn 的 `InventoryComponent` 找到 `UWEInventoryComponent`（玩家背包 `InventoryId=8`），读写 `MaxItems`（`+0x134`）；再遍历 `UWEInventoryStorage.StorageContainers`（`+0x2F0`，元素 `0x38`），匹配元素 `+0x00` 的 `InventoryId`，同步元素 `+0x30` 的 `Capacity`。两处都一致才算写入成功。
6. 用 GDI+ 绘制到 32 位 DIB，再通过 `UpdateLayeredWindow` 输出透明叠加层；菜单为无边框 WinForms 窗口，世界地图为自绘双缓冲控件。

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
| `UWEInventoryComponent` | `InventoryId` / `MaxItems` | 296（`0x128`）/ 308（`0x134`） |
| `UWEInventoryStorage` | `StorageContainers`（TArray，元素 `0x38`）/ 物品真值表 | 752（`0x2F0`）/ `0x410` |
| 容器条目（0x38） | `InventoryId` / `Capacity` | `+0x00` / `+0x30` |
| 物品表元素（0x40） | `InventoryId` / `ItemType` / 数量 / flags | `+0x0C` / `+0x20` / `+0x28` / `+0x2C` |
| `BP_*` 科技实体 | `UWEAssetData` 组件 | 760（按类名解析） |
| `UWEAssetDataComponent` | `AssetUserData`（TArray） | 128 |
| `UWEAssetUserData` | `DataAssets`（TArray，元素为 `UWEScanData`） | 40 |
| `SN2RecipesListViewModel` | `UnlockedRecipes` / `UnlockedBuilderActions` | 168 / 264（元素 0x10，`+0x00` 对象指针） |
| `UWESeededResourceSpatialData` | `ResourceData` | 40（TArray；元素 0x100；元素内 ASCII 指针指向 `PersistentLevel.BP_*_C_UAID_*`） |
| 世界种子元素（0x100） | 每元素 3 组变体（0x00 / 0x40 / 0x80）；四元数 `+0x00..0x18`，位置 `+0x20/+0x28/+0x30`（double，厘米），缩放 `+0x40/+0x48/+0x50` | 坐标 / 100 = 米 |

## 世界地图

`F8` 打开。地图读取 `UWESeededResourceSpatialData.ResourceData` 的 16057 条种子记录，解析出 7312 个资源坐标（金属 5479、矿物 1794、植物 19、生物材料 17、科技 3），范围 X `-3665.2 .. -1050.6 m`、Y `2957.1 .. 4779.5 m`、Z `-664.1 .. 0.8 m`。兴趣点层来自 `data\pois.json`（108 条：沉船 24、废弃基地 13、黑匣子 37、兴趣点 9、生物改造舱 7、外星结构 5、绽放节点 5、天使梳 4、利维坦 3、救生舱 1），生物群系层来自 `data\regions.json`（12 个多边形）。

地图默认以玩家为中心，左 HUD 显示 X/Y/Z（米）与朝向，中心白色箭头为玩家，蓝线为轨迹。`适应世界` 显示全部种子点，`居中玩家` 回到当前位置；滚轮缩放、拖动平移、双击居中。地图是全貌视图，不受物资筛选页的分类 / 类型 / 物品开关影响，只由地图页的“世界种子点”“已加载物资”“兴趣点”“生物群系”四个复选框控制图层。

地图页的“导入地图配置”可读取 sn2map 用户配置 JSON（仅使用 `categoryVisible`，该文件本身不含坐标；仓库内示例为 `data\sn2map-user-config.example.json`）。映射关系：`Locations::Wreck` → 沉船、`Locations::Abandoned Base` → 废弃基地、`Locations::Lifepod` → 救生舱、`Locations::Point of Interest` → 兴趣点、`Locations::Alien Structure` → 外星结构、`Communications::Blackbox` → 黑匣子。导入后分类图例变为空心并变暗；点击图例任一项即可恢复或再次隐藏。配置导入为会话级状态，重启 ESP 后默认全部显示。

### 地图数据来源与许可

| 数据 | 来源 | 许可 |
| --- | --- | --- |
| 兴趣点（沉船 / 基地 / 救生舱 / 外星结构 / 交互点 / 改造舱 / 绽放节点 / 天使梳 / 利维坦） | `wiki.subnautica.com/sn2/Map:Proteus?action=raw` | CC BY-NC-SA 3.0 |
| 黑匣子、生物群系多边形 | `github.com/joric/subnautica` 的 `data/markers.json`、`data/regions.json` | Unlicense |

项目代码为 MIT；`data\pois.json` 与 `data\regions.json` 中的数据沿用上述上游许可，再分发时请保留 `source` 字段与本节说明。`sn2map` 用户配置只提供分类显隐偏好，不含地图坐标，也不改变数据许可。

## 内存功能（背包容量）

菜单第 5 页“⚙ 内存功能”用于调整玩家背包格数。原版背包 23 格，本功能读取玩家 Pawn 上的 `UWEInventoryComponent`（`InventoryId=8`），同时改写两处上限，范围 5–500，默认预设 50 / 100 / 200：

- `UWEInventoryComponent.MaxItems`（`+0x134`，`int32`）：决定物品能否放入的组件级校验。
- `UWEInventoryStorage.StorageContainers`（`+0x2F0`）中 `InventoryId=8` 条目的 `Capacity`（`+0x30`，`int32`）：决定存储容器与背包 UI 的可用格数。

两处必须同时写入。只写 `MaxItems` 时 UI 会显示新增格子，但容器仍按 23 格判定已满，物品放不进去；本版本写入后都会读回校验，任一处不一致即报“写入失败”。

- 打开菜单 → 第 5 页。输入框默认显示游戏内当前实际容量：未升级为 23，升级后显示升级后的格数；进存档或升级时自动同步，不写入内存。
- 勾选“启用自定义背包容量”开关：立即按输入框数值写入并持续保持；关闭开关立即把组件与容器恢复为启用前读到的游戏原始容量（游戏内升级后的容量会被记住）。
- 也可直接输入目标容量后点“应用容量”或 50 / 100 / 200 快捷按钮，操作会自动打开开关并写入，关开一次背包即可看到新格数。
- “读取当前”立即刷新输入框与状态行；状态行显示开关状态、组件上限、容器上限、已应用目标与背包定位结果。
- `settings.json` 持久化 `BackpackCapacity` 与 `BackpackEnabled`（开关状态、上次目标）；命令行 `--set-inventory-capacity <n>` 可在不打开菜单时写入，输出同时包含 `container_before` / `container_after`。
- `status.json` 与 `evidence\diagnostic.json` 增加 `backpack_container_capacity`，与 `backpack_capacity` 一起显示；两者都等于目标值才是真正可用的容量。

实测：写入 100 后组件与容器均读回 100（`{"ok":true,"current":100,"container":100}`），写入 88 再写回 100 时两处同步变化；物品占用 23 格，剩余 77 格可正常拾取。容量只存在于当前进程内存，不写入存档文件；开关关闭时跟随游戏自身容量，开关打开时读档后会自动重新应用目标。超过 200 格时背包 UI 可能超出屏幕，建议按实际分辨率选择 50–100 格。相关证据：`evidence\inventory-capacity.json`、`evidence\inventory-probe.json`、`evidence\menu-memory.png`、`evidence\game-inventory-60.png`。

## 内存功能（玩家属性与工具电量）

菜单第 5 页在背包容量下方新增“玩家属性”分组，六个开关都只写当前进程内存，不修改存档：

| 开关 | 写入内容 | 效果 |
| --- | --- | --- |
| 无敌 | `UWEHealthAttributeSet` 的 6 个 `DamageMultiplier*` 全部写 0；`Health` 当前值每 100ms 钉到 `MaxHealth` | 普通 / 物理 / 电 / 热 / 冷 / 辐射伤害清零，生命保持上限 |
| 无消耗饱食度 | `StarvationRateScalar=0`，并把 `Food` 基值 / 当前值保持为 `MaxFood` | 食物条保持满值 |
| 无消耗饥渴 | `DehydrationRateScalar=0`，并把 `Water` 基值 / 当前值保持为 `MaxWater` | 水分条保持满值 |
| 无消耗氧气 | `Oxygen` 当前值每 100ms 写为 `MaxOxygen` | 氧气条保持满值 |
| 不窒息 | `SuffocationRateScalar=0`，氧气低于 1 时抬到 1 | 单独开启也不会因缺氧死亡 |
| 工具无限电量 | 每 0.5 秒把全部存活电池 / 工具的 `EnergyLevel` 顶到 `MaxEnergyLevel`，每 30 秒重新发现 | 手电、扫描仪、修理工具、信号弹、气囊、建造工具、电池等持续满电 |

属性集实例按 `Outer == 玩家 Pawn` 定位（`UWEHealthAttributeSet` / `UWESurvivalAttributeSet`），读档或重生后自动重新定位。GAS 属性数据布局为：属性偏移 `+0x8` = BaseValue，`+0xC` = CurrentValue。关闭开关时把伤害倍率与三个速率标量恢复为 1.0。`status.json` 的 `attributes` 节点、菜单状态行与 `--attributes` 都会输出当前生命 / 氧气 / 食物 / 水分与开关状态。

实测（PID 24312）：开启无敌后把 `Health` 当前值写 1，2 秒内被钉回 100；开启无限电量后把电池 `EnergyLevel`（`+0x3F0`）写 50，2 秒内回到 100；食物 / 水分从 44 / 41 顶到 100 / 100 并保持；电量扫描识别 14 个存活实例（手电、扫描仪、信号弹 ×10、气囊、电池）。偏移：`UWEHealthAttributeSet` 的 `Health +0x50`、`MaxHealth +0x60`、`DamageMultiplier +0x70`（其余倍率 `+0xB0/+0xC0/+0xD0/+0x130/+0x140`）；`UWESurvivalAttributeSet` 的 `Oxygen +0x48`、`MaxOxygen +0x58`、`Food +0x68`、`MaxFood +0x78`、`StarvationRateScalar +0x88`、`Water +0x98`、`MaxWater +0xA8`、`DehydrationRateScalar +0xB8`、`SuffocationRateScalar +0xE8`；电池 / 能量单元 `EnergyLevel +0x3F0` / `MaxEnergyLevel +0x3F4`，工具 `EnergyLevel +0x4C8` / `MaxEnergyLevel +0x4CC`（均为 float）。

## 文件说明

| 路径 | 说明 |
| --- | --- |
| `src\*.cs` | 全部 C# 源码（Engine / Menu / Models / Native / Program / Renderer / WorldMap / FilterChecks） |
| `build.ps1` | 使用系统 `csc.exe` 编译 |
| `launch.ps1` | 自动 UAC 提权、旧实例退出、高完整性标签、启动 |
| `stop.ps1` | 写入 `quit.request`，请求当前实例退出 |
| `启动物资ESP.cmd` | 双击入口 |
| `app.manifest` | `requireAdministrator` 与 PerMonitorV2 DPI |
| `tools\probe.py` | 开发工具：读取 UE 对象表、FName、属性偏移，输出 `evidence\probe.json` |
| `tools\verify_ui.py` | 开发工具：触发界面筛选回归并截图 |
| `tools\verify_keyboard.py` | 开发工具：触发真实按键回归 |
| `docs\USAGE.zh-CN.md` | 详细使用说明与版本记录 |
| `data\pois.json` | 108 个兴趣点（名称 / 分类 / X / Y / Z，单位厘米）及来源声明 |
| `data\regions.json` | 12 个生物群系多边形（名称 / 颜色 / 扁平坐标数组） |
| `data\sn2map-user-config.example.json` | sn2map 用户配置示例（仅分类显隐，无坐标） |
| `data\README.md` | 数据来源、字段格式与许可说明 |
| `docs\screenshot-memory.png` | 内存功能页截图 |
| `docs\screenshot-attributes.png` | 玩家属性与工具无限电量截图 |
| `docs\screenshot-inventory-60.png` | 60 格背包游戏内截图 |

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
- v2.0：新增世界地图（`F8`），解析 7312 个世界种子资源坐标，实时显示玩家坐标 / 朝向 / 轨迹；游戏内 HUD 增加坐标行；`status.json` 增加 `map_points`，`--diagnose` 增加地图边界与分类统计。
- v2.1：地图新增 108 个兴趣点与 12 个生物群系图层；POI 图例改为地图下方独立横条并支持点击开关分类；新增 sn2map 用户配置导入（`categoryVisible` → 6 类 POI）、`--import-config` 与 `import-config.request`；`status.json` 增加 `pois` / `regions`，`--diagnose` 增加 `poi_count` / `region_count` / `poi_categories` / `poi_first`。
- v2.2：新增菜单第 5 页“内存功能”，自定义玩家背包容量。定位玩家 Pawn 的 `UWEInventoryComponent`（`InventoryId=8`），同时写入 `MaxItems`（`+0x134`）与 `UWEInventoryStorage.StorageContainers`（`+0x2F0`）中 `InventoryId=8` 条目的 `Capacity`（`+0x30`），范围 5–500；只写 `MaxItems` 会造成假容量（UI 变大但物品放不进），必须双写并读回校验。新增自动应用、恢复原版 23、读取当前与 50 / 100 / 200 快捷预设；`OpenProcess` 权限增加 `PROCESS_VM_WRITE`，新增 `WriteProcessMemory`；`status.json` 与 `--diagnose` 增加 `backpack_capacity` / `backpack_container_capacity` / `backpack_target` / `backpack_status`；新增 `--inventory-capacity`、`--set-inventory-capacity`、`--inventory-probe`。实测组件与容器 100/100 一致，88 ↔ 100 双写读回一致。
- v2.3：内存页新增“玩家属性”分组：无敌（6 个伤害倍率写 0 + 生命钉上限）、无消耗饱食度 / 饥渴（速率标量写 0 + 食物 / 水分保持满值）、无消耗氧气（氧气钉上限）、不窒息（窒息标量写 0 + 氧气不低于 1），以及工具无限电量（缓存全部含 `EnergyLevel` / `MaxEnergyLevel` 的存活电池与工具，每 0.5 秒顶满，每 30 秒重新发现）。属性集按 `Outer == Pawn` 定位，读档 / 重生后自动重连；关闭开关恢复倍率与速率标量 1.0。菜单状态行与 `status.json.attributes` 显示生命 / 氧气 / 食物 / 水分与电量实例数；新增 `--attributes` 输出 `evidence\attributes.json`。实测无敌把生命 1 钉回 100、电池 50 顶回 100、食物 / 水分保持 100 / 100，扫描到 14 个电量实例。
- v2.8.1：修复背包容量。删除“进入存档后自动应用”与“恢复原版 23”：ESP 不再周期重写容量，关闭菜单或读档后不会再把容量改回旧值。输入框默认显示实时读到的容量（原版 23，升级后为升级后的格数），每 0.8 秒同步一次（输入框获得焦点时暂停），只有点“应用容量”才写内存；状态行区分当前容量、容器上限与已应用目标。
- v2.8.2：背包容量改为可开关。“启用自定义背包容量”打开后写入目标并保持（读档自动重贴），关闭后立即恢复启用前读到的游戏原始容量（升级后的容量会记录）；“应用容量”与快捷预设会自动打开开关。`settings.json` 持久化 `BackpackEnabled`，`status.json` 增加 `backpack_enabled`。

更完整的界面说明、筛选逻辑与实测记录见 [`docs/USAGE.zh-CN.md`](docs/USAGE.zh-CN.md)。

## 已知限制

- 游戏更新会改变 `FName` / `GUObjectArray` RVA 或字段偏移；需要重新探测并更新布局表。
- 仅支持 x64 Windows 与 .NET Framework 4.x；不支持 Linux / Wine。
- 管理员权限是硬性要求；非管理员启动会被 UAC 拦截。
- 世界目录来自当前安装的 manifest，模组新增资产需要重新扫描或手动加入规则。

## English overview

External resource ESP overlay for **Subnautica 2** (single-player, UE 5.7). It reads the running `Subnautica2-Win64-Shipping.exe` process, enumerates world actors and the seeded/manifest resource catalog, then draws resource markers in a transparent overlay. Features include a 198-class world catalog, three-level category/type/item filters, opened-crate and empty-locker filtering, unlocked-blueprint filtering, custom style rules, a dark borderless menu with a world map (`F8`) showing 7312 seeded resource points, 108 POIs, 12 biome polygons, live player coordinates, optional import of sn2map category-visibility configs, and a memory page that resizes the player backpack from the vanilla 23 slots to 5–500 slots by writing both `UWEInventoryComponent.MaxItems` and the matching `UWEInventoryStorage.StorageContainers` entry capacity. The memory page also provides god mode, no food/water/oxygen drain, no suffocation, and infinite tool battery by pinning GAS attribute values and topping up every live `EnergyLevel` / `MaxEnergyLevel` object.

Requirements: Windows 10/11 x64, .NET Framework 4.x, administrator rights, game build `0.2.0.2-142521` (legacy `0.2.0.1-141370` layout also included). Build with `powershell -ExecutionPolicy Bypass -File .\build.ps1`, then run `启动物资ESP.cmd` or `launch.ps1`. Hotkeys: `Insert`/`F6`/`F9`/`Home` menu, `F8` world map, `F10` toggle markers, `F7` rescan. Backpack capacity CLI: `--inventory-capacity`, `--set-inventory-capacity <n>`.

## License

MIT License for the code. See [`LICENSE`](LICENSE). Map POI data is CC BY-NC-SA 3.0 (Subnautica wiki) and blackbox/biome data is Unlicense (joric/subnautica); see “地图数据来源与许可”.
