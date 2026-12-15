# TarkovMapTool - 逃离塔科夫外置地图定位工具

一个 Windows 桌面程序：把《逃离塔科夫》截图文件名里的玩家坐标与朝向解析出来，在置顶的地图浮窗上标记位置和视角方向。**只读取截图文件名，不读取游戏内存、不修改游戏客户端。**

---

## ✨ 功能特性

- **实时定位浮窗**：无边框置顶，锁定后不会误触；解锁后可拖动、右下角拖拽缩放；右键菜单可锁定/解锁、缩放、重置、关闭。
- **深色现代界面**：圆角卡片式主界面，左侧地图列表直接显示每张地图的状态（已校准 / 未校准 / 缺少图片），高 DPI（Per-Monitor V2）自适应。
- **多点地图校准**：
  - 在浮窗或独立预览窗口中选点（≥2 个点），2 个点使用相似变换，3 个点及以上使用 Householder QR 最小二乘仿射拟合；
  - 校准点自动保存，重启后可继续查看、增删；列表右侧显示每个点的残差，完成校准后给出 RMSE 与最大误差；
  - 校准数据变更后只刷新视口，不会重新加载地图大图。
- **地图预览**：滚轮以鼠标为中心缩放、拖动平移、方向键平移、`F`/`Home` 适应窗口、悬停实时显示像素与游戏坐标、地图上绘制校准点编号。
- **全局热键**：截图刷新、放大浮窗、缩小浮窗均可自定义（默认不设置）。
- **截图监控**：文件监视只作为触发信号，去抖后直接解析新截图文件名；支持全局热键强制刷新最新截图。
- **配置统一持久化**：全部设置、地图列表、校准矩阵与校准点保存在 `%APPDATA%\TarkovMapTool\config.json`，原子写入并保留 `.bak` 备份，文件损坏时自动恢复并另存损坏副本。
- **旧版本数据自动迁移**：首次启动时自动读取旧版 `mapconfig.json`、`calibration_points.json` 与旧 `user.config`。

## 🖥️ 运行环境

- Windows 10 / 11（x64）
- .NET 8 Desktop Runtime（下载自包含版本则不需要）
- 不再支持 Windows 7（v2.0 起迁移到 .NET 8）

## 📥 下载与安装

前往 Releases 页面，按需下载以下两个压缩包之一：

| 压缩包 | 内容 | 适用场景 |
|--------|------|----------|
| `TarkovMapTool-v2.0.0-clean.zip` | 程序本体（框架依赖），**不含**地图图片与配置 | 已有地图图片 / 校准数据，或想自行准备 |
| `TarkovMapTool-v2.0.0-with-maps.zip` | 程序本体 + `maps/` 地图图片 + 旧版 `mapconfig.json`（首次启动自动迁移为 v2 配置） | 快速上手或从 v1.x 升级测试（约 86 MB） |

> 两个包都只包含程序，不包含 .NET 运行时；需要先安装 .NET 8 Desktop Runtime（或使用自包含发布）。`with-maps` 包中的地图图片来自社区整理，仅随 Release 方便测试，版权归原作者所有，如不需要请自行删除或替换。

1. 解压到任意目录（路径不要包含特殊字符）。
2. `clean` 包需要自行准备地图图片放入程序目录下的 `maps` 文件夹，文件名需与下方列表一致；`with-maps` 包已自带这些图片：

   | 地图 | 文件名 | 地图 | 文件名 |
   |------|--------|------|--------|
   | 中心区 | `Center.png` | 灯塔 | `Lighthouse.png` |
   | 塔科夫街区 | `Streets.png` | 储备站 | `Reserve.png` |
   | 海岸线 | `Shoreline.png` | 海关 | `Customs.png` |
   | 立交桥 | `Interchange.png` | 工厂 | `Factory.png` |
   | 森林 | `Woods.png` | 实验室 | `Labs.png` |
   | 迷宫 | `Labyrinth.png` | 码头 | `Docks.png` |

3. 运行 `TarkovMapTool.exe`。首次启动会要求选择截图目录（通常为 `文档\Escape from Tarkov\Screenshots`）。

> 程序仅读取 `maps` 目录中的 PNG 文件用于显示；图片仅在内存中解码，不锁定源文件。

## 🔧 使用教程

### 基本操作

1. **设置截图目录**：点击「浏览...」，选择塔科夫截图文件夹。程序通过文件名中的坐标与四元数更新玩家位置。
2. **启动地图浮窗**：点击「启动地图浮窗」。浮窗默认锁定，位置与大小会保存。
3. **切换地图**：在左侧地图列表点击地图；浮窗与预览窗同步切换，并显示该地图的已保存校准点。
4. **解锁/缩放**：点击「解锁」后可在浮窗上拖动移动、右下角拖拽缩放；也可在浮窗右键菜单中解锁/锁定。使用全局快捷键或浮窗右键菜单缩放。
5. **状态栏**：底部状态栏显示最新操作结果、校准 RMSE 与保存失败提示。

### 地图校准

必须为每张地图校准后才能定位。至少需要 2 个已知游戏坐标的特征点：

1. 启动浮窗或打开预览地图。
2. 点击「添加校准点」，在对话框输入该地点在游戏内显示的 X / Z 坐标（会预填最近一次截图解析出的坐标）。
3. 在地图上左键点击对应的像素位置（浮窗：右键拖动平移、滚轮缩放、`Esc` 取消；预览：拖动平移、滚轮缩放、`Esc` 取消）。
4. 重复添加至少 2 个点，分布越分散精度越高。列表右侧会显示每个点相对当前已保存仿射的残差。
5. 选中不需要的点点击「删除所选」或按 `Delete` 删除；点击「完成校准」保存并立即生效，状态栏会显示拟合方式、RMSE 与最大误差。

> 浮窗与预览同时打开时，「添加校准点」优先在浮窗上选点。

### 预览窗口快捷键

| 按键 | 功能 |
|------|------|
| 滚轮 | 以鼠标为中心缩放 |
| 左键/右键拖动 | 平移地图 |
| 方向键 | 平移地图 |
| `F` / `Home` / `+` / `-` | 适应窗口 / 适应窗口 / 放大 / 缩小 |
| `Esc` | 取消校准选点 |

### 截图文件命名

程序解析形如下面格式的文件名（塔科夫默认截图命名）：

```
2026-10-16[17-52]_-186.91, 15.89, -16.22_-0.05623, -0.57061, 0.04001, -0.81832_12.12 (0).png
└─ 时间戳 ──────┘ └─ X, Y, Z 坐标 ──────┘ └──── 朝向四元数 (x,y,z,w) ───────┘
```

取最新截图时优先按文件名中的时间前缀筛选（不访问文件系统），同一分钟内再按修改时间取最新；遇到非标准命名时退回逐个比较修改时间。

## ⚙️ 配置文件说明

- 配置文件：`%APPDATA%\TarkovMapTool\config.json`（含设置、地图列表、仿射矩阵、校准点、浮窗位置）。若该目录不可写，会自动回退到 `<exe目录>\data\config.json` 或 `%LOCALAPPDATA%\TarkovMapTool\config.json`。
- 写入方式：先写临时文件再替换，并保留 `config.json.bak`。
- 若 `config.json` 无法解析，会另存为 `config.corrupt-时间.json` 并尝试从 `.bak` 恢复；仍失败则以默认配置启动并提示。
- 首次启动迁移：旧版 exe 同目录的 `mapconfig.json`（仿射矩阵）、`calibration_points.json`（校准点）和 `%LOCALAPPDATA%\TarkovMapTool\...\user.config`（设置），迁移后旧文件原样保留。

## 📈 性能说明（v2.0）

v2.0 针对“每次截图刷新/定位时卡顿”重写了截图链路与渲染链路，实测数据（Customs 9229×5398，截图目录 2538 个 PNG）：

| 项目 | 优化前 | 优化后 |
|------|--------|--------|
| 取最新截图（全目录扫描） | ~3.6 s（比较器里反复 `File.GetCreationTime` 排序） | ~3 ms（文件名时间前缀 + 少量修改时间） |
| 截图事件触发 | 同步 `Invoke` 到 UI 线程后全目录排序 | 事件路径直接解析，去抖 150 ms，后台线程完成，UI 线程零文件系统访问 |
| 每帧绘制 400×300 @0.3x | ~15 ms（每帧从原图双线性重采样） | ~0.03 ms（精确缩放全图副本 1:1 拷贝；首次构建约 55 ms，一次性） |
| 切换地图 | UI 线程同步读盘解码 | 后台线程解码并预生成 1/2…1/16 缩放档位，完成后发布，切换期间显示占位提示 |

实现要点：

- 截图监控（`Core/ScreenshotMonitor.cs`）：文件事件只作为触发信号；去抖、后台解析、按路径去重；结果信号量后切回 UI 线程；`SnapshotDetected` 触发的后台解析与 `FileSystemWatcher` 解耦。
- 地图渲染（`Core/MapImage.cs`、`MapRenderer.cs`、`MapViewport.cs`）：解码后生成缩放金字塔；小倍率（≤0.5）用与当前 zoom 一致的全图副本做 1:1 拷贝；图像缓存（LRU）供浮窗与预览共享；`Image` 经内存流解码，不锁定图片文件。
- 浮窗与预览共用 `MapViewport`，修掉了旧版三套互不一致的坐标变换。
- 位置/朝向未变化时跳过多余重绘；仿射逆变换在绘制时缓存使用。

## 🧑‍💻 开发编译

环境：Visual Studio 2022（含 .NET 桌面开发）或 .NET SDK 9.0.3xx。

> 仓库通过 `global.json` 固定使用 9.0.3xx SDK 以匹配本机已安装的 net8.0 目标包；如需其他 SDK 版本可自行调整 `global.json` 或删除该文件。项目本身目标框架为 `net8.0-windows`，不依赖任何第三方 NuGet 包（`NuGet.config` 已清空包源以支持离线构建）。

```bash
git clone https://github.com/DDIV151/TarkovMapTool.git
cd TarkovMapTool
dotnet build TarkovMapTool.sln -c Release
# 产物：bin/Release/net8.0-windows/
```

发布单个压缩包（框架依赖，需要 .NET 8 Desktop Runtime）：

```bash
dotnet publish TarkovMapTool.csproj -c Release -o publish/TarkovMapTool
```

### 项目结构

```
Core/                      与界面无关的核心逻辑
  ConfigStore.cs           统一配置存储、原子写入、损坏恢复、旧数据迁移
  MapModels.cs             AppConfig / MapConfig / 校准点数据模型
  LegacyMigration.cs       旧版 mapconfig.json / calibration_points.json / user.config 读取
  ScreenshotParser.cs      截图文件名解析（GeneratedRegex，文化无关）
  ScreenshotMonitor.cs     截图目录监控、去抖、后台解析、最新文件查找
  CalibrationSolver.cs     2 点相似变换 / 多点 QR 最小二乘仿射拟合与残差
  AffineTransform.cs       仿射变换与逆变换
  MapImage.cs              解码、缩放金字塔、精确 zoom 全图副本
  MapImageCache.cs         图像 LRU 缓存与异步加载
  MapViewport.cs           屏幕与图像坐标换算、缩放/平移/适应窗口
  MapRenderer.cs           按缩放档位选择绘制路径（1:1 拷贝 / 档位缩放）
UI/
  Theme.cs                 深色配色、字体、圆角绘制、深色标题栏与菜单
  ThemedControls.cs        ThemedButton / CardPanel / DarkListBox
  MainForm.cs              主窗体逻辑（热键、截图、校准、浮窗/预览管理）
  MainForm.Layout.cs       主窗体布局构建
MapOverlayForm.cs          置顶地图浮窗
MapPreviewForm.cs          地图预览窗口
CoordinateInputForm.cs     游戏坐标输入对话框
HotkeyCaptureForm.cs       快捷键采集对话框
Program.cs                 入口
```

## 📄 许可证

MIT，详见 LICENSE。

## ⚠️ 免责声明

本工具仅解析游戏截图文件名中的坐标，不读取游戏内存、不修改游戏客户端，仅供学习与个人使用。使用本工具产生的任何游戏内违规或封号风险由使用者自行承担。

## 🙏 致谢

- 灵感来源于各类塔科夫地图工具。
- v2.0 起移除 Newtonsoft.Json，改用 .NET 内置的 `System.Text.Json`。
