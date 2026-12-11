# 地图数据

| 文件 | 内容 | 来源 / 许可 |
| --- | --- | --- |
| `pois.json` | 108 个兴趣点：`{name,category,x,y,z}`，坐标单位厘米 | `wiki.subnautica.com/sn2/Map:Proteus?action=raw`，CC BY-NC-SA 3.0 |
| `regions.json` | 12 个生物群系多边形：`{name,color,points:[x0,y0,x1,y1,...]}` | `github.com/joric/subnautica` 的 `data/regions.json`，Unlicense |
| `sn2map-user-config.example.json` | sn2map / MapGenie 风格用户配置示例，仅含 `categoryVisible`、收藏与显示选项，**不含坐标** | 用户导出示例，随仓库分发 |

`sn2map-user-config.example.json` 中 6 个分类均为 `false`。在地图页点击“导入地图配置”选择该文件后，沉船、废弃基地、救生舱、兴趣点、外星结构、黑匣子会被隐藏；点击底部 POI 图例可逐项恢复。导入只影响当前会话，重启 ESP 后恢复全部显示。

`sn2map-user-config.example.json` 的 SHA-256：

```text
A2BCF084D2ABE848E32A8891F456F05980AAC23E67AAF3A3A0C643FD9D961781
```

项目代码为 MIT；`pois.json` 与 `regions.json` 的数据沿用上游许可，再分发时保留文件内的 `source` 字段与本说明。
