# Subnautica 2 自定义物资 ESP

> 本文保留开发过程中的界面与验证记录。文中引用的 `evidence\` 截图与 JSON 为本地测试产物，未随开源仓库发布；运行方式、按键与偏移表仍适用于当前版本。

双击 `启动物资ESP.cmd`，在 Windows 管理员确认中点“是”。启动器先退出旧实例，再启动新版，保留原有设置。游戏在局内时自动连接，菜单初次启动自动打开。

| 按键 | 作用 |
| --- | --- |
| Insert / F6 / F9 / Home | 打开 / 收起菜单 |
| F8 | 打开世界地图（定位玩家坐标） |
| F10 | 开关物资标记 |
| F7 | 立即重新扫描 |

屏幕右下角托盘图标也能打开菜单或退出。收起菜单后回到游戏继续操作；关闭菜单窗口只会收起菜单，退出程序请点击“退出 ESP”。

v1.4：`SupplyCrate` 在独立物品列表和画面标记中统一显示为“野生箱子”（位于“其他”分类）。按箱子的 `CrateHasBeenOpened` 开启状态过滤，开过即隐藏，即使箱内仍有物品。首次扫描与每 100 毫秒状态更新均执行此检查，重新启动后仍按存档的开启状态处理。验证结果见 `evidence\crate-verification.json`。

v1.5：适配游戏更新 `0.2.0.2-142521`（原 `0.2.0.1-141370` 仍可用）。界面改为左侧竖向导航（显示设置 / 物资筛选 / 自定义规则），深色半透明、蓝色选中项、无系统边框，可按住标题栏或侧栏拖动窗口。读取配置改为多套布局自动匹配：先校验 `FName` 首项为 `None`，再校验对象表数量，命中 `CL142521`（名称池 `0xC43EE00` / 对象表 `0xC50D250`）或 `CL141370`（`0xC445E00` / `0xC514250`）；两版仅这两处 RVA 变化，其余字段偏移不变。诊断见 `evidence\version-probe.json`、`evidence\diagnostic.json`，界面见 `evidence\menu-v1.5.png`。

v1.6：`BP_WorldSupplyLocker_C` 与 `BP_WorldSupplyLocker_Blighted_C` 的显示名统一改为“野生储存箱子”（分类“其他”）；箱内没有物品的箱子直接过滤，不出现在列表和画面标记中。判空读取 `UWEInventoryStorage` 实例的物品真值表——是 `+0x410` 的 TArray，不是 `+0x2F0` 的 `StorageContainers`（后者是噪声字段）。物品元素 0x40 字节：`+0x00..0x0B` 为 persistent guid，`+0x0C` 为 InventoryId，`+0x20` 为 ItemType 对象指针，`+0x28` 为数量。箱子的 `Inventory` 字段在 `+0x2F0`（752），其 `InventoryId` 在 `+0x128`（296）。程序在启动、首次扫描和每 30 秒重发现 3 个 storage 数组，按 InventoryId 汇总“有条目”集合；扫描时按“箱子 → InventoryId → 集合命中”过滤，集合不可用时回退 `StartupItems` 计数。空箱计入 `filtered_empty`，100 毫秒状态更新与 2 秒重扫共用同一次 `Collectible` 检查，不会绕过。另修 `IsResource`：原先 `StaticMeshActor` 排除项会把 Locker 先毙掉，现对 `WorldSupplyLocker` 单独放行。

实测对照：`evidence\storarray2.json` 中 id=2 的箱子在物品表 0 条（空箱，actor `0x20BD0476A60`），id=3/6/7/4/16 有条目；`evidence\lockerflags.json` 记录 7 个 Locker 的开启/采集/隐藏位；`evidence\diagnostic.json` 输出 `resources=867`、`filtered_empty=1`，`BP_WorldSupplyLocker_C` 3 个（label=野生储存箱子，最近 125.5 米）、`BP_WorldSupplyLocker_Blighted_C` 2 个（188.2 米）；运行态 `status.json` 后续扫到 `filtered_empty=2`、`filtered_opened=5`。界面见 `evidence\menu-v1.6-list.png`，可见两条“野生储存箱子 · 3 个 / 2 个”。

v1.7：科技分类按“已解锁蓝图”过滤。`tech` 类实体先经 `UWEAssetData` 组件解析出对应的 `UWEScanData`（`UWEAssetData` 字段 → 组件 `AssetUserData` 数组首元素 `UWEAssetUserData` → `DataAssets` 数组中的 `UWEScanData`），再从 `SN2RecipesListViewModel` 读取 `UnlockedRecipes`（TArray<TSoftObjectPtr>，元素 0x10 字节，`+0x00` 为对象指针）与 `UnlockedBuilderActions`，用“蓝图签名”比对：把资产名按驼峰/下划线切词，去掉 `DA/BP/ScanData/Recipe/ConstructData/Fragment/Tools/Scan/Data…` 这类结构词与容器词，再按原顺序拼接——`DA_BioBedRecipe` 与 `BP_BiobedFragmentA_Scan_C` 都得到 `biobed`，`DA_Tools_Flashlight_ScanData` 得到 `flashlight`，`BP_Tadpole_Fragment_01_C` 得到 `tadpole`。命中即判定该科技目标对应蓝图已拥有，扫描时隐藏并计入 `filtered_unlocked`；未命中（含 `salvage`、`crushdepthupgrade` 这类更具体的升级名）一律保留，避免误藏仍需要的碎片。解锁集合每 10 秒刷新一次，启动时立即读取；`status.json` 增加 `filtered_unlocked` 与 `unlocked_blueprints`，`--diagnose` 增加逐条 `tech` 判定（`实体 | ScanData | 已解锁→隐藏/未解锁→显示`）。

实测对照：当前存档 `unlocked_blueprints=73`（54 条已解锁配方 + 建造项签名去重），`BP_BiobedFragmentA_Scan_C | DA_BasePiece_BioBed_ScanData | 已解锁→隐藏`，`filtered_unlocked=2`，科技分类在列表中清空；Tadpole 碎片因 `DA_TadpoleRecipe` 未解锁仍显示。自检覆盖 `bio`/`bed` 驼峰合并、`salvage` 与 `crushdepthupgrade` 不误藏，见 `evidence\filter-regression.json`。

v1.8：物资筛选改为“世界目录”，不再只列当前加载区域的物品。目录由三部分合并：当前存档已加载的 `BlueprintGeneratedClass`、`UWESeededResourceSpatialData.ResourceData`（`+40`，16057 条，元素步进 `0x100`，元素内 ASCII 指针为 `PersistentLevel.BP_*_C_UAID_*`）提取的 44 个可用世界生成类（原始 45，过滤 1 个 `WaterSlugWorldPopProxy`）、以及游戏安装目录 `Manifest_UFSFiles_Win64.txt` 中资源/植物路径下的 `BP_*` 资产（本次新增 85 类）。当前构建启动日志 `world catalog=139 seeded=44 manifest=85`：矿物与金属 56 类、植物 62 类、生物材料 12 类、其他 6 类、科技 3 类。未进入的区域在树中显示“未加载”，仍可提前勾选；进入区域后自动变为本地数量和最近距离。目录解析跳过 `Deprecated`、`Base`、`Parent`、`Proxy`、`Spawner`、`ScanFilterTagged`、`Destructible` 等非世界 Actor。验证见 `evidence\diagnostic.json` 的 `catalog` / `catalog_seeded` / `catalog_manifest` / `catalog_entries`，界面见 `evidence\menu-v1.8-resources.png` 与 `evidence\menu-v1.8-plants.png`。

v1.9：继续补全世界目录，manifest 接受类从 85 扩到 145，目录 139→198 类：矿物与金属 59 类（金属 23 + 矿物 36）、植物 114 类、生物材料 16 类、其他 6 类、科技 3 类。新增覆盖 SparsePlains 的成年/幼年琥珀眼海带、琥珀眼海带核心、肚形球茎、梨果植物、高海带、壁灯草、多刺河豚管、洞穴南瓜荚；AnemoneHills 的海葵塔、枯死海葵、独株海葵；CoralGarden 的珊瑚薄片、珊瑚甜甜圈堆、珊瑚生长簇；JellyPlateaus 的巨型水母钟；GreenshinePillar 果实；OvergrownRuins 的巫手植物；Blueprints/Blight 的天使梳；Tendril 的温和/强韧藤蔓；AcidSac 的酸囊喷发/新生酸囊；IgnisCoil 的灼热线圈；Clamthulu 的蛤蜊再生锂矿/焦油石墨烯与蛤蜊珍珠矿。同时修掉列表残留：已知类若既不在当前世界目录、也不在当前加载集合中会被移除，旧版本遗留的锭、碎片和原生类不再显示。验证：`status.json` 为 `version=1.9, catalog=198, catalog_seeded=44, catalog_manifest=145`；`evidence\filter-regression.json` `passed=true`（35 项）；`evidence\filter-ui-verification.json` `passed=true`（8 项，`classes=203` = 198 目录 + 5 个当前加载的额外类）；界面见 `evidence\menu-v1.9-resources.png`。

v2.0：新增世界地图（F8）。读取 `UWESeededResourceSpatialData.ResourceData`——`+40` 的 TArray，16057 条，元素步进 `0x100`；每个元素内有 3 组变体（四元数起点 `0x00` / `0x40` / `0x80`），判定四元数范数约 1、位置 `+0x20/+0x28/+0x30` 有限、缩放 `+0x40/+0x48/+0x50` 约 1，再从元素内 ASCII 指针取出 `PersistentLevel.BP_*_C_UAID_*` 类名。解析结果 `seeded map=7312 total=16057 no-name=1 no-class=0 rejected=839`，分类 metal 5479 / mineral 1794 / plant 19 / organic 17 / tech 3；范围 X `-366517.7 .. -105060.8`、Y `295707.7 .. 477950.0`、Z `-66405.6 .. 76.1`（厘米）。地图控件自绘网格、米制标签、比例尺、分类图例、玩家箭头（含朝向）与 240 点轨迹；左 HUD 显示 X/Y/Z（米）与朝向，右 HUD 显示种子点 / 已加载点数量与缩放。支持拖动平移、滚轮缩放、双击居中玩家。地图页的“世界种子点”“已加载物资”两个复选框独立控制图层；地图作为全貌视图不跟随物资筛选页分类开关。游戏内叠加层同步增加玩家坐标行。`status.json` 增加 `map_points`，`--diagnose` 增加 `map_points` / `map_bounds` / `map_first` / `map_categories`。界面见 `evidence\menu-v2.0-map.png`。

v2.1：地图新增兴趣点与生物群系图层。`data\pois.json` 收录 108 个兴趣点（沉船 24、废弃基地 13、黑匣子 37、兴趣点 9、生物改造舱 7、外星结构 5、绽放节点 5、天使梳 4、利维坦 3、救生舱 1），字段为 `{name,category,x,y,z}`，坐标单位厘米；`data\regions.json` 收录 12 个生物群系多边形，字段为 `{name,color,points:[x0,y0,x1,y1,...]}`。地图下方改为独立横条图例，POI 10 类与资源 6 类分两行显示；缩放小于 2.4x 时只标注救生舱，其余标签做碰撞跳过。地图页顶部改为两行控件：按钮行（适应世界 / 居中玩家 / +/- / 导入地图配置）与图层行（世界种子点 / 已加载物资 / 兴趣点 / 生物群系）。

“导入地图配置”读取 sn2map / MapGenie 风格的用户配置 JSON，仅使用其中的 `categoryVisible` 节点；该文件只记录分类显隐，不含坐标，仓库内示例为 `data\sn2map-user-config.example.json`。映射为 `Locations::Wreck` → 沉船、`Locations::Abandoned Base` → 废弃基地、`Locations::Lifepod` → 救生舱、`Locations::Point of Interest` → 兴趣点、`Locations::Alien Structure` → 外星结构、`Communications::Blackbox` → 黑匣子；未在配置中出现的生物改造舱 / 绽放节点 / 天使梳 / 利维坦保持显示。导入后对应图例变为空心并变暗，点击图例项可单独开关。配置导入为会话级状态，重启后恢复全部显示。

自动化入口：向工作区写入 `import-config.request`（内容为目标 JSON 的绝对路径）即可让运行中的实例导入；`ResourceESP.exe --import-config <path>` 用于离线解析并输出 `evidence\sn2map-import-cli.json`。实测导入 `sn2map-user-config-20261211-1638..json` 得到 `applied=6 hidden=lifepod,wreck,base,poi,alien,blackbox`，地图兴趣点从 108 降到 17 个可见（其余为 bio / bloom / angel / leviathan），图例前六项空心。界面见 `evidence\menu-v2.1-map.png` 与 `evidence\menu-v2.1-import-hidden.png`。

数据来源：兴趣点来自 `wiki.subnautica.com/sn2/Map:Proteus?action=raw`（CC BY-NC-SA 3.0）；黑匣子与生物群系来自 `github.com/joric/subnautica` 的 `data/markers.json`、`data/regions.json`（Unlicense）。项目代码为 MIT，地图数据沿用上游许可；`data\pois.json` 与 `data\regions.json` 的 `source` 字段保留来源声明。

v2.2：新增菜单第 5 页“⚙ 内存功能”，自定义玩家背包容量。玩家背包是 Pawn 上的 `UWEInventoryComponent`（实例名 `InventoryComponent`，`InventoryId=8`），程序同时写入两处上限，范围 5–500：`UWEInventoryComponent.MaxItems`（`+0x134`，`int32`）与 `UWEInventoryStorage.StorageContainers`（`+0x2F0`，元素 `0x38`）中 `InventoryId=8` 条目的 `Capacity`（`+0x30`，`int32`）。只写 `MaxItems` 时 UI 会显示更多格子，但容器仍按 23 格判定已满，物品放不进去；本版本双写并读回校验，任一处不一致即报“写入失败”。原版容量 23；实测组件与容器均为 100，23 件物品占用后仍有 77 格可用；写入 88 再写回 100 时两处同步变化。写入通过 `WriteProcessMemory` 完成，`OpenProcess` 权限为 `PROCESS_VM_READ|PROCESS_VM_WRITE|PROCESS_VM_OPERATION|PROCESS_QUERY_INFORMATION`（`0x438`）。页面提供“应用容量”“恢复原版 23”“读取当前”与 50 / 100 / 200 快捷按钮，并可勾选“进入存档后自动应用”：ESP 每 2 秒检查组件与容器两个值，发现任一被读档或游戏重置时自动重写。`settings.json` 持久化 `BackpackCapacity` 与 `BackpackAutoApply`；`status.json` 增加 `backpack_capacity` / `backpack_container_capacity` / `backpack_target` / `backpack_status`。命令行：`--inventory-capacity` 读取（输出 `current` 与 `container`），`--set-inventory-capacity <n>` 双写（输出 `before/after/container_before/container_after`），`--inventory-probe` 输出 `evidence\inventory-probe.json`（含 `UWEInventoryComponent` 全部属性偏移）。验证见 `evidence\inventory-capacity.json`、`evidence\menu-memory.png`、`evidence\game-inventory-60.png`。

v2.3：内存页新增“玩家属性”分组与工具无限电量。属性集实例按 `Outer == 玩家 Pawn` 定位：`UWEHealthAttributeSet`（`Health +0x50`、`MaxHealth +0x60`、`DamageMultiplier +0x70`、其余倍率 `+0xB0/+0xC0/+0xD0/+0x130/+0x140`）与 `UWESurvivalAttributeSet`（`Oxygen +0x48`、`MaxOxygen +0x58`、`Food +0x68`、`MaxFood +0x78`、`StarvationRateScalar +0x88`、`Water +0x98`、`MaxWater +0xA8`、`DehydrationRateScalar +0xB8`、`SuffocationRateScalar +0xE8`）。GAS 属性数据按属性偏移 `+0x8` 读 BaseValue、`+0xC` 读 CurrentValue。无敌把 6 个伤害倍率写 0 并每 100ms 把 `Health` 当前值钉到 `MaxHealth`；无消耗饱食度 / 饥渴把 `StarvationRateScalar` / `DehydrationRateScalar` 写 0，并把 `Food` / `Water` 的基值与当前值保持为 `MaxFood` / `MaxWater`（实测仅写速率标量时食物与水仍会缓慢下降，因此增加数值保持）；无消耗氧气每 100ms 把 `Oxygen` 当前值写为 `MaxOxygen`；不窒息把 `SuffocationRateScalar` 写 0，并在氧气低于 1 时抬到 1。关闭开关时恢复伤害倍率与速率标量 1.0。工具无限电量扫描全部存活对象中带 `EnergyLevel` / `MaxEnergyLevel` 属性的类（实测 8 类：手电、扫描仪、修理工具、信号弹、气囊、建造工具、电池、能量单元），电池 / 能量单元偏移为 `+0x3F0/+0x3F4`，工具为 `+0x4C8/+0x4CC`（均为 float）；首次与每 30 秒重新发现实例，每 0.5 秒把低于上限的值顶满。实测写入 `Health=1` 后 2 秒内回到 100，电池写入 50 后 2 秒内回到 100，食物 / 水分从 44 / 41 顶到 100 / 100 并保持；扫描到 14 个电量实例。`status.json` 新增 `attributes` 节点（开关、生命、氧气、食物、水分、电量实例数与状态），菜单状态行同步显示；新增命令行 `--attributes` 输出 `evidence\attributes.json`。验证见 `evidence\attributes.json`、`evidence\menu-attributes.png`。

| 对象 | 字段 | 偏移 |
| --- | --- | --- |
| `BP_WorldSupplyLocker_C` | `StartupItems` / `Inventory` / `SaveComponent` / `bStartupItemsHaveBeenAdded` | 728 / 752 / 760 / 768 |
| `UWEInventoryComponent` | `InventoryId` / `MaxItems` | 296（`0x128`）/ 308（`0x134`） |
| `UWEInventoryStorage` | `StorageContainers`（TArray，元素 0x38）/ 物品真值表 | 752（`0x2F0`）/ `0x410` |
| 容器条目（0x38） | InventoryId / Capacity | +0x00 / +0x30 |
| 物品表元素（0x40） | InventoryId / ItemType / 数量 / flags | +0x0C / +0x20 / +0x28 / +0x2C |
| `UWEHealthAttributeSet` | Health / MaxHealth / DamageMultiplier | 80（`0x50`）/ 96（`0x60`）/ 112（`0x70`） |
| `UWEHealthAttributeSet` | DamageMultiplierRadiation / Electrical / Physical / Cold / Heat | `0xB0` / `0xC0` / `0xD0` / `0x130` / `0x140` |
| `UWESurvivalAttributeSet` | Oxygen / MaxOxygen / Food / MaxFood | `0x48` / `0x58` / `0x68` / `0x78` |
| `UWESurvivalAttributeSet` | StarvationRateScalar / Water / MaxWater / DehydrationRateScalar / SuffocationRateScalar | `0x88` / `0x98` / `0xA8` / `0xB8` / `0xE8` |
| GAS 属性数据 | BaseValue / CurrentValue | 属性偏移 `+0x8` / `+0xC` |
| 电池 / 能量单元 | EnergyLevel / MaxEnergyLevel | `0x3F0` / `0x3F4`（float） |
| 工具 | EnergyLevel / MaxEnergyLevel | `0x4C8` / `0x4CC`（float） |
| `BP_*` 科技实体 | `UWEAssetData` 组件 | 760（按类名解析） |
| `UWEAssetDataComponent` | `AssetUserData`（TArray） | 128 |
| `UWEAssetUserData` | `DataAssets`（TArray，元素为 `UWEScanData`） | 40 |
| `SN2RecipesListViewModel` | `UnlockedRecipes` / `UnlockedBuilderActions` | 168 / 264（元素 0x10，`+0x00` 对象指针） |
| `UWESeededResourceSpatialData` | `ResourceData` | 40（TArray；元素 0x100；元素内 ASCII 指针指向 `PersistentLevel.BP_*_C_UAID_*`） |

## 显示设置

- 三种形状：点、菱形、图标。图标模式内置金属、矿物、植物、科技、生物材料的分类图形。
- 显示距离 5–2000 米；标记大小 3–64；文字大小 8–24；不透明度 20–100%。
- 最多标记数 1–500；刷新间隔 16–100 毫秒。
- 可分别开关名称、距离、减少重叠、左上角状态提示。
- 默认启用金属、矿物、科技；植物、生物材料、其他按需开启。设置自动保存。

## 物资筛选

分类采用三级开关：分类总开关 → 类型 → 独立物品。

- “矿物与金属”是统一总开关，下面按“小矿 / 散落物”“中矿 / 资源节点”“大矿脉 / 矿床”组织。金、铜、钛、石英各自作为类型中的单项开关，而非独立顶级列表。
- 植物、科技、生物材料、其他各有总开关和独立物品开关。
- 上级关闭时全部下级隐藏，即使存在匹配的自定义规则。下级勾选会保留，再次打开上级时恢复。
- 自然散矿、已掉落物、中矿、大矿脉按具体 Actor 类分别控制；例如关闭铜中矿仍可保留铜散矿及铜大矿脉。
- 名称和当前数量来自当前区域；整个世界目录中未进入区域显示“未加载”，仍可提前勾选。空白类型显示“当前尚未发现物品”。
- 搜索支持物品名称、类型、分类和英文类名。“全选搜索物品”“取消搜索物品”只修改搜索结果的独立物品选择，分类和类型开关保持当前状态。
- 双击独立物品可新增对应的样式规则。设置自动保存；显示设置页与筛选页的总开关同步。

中矿按 `ResourceNode`、大矿脉按 `ResourceDeposit` 类识别，其余矿物物品归入小矿 / 散落物。此分类依据游戏运行时类型，并非测量外观尺寸。

## 自定义规则

1. 进入“自定义规则”，点击“添加规则”，或使用已经准备好的矿物预设。
2. 关键词可写 `Copper`、`Quartz`、`Titanium`，也可填中文名。多个关键词用英文/中文逗号或分号分隔，匹配任意一项即可。
3. 可单独设置显示名称、形状、颜色、距离。形状“跟随全局”、距离 `0` 表示使用全局设置。单项距离仍受全局最大距离约束。
4. 颜色支持 `#RRGGBB`，也可点“选择颜色”。
5. 选中规则后点击“导入 PNG 图标”，选择 PNG/JPEG/BMP 文件。程序将图片等比缩放到 96×96，保存副本到工作区 `icons` 文件夹，并为该规则启用图标形状。透明背景 PNG 效果最佳。
6. 点击“保存规则”。规则按从上到下的顺序匹配，首个启用且命中的规则优先。规则仅调整样式及距离，分类、类型、单项物品开关均优先于规则。

只想显示自选物资时：打开相应分类和类型，点击“取消搜索物品”，再勾选需要的具体条目。后来发现的新条目默认勾选，并受上级分类和类型开关控制。

## 内存功能（背包容量）

1. 打开菜单（`Insert` / `F6` / `F9` / `Home`），点左侧第 5 项“⚙ 内存功能”。
2. 输入框默认显示当前实际容量：未升级为 23，游戏内升级后显示升级后的格数。ESP 每 0.8 秒读一次并同步显示（输入框获得焦点时暂停同步），这个读取不会写内存。
3. 勾选“启用自定义背包容量（关闭后恢复游戏原始容量）”：按输入框数值写入并保持；读档或游戏重置后会自动重新写入目标值。
4. 取消勾选：立即把组件与容器恢复为启用前读到的游戏原始容量；开关打开期间游戏内升级了背包也会记住新的原始容量，关闭时恢复升级后的格数。
5. 也可输入 5–500 之间的目标格数后点“应用容量”，或直接点 50 / 100 / 200 快捷按钮；这些操作会自动勾选开关并写入。
6. 状态行显示“已启用 / 未启用 · 组件 · 容器 · 目标”与定位结果；组件与容器都等于目标值才算写入成功。写入成功后关开一次背包即可看到新格数并正常拾取物品。
7. “读取当前”立即刷新输入框与状态行。关闭菜单不会改变开关状态，重新打开菜单仍保持上次的开关与目标。

本功能会同时写入 `MaxItems` 与存储容器上限：前者控制物品放入校验，后者控制容器与背包 UI 的可用格数。只改 `MaxItems` 会造成“看得见新格子但放不进物品”的假容量；只改容器则可能被组件校验拒绝。状态行与 `status.json` 的 `backpack_capacity` / `backpack_container_capacity` 都应等于目标值，`backpack_enabled` 表示开关状态。

容量只存在于当前游戏进程内存，不写入存档文件；退出游戏后沿用存档自身记录的容量。数值过大时背包 UI 可能超出屏幕，建议 50–100 格。若状态显示“未找到玩家背包”或“容器上限未找到”，先进入存档并等待 1–2 秒，或按 `F7` 重新扫描。

## 玩家属性与工具无限电量

1. 打开菜单 → 第 5 页“⚙ 内存功能”，滚动到“玩家属性”分组。
2. 按需勾选：无敌 / 无消耗饱食度 / 无消耗饥渴 / 无消耗氧气 / 不窒息 / 工具无限电量。勾选立即写入当前进程，取消勾选立即恢复对应倍率与速率标量。
3. 状态行显示当前生命、氧气、食物、水分与已启用项；“工具无限电量”显示“已充满 N 个工具 / 电池”。
4. 读档、死亡重生或切换存档后，程序会自动重新定位属性集与电量实例，无需重新勾选。

无敌会把 `DamageMultiplier`、`DamageMultiplierPhysical/Electrical/Heat/Cold/Radiation` 六个倍率写 0，并把 `Health` 当前值每 100ms 钉到 `MaxHealth`；如果只写倍率，仍可能被脚本伤害或环境秒杀，因此加了生命钉上限。无消耗饱食度 / 饥渴除了把速率标量写 0，还会把 `Food` / `Water` 保持满值——实测只写标量时食物和水仍会缓慢下降。无消耗氧气把氧气钉在上限；不窒息单独开启时氧气可以正常消耗，但低于 1 会被抬回 1，不会进入溺水伤害。关闭开关会恢复六个伤害倍率与三个速率标量为 1.0，但不会恢复已经顶满的食物 / 水分 / 氧气数值。

工具无限电量不依赖固定的工具列表：首次启用与每 30 秒扫描全部存活对象，缓存所有带 `EnergyLevel` / `MaxEnergyLevel` 属性的实例，随后每 0.5 秒把低于 `MaxEnergyLevel` 的 `EnergyLevel` 写满。实测覆盖手电、扫描仪、修理工具、信号弹、气囊、建造工具、电池与能量单元；当前存档识别 14 个实例。电量修改只对当前进程生效，退出游戏或读档后由游戏恢复存档值，重新进档会再次顶满。

验证记录：`evidence\attributes.json`、`evidence\menu-attributes.png`。命令行 `--attributes` 可在不打开菜单时读取当前值并写入该 JSON。

## 当前版本与数据范围

- 已验证游戏版本：`0.2.0.2-142521`，Unreal Engine 5.7（另保留 `0.2.0.1-141370` 布局）。
- 地图静态数据：108 个兴趣点 + 12 个生物群系，随 `data\` 目录发布；版本与来源见 `data\pois.json`、`data\regions.json` 的 `source` / `generated` 字段。
- 启动器 `Subnautica2.exe` SHA-256：`464059FBA2A71A20F694FD699E6002D3BC63648046E057F2C9E531843DA375BF`。
- 游戏主进程 `Subnautica2-Win64-Shipping.exe` SHA-256：`5EDE90F7161734C41E56F6712FC694C7F676D6D5254DFD178DCCC14EDCECDC10`。
- 世界目录从游戏安装根目录 `Manifest_UFSFiles_Win64.txt` 读取（进程路径向上查找，最多 6 层）；例如 `<SteamLibrary>\steamapps\common\Subnautica2\Manifest_UFSFiles_Win64.txt`。
- v1.5 起内置多套名称表 / 对象表布局，启动时按 `FName` 首项 `None` 与对象表数量自动匹配（当前 `CL142521`：名称池 RVA `0xC43EE00`、对象表 RVA `0xC50D250`；`CL141370` 为 `0xC445E00` / `0xC514250`）。两版偏移均下移 `0x7000`，其余字段偏移未变。都不匹配时状态栏提示“需更新读取配置”。
- 读取当前存档已加载区块中的 Actor；列表目录同时合并 `UWESeededResourceSpatialData` 世界生成表与 `Manifest_UFSFiles_Win64.txt` 资源/植物清单，尚未加载的远方物资仍显示“未加载”。2000 米是菜单允许的距离上限，实际覆盖由游戏加载范围决定。
- 使用屏幕透明叠加窗口，切换到其他应用时自动隐藏标记。独占全屏若无法显示，可在游戏中使用无边框窗口。
- 资源列表约每 2 秒刷新，相机约每 15 毫秒读取，资源状态每 100 毫秒读取。已采集、隐藏、正在销毁的对象均移除标记，即使对象仍留在世界中。布尔属性按各自位掩码读取。
- 游戏内已有的其他菜单/模组可继续运行，本程序使用 F10 开关物资显示、F8 打开世界地图。

## 文件与启动

本任务所有文件均在项目目录（仓库根）中：

| 文件 | 内容 |
| --- | --- |
| `ResourceESP.exe` | 可直接运行的 Windows x64 程序 |
| `启动物资ESP.cmd` | 双击启动 |
| `停止物资ESP.ps1` | 请求程序正常退出 |
| `settings.json` | 当前设置和自定义规则 |
| `settings.json.bak` | 上一次设置 |
| `icons\` | 导入的图标副本 |
| `status.json` | 最新连接和绘制状态 |
| `ResourceESP.log` | 程序日志 |
| `src\*.cs` | 完整源代码 |
| `evidence\` | 构建、数学检查、局内诊断和界面验证结果 |

程序从可执行文件位置确定工作区，所有输出使用工作区内的相对路径。正常启动以游戏窗口和游戏可执行文件路径识别目标。

## 构建与验证

在 `E:\DSH-G` 打开 PowerShell：

```powershell
Set-Location <仓库目录>
& .\build.ps1
& .\ResourceESP.exe --self-test
& .\ResourceESP.exe --diagnose
& .\ResourceESP.exe --import-config .\sn2map-user-config.json
& .\ResourceESP.exe --inventory-capacity
& .\ResourceESP.exe --set-inventory-capacity 100
```

构建依赖 Windows 自带 .NET Framework 4.x 编译器，运行无额外依赖。重新构建前通过菜单退出 ESP。

`--self-test` 验证投影中心、左右/上下方向、背面裁剪、转向、中文名称、关键词匹配、参数范围以及三种形状的绘制。`--diagnose` 对当前存档执行一次读取，输出物资统计及三种形状的图片后退出。
`work\scripts\sn2-probe.ps1` 只读校验名称池、对象表、角色/相机/世界字段偏移与资源坐标，输出 JSON，用于游戏更新后快速确认布局是否仍然匹配。

v1.6 的改名为 `--self-test` 断言（`evidence\filter-regression.json` 末项 `WorldSupplyLocker label`），判空结果看 `--diagnose` 的 `filtered_empty` 与 `crates` 数组；两者均在 `BUILD_OK` 后通过。

v1.3 绘制验证见 `evidence\filter-regression.json`，覆盖预设规则受总开关控制、矿物与金属合并、类型过滤、同材质不同类型独立开关及植物过滤。局内菜单验证见 `evidence\filter-ui-verification.json`，已通过树形开关、跨页面同步、配置保存、上级往返保留下级选择及搜索批量开关检查。历史三种形状和规则编辑检查见 `evidence\ui-verification.json`。

界面消息测试只验证菜单处理逻辑。真实键盘验证另见 `evidence\keyboard-verification.json`。v1.2 已在游戏前台实际发送键盘事件，Insert、F6、F9、Home 均通过打开、取得焦点、关闭检查，F10 通过开关及恢复检查，结果 `passed: true`。

根因是工作目录继承的 Low 完整性标记使可执行文件在管理员启动后仍以 Low 运行。启动器和构建脚本现对本程序文件设置 High 完整性标记。运行状态中的 `input_integrity` 和 `game_integrity` 已确认均为 `12288`（High）。此操作只涉及本任务的 `ResourceESP.exe`，原有游戏文件和系统策略保持原状。

向本目录写入 `verify-keyboard.request` 可触发一次测试；程序等待游戏获得焦点后才发送测试按键。也可运行 `src\verify_keyboard.py`，它通过当前实例执行测试并检查结果。

v1.1 当前存档读取已确认剔除 324 个已采集对象。旧版保留已采集 Actor 导致的幽灵矿物已由采集状态过滤处理。

## 视觉增强（2026-12-12）

按 Insert / F6 / F9 打开菜单，选择左侧 **视觉增强**。它独立于 F10 的物资标记总开关。

| 选项 | 功能 |
| --- | --- |
| 暗部提亮 | 显示 Gamma 2.20–4.40；建议从 3.00 开始 |
| 深海曝光补偿 | 曝光补偿 0–3 EV；明亮区域可调低或单独关闭 |
| 水下清晰 | 降低水下及生物群系后处理材质的权重，不移除几何遮挡，不等同于关闭所有雾效 |
| 去除暗角 | 关闭后处理暗角 |
| 关闭运动模糊 | 降低转动视角时的模糊 |
| 减少泛光 | 将后处理泛光强度降低至 0.10 |

**深海清晰预设** 一键启用上述六项，Gamma=3.00、曝光=1.50 EV；**全部关闭 / 恢复** 关闭所有视觉选项并恢复本工具修改前的参数。首次升级默认为全部关闭，设置自动保存在本项目的 settings.json。

参数通过当前游戏的反射属性解析，定期发现新加载的组件。退出 ESP、关闭选项或断开当前角色时尝试恢复修改前的参数；失效对象与已重新分配的材质数组不会回写。请通过程序的“退出 ESP”正常结束，以执行恢复流程。

验证：

- `ResourceESP.exe --self-test`：包括视觉设置边界、序列化、默认关闭和位掩码测试。
- `ResourceESP.exe --visual-ui-test`：验证预设、独立开关、数值事件与全部恢复；不启动游戏写入、不修改 settings.json，输出 `evidence/visual-menu.png` 和 `evidence/visual-ui-test.json`。
- 向项目目录写入 `verify-visuals.request`：由当前 ESP 的工作线程逐项验证真实参数写入、读回与恢复，输出 `evidence/visual-live-test.json`，测试后恢复此前的视觉开关。这不替代各类海域的观感测试。
- `tools/probe_visual.py <游戏PID>`：只读反射字段与活动组件，输出 `evidence/visual-probe.json`；使用 64 位 Python 3，无第三方 Python 依赖。

## 免材料合成与资源拾取倍率（2026-12-12）

菜单 → **内存功能** → 向下滚动到 **合成与资源拾取**：

- **无需物资合成**：启用当前世界 `UWEGameConfigComponent.GameSettings.CraftingSettings.bEnableNoCost`，不清空配方需求、不自动解锁蓝图。切换后重新打开制造 / 合成界面刷新材料提示。关闭或正常退出时恢复修改前的配置值。
- **启用资源拾取倍率**：整数 **1–100**，带 1 / 2 / 5 / 10 倍快捷按钮。默认不开启、默认 1 倍。只在本机玩家拾取材料的调用路径里重复执行游戏原生入包，每件额外物品使用独立 ID。不轮询倍增已有库存，不修改合成产物数量，也不修改其他玩家的背包。
- 类型范围为已加载的矿物、植物及材料资产；工具、装备、唯一物品、精炼锭 / 电线 / 玻璃等制造中间产物不参与。新加载的类型约每 3 秒发现一次。状态行显示识别类型数量、触发次数和最近一次原生入包成功次数；该次数来自游戏入包函数返回值，最终库存以背包快照为准。
- 背包空间不足仍由游戏决定是否允许拾取。功能关闭不回收已获得物品；物品会随游戏正常保存。联机时的最终物品结果仍由运行拾取逻辑的一方决定，本机开关不保证改变远端世界的结果。

实现限制：数量控制只替换一个经过指令特征校验的 `PickupItemAndGetID` 内部原生入包 CALL；不匹配的游戏版本显示定位错误，不按旧地址强制修改。每次额外入包仍经过游戏容量检查，首次失败或中途背包满时立即停止，保留第一次调用的返回值及物品 ID。切换开关以共享数据控制行为，正常退出时恢复原 CALL 并释放运行时内存。

修复记录：旧版只改变临时物品的 `Count`，但存储构造函数随后执行 `Count = 1`，导致“已触发”不等于材料真正增加。现改为原生入包调用循环，并保留原物品状态；额外 ID 来自本次运行随机种子和原子递增序列，不复用世界物品 ID。

2026-12-12：用户已在游戏中确认左键拾取倍率可用。此项为人工实测反馈，与本地自动化回归测试分别记录；此前等待拾取超时的自动快照报告不改写为通过。

验证命令（项目目录下执行）：

```powershell
.\ResourceESP.exe --self-test
.\ResourceESP.exe --economy-ui-test
Set-Content .\verify-economy.request verify
```

前两项分别验证实际执行的 Win64 入包控制逻辑（5 倍、100 倍、关闭、本机背包、材料过滤、部分容量、首次失败、独立 ID、原物品状态、第一次返回值 / ID 与活动调用计数）及菜单事件。最后一项由当前 ESP 工作线程验证真实免材料标志开关 / 恢复、拾取调用点特征和 5 倍配置启停，测试后恢复原设置。

结果：`evidence/pickup-stub-selftest.json`、`evidence/economy-selftest.json`、`evidence/economy-ui-test.json`、`evidence/economy-live-test.json`。参数测试不等同于实际拾取收益测试；查看状态行的“已触发”与实际背包数量确认当前存档的收益。

实际左键收益验证（从 workspace 根目录执行，使用 64 位 Python 3）：

```powershell
python work\Subnautica2ResourceESP-open\tools\verify_pickup_gain.py <游戏PID> --timeout 180
```

看到 `waiting_for_one_left_click_resource_pickup` 后，左键拾取一个材料，不进行丢弃、合成、消耗或背包转移。程序只读记录拾取前后的当前玩家库存，要求只有一次拾取事件、同一玩家 / 倍率、旧物品 ID 保留且实际单种材料增量等于倍率。结果写入 `evidence/pickup-gain-test.json`，原始记录为 `pickup-gain-before.json` / `pickup-gain-after.json`。退出码 0 表示完整倍率得到实测，1 表示结果未满足条件，2 表示等待超时、尚无实际拾取证据。原生成功次数相符但未达到倍率时单独标记 `partial_gain`，不记为完整通过。

## 移动速度与冲刺距离（2026-12-14）

菜单 → **内存功能** → **移动与冲刺**：

- **自定义移动速度**：0.10–10.00 倍，1.00 倍为原版。写入本机角色 `UWEMovementAttributeSet.MaxWalkSpeed` / `MaxSwimSpeed` 的 base 与 current，同时同步 `UWECharacterMovementComponent` 的行走 / 游泳 / 蹲行速度副本。关闭后恢复启用前数值。
- **自定义冲刺距离**：1–100 米。实测该游戏冲刺位移由 `GA_FinsDash_C.Dash Acceleration` 驱动（改 `Dash Duration` / 时长倍率无效），且冲刺后的滑行会拉长总位移，因此按两条实测点拟合 `D = 8.65 × (a ÷ 5000)^1.24` 反算加速度写入；关闭或正常退出时恢复原加速度。实测：5000 → 约 8.7 米，11767 → 23.3 米，19500 → 约 47 米。
- **冲刺无冷却**：清空冲刺能力实例上的 `CooldownGameplayEffectClass` 绑定（原冷却效果 `GE_FinsDash_Cooldown_C` 为 5 秒），可持续冲刺；不修改冷却效果数值本身，关闭或正常退出时恢复原绑定。
- 冲刺实际距离受墙体、地形、入水/出水与按键时长影响；状态行显示标定基准与最近一次实测（`evidence/move-travel-test.json`）。
- 两项独立开关；只影响本机角色，不修改存档，也不影响其他玩家。联机时最终位移仍由游戏模拟与碰撞决定，斜坡、墙体和被击退会缩短实际距离。

验证命令（项目目录）：

```powershell
.\ResourceESP.exe --self-test
.\ResourceESP.exe --movement-ui-test
Set-Content .\verify-movement.request verify
```

前两项验证冲刺加速度标定式、参数上下界与菜单事件；`verify-movement.request` 由当前 ESP 真实写入 2 倍速度 / 10 米冲刺、读回并恢复，结果 `evidence/movement-live-test.json`。实测位移需在游戏内移动与冲刺，可用：

```powershell
python work\Subnautica2ResourceESP-open\tools\verify_move_travel.py <游戏PID> --seconds 25 --dash-target 10
```

执行后先直行游泳数秒，再冲刺一次；报告 `evidence/move-travel-test.json` 的持续速度与冲刺位移。写入 / 读回 / 恢复通过不等于实际位移已按目标生效。

## 长臂猿：无视距离交互 / 拾取（2026-12-14）

菜单 → **内存功能** → **长臂猿（无视距离交互 / 拾取）**：

- 勾选“启用长臂猿”，把“交互与拾取距离”设为 2–2000 米，或点 10 / 50 / 200 / 500 快捷按钮。默认 50 米。
- 写入本机 Pawn 拥有的能力实例；即使能力在重生 / 重新授予后重建，也会按 `Outer == Pawn` 自动重新发现：

| 对象 | 字段 | 偏移 | 类型 | 原版 |
| --- | --- | --- | --- | --- |
| `GA_Interact_C` | `MaxDistance` | `0x3D0` | float（厘米） | 200.0 |
| `GA_Pickup_C` | `MaxDistance` | `0x3D0` | float（厘米） | 200.0 |
| `GA_Pickup_C` | `MaxPickupDistanceMeters` | `0x540` | int32（米） | 2 |
| `WidgetInteractionComponent` | `InteractionDistance` | `0x28C` | float（厘米） | 200.0 |
| `UWEInteractComponent` | `UWEMaxHoverTargetMeters` | `0xC8` | int32（米） | 50 |

- 写入前保存原值；关闭开关、切换角色或退出 ESP 时按原类型恢复。状态行显示“长臂猿 N 米 · 交互与拾取已写入 · N 个距离参数”，`status.json` 的 `long_arm` 节点同步 `enabled / meters / applied / targets / status`。
- 本功能只改判定距离，不穿墙：准星对着目标且中间无遮挡时，远处物资可直接拾取，远处开关 / 舱门 / 终端可直接互动。实际是否可交互仍由游戏的目标标签与碰撞决定。
- 验证：向当前 ESP 发送 `verify-longarm.request`，程序会写入 120 米、读回 int 120 与 float 12000、恢复并写 `evidence/longarm-live-test.json`；`--longarm-ui-test` 校验菜单开关、数值事件、上下界与重置并输出 `evidence/longarm-menu.png`。

## 自动摸鱼：附近鱼类自动拾取（2026-12-14）

菜单 → **自动拾取**（左侧第 7 页，独立列表页）：

- 页面顶部是“自动拾取列表”：勾选需要自动拾取的鱼类（脊尾鱼、Pneumo、水母环、水蛞蝓、沙矛幼体、半月鱼、方鱼、海橄榄、Geordie、电Geordie、闪光蛞蝓、侦察鳐、猎犬鱼、髓裂鱼、啃咬鲨、海蛙、闪光鱼），取消勾选即不再拾取该类。
- 勾选“启用自动拾鱼”，设置 3–300 米范围（默认 30 米）。不需要瞄准、不移动视角、不发送按键。
- 首次运行 ESP 时会自动安装游戏内脚本到 `ue4ss/Mods/ZZAutoFish/Scripts/main.lua`，并把 `ZZAutoFish : 1` 追加到 `ue4ss/Mods/mods.txt`（已有备份）。已安装 UE4SS 的游戏无需手动拷贝；安装后在游戏里按一次 **Ctrl+R** 热重载，或重启游戏。
- 脚本在游戏线程每 0.4 秒扫描附近的可抓鱼类（脊尾鱼、Pneumo、JellyRing、WaterSlug、Sandspear 幼体等），对最近一条调用玩家背包组件的 `UWEInventoryComponent.PickupItem(鱼Actor)`。入包、移除鱼 Actor、背包容量校验全部走游戏自身函数。
- ESP 只读写两个文本文件：`autofish.cfg`（`enabled` / `meters`，由菜单即时写入）与 `autofish.status`（脚本回写 `picked` / `target`）。状态行显示已抓条数与最近鱼类，`status.json` 的 `auto_pickup` 节点同步 `enabled / meters / key / applied / count / target / status`。
- 不支持没有 UE4SS 的游戏环境：此时状态行仍显示已启用，但不会有脚本执行；安装日志见 `ResourceESP.log` 的 `autofish mod installed=true/false`。卸载：删除 `ue4ss/Mods/ZZAutoFish` 并从 `mods.txt` 去掉对应行（或恢复 `mods.txt.bak-autofish`）。
- 抓鱼仍受背包空间与游戏自身判定限制。验证：`--autopickup-ui-test` 校验开关、范围上下界、按键选择、重置与设置隔离，输出 `evidence/autopickup-menu.png`；`--self-test` 校验默认值与范围。

## 物资显示流畅度（2026-12-14）

- 引擎每帧先发布相机 / 玩家坐标，再把世界扫描切成 40ms 小片执行，避免一次数百毫秒的扫描冻结叠加层；扫描完成后再刷新物资列表。
- 标记图形按“形状 / 大小 / 颜色 / 分类”缓存为位图，文字去掉阴影第二遍绘制；合成质量改为 HighSpeed，取消每帧强制 Flush。
- 相机、玩家、筛选、物资数量都没变化时跳过重绘与 `UpdateLayeredWindow`；空场或静止时 CPU 占用明显下降。
- 完整扫描间隔 5 秒，蓝图刷新 60 秒，移动 / 视觉组件发现改为 10–20 秒或角色切换时触发。
- `status.json` 新增 `render_ms`、`paint_ms`、`blit_ms`、`scan_refresh_ms`、`scan_loop_ms`，便于定位卡顿来源。

## 退出与移除

点击“退出 ESP”，或运行 `停止物资ESP.ps1`。退出后标记消失；本次任务未改写游戏安装文件或存档。退出程序后可删除本任务目录。
