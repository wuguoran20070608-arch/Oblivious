# Oblivious 3.4 R2

**Windows 11 x64 天气应用** · WinUI 3 · Fluent UI · Win2D

**[下载 Windows x64 预发布版](https://github.com/wuguoran20070608-arch/Oblivious/releases/download/v3.4.0-r2/Oblivious-3.4-Windows-x64.zip)** · [发布页与 SHA-256](https://github.com/wuguoran20070608-arch/Oblivious/releases/tag/v3.4.0-r2) · [3.0 正式版](https://github.com/wuguoran20070608-arch/Oblivious/releases/tag/v3.0.0)

[使用说明](使用说明.txt) · [3.4 R2 更新与已知限制](docs/Release-3.4-R2.md) · [区县与风景](docs/区县与风景.md) · [数据来源与许可](Notices/Weather-3.4.txt) · [构建源码](#在-windows-x64-上构建)

请把 ZIP 完整解压到新目录，再运行 **Oblivious.exe**。自包含的 Windows 11 x64 版本无需另装 .NET，尚未做数字签名。3.4 与 3.0 共用本机设置和收藏，切换版本前请退出当前实例。

**3.4 R2 预发布版** 把十个天气板块接入同一个窗口。按 **F6** 打开天气导航，按 **Ctrl+F** 主动搜索。启动、侧栏跳转和单纯获得焦点都保持搜索建议关闭。运行 `Oblivious.exe --hourly` 可直接打开逐时预报。

![3.4 实测，打开天气导航](docs/3.4-集成验收/导航.png)

## 在 3.4 看天气

1. **当前天气 → 每小时预报 → 未来七天**。切换日期、指标与图表或列表。侧栏作为浮层展开，保留正文宽度。窄于 800 DIP 时使用标题栏的菜单。
2. **天气详细信息**。按容器宽度显示一至四列，共十二张卡。温度排在第一，湿度排在第六。九张卡定位到逐时预报，按 Esc 返回。空气质量指数、太阳、月相打开详情。空气质量取自独立请求，采用 US AQI。
3. **天气地图**。同窗展开后可拖动、缩放、临时选点、播放和返回。气温、逐时降水、风速、云量、相对湿度、能见度、海平面气压和露点采用逐时模型格点，另有降雪量和区域空气质量图。地图按城市载入有限范围，跨区域请切换城市。武汉有更精细的矢量底图。
4. **月度天气 → 天气概况**。共用逐日资料和选择的年月。区分历史再分析、归档预报、当前预报、常年平均值与缺测。日累计至少 0.1 mm 计作雨雪日，常年值参与时显示约数。“查看该月趋势”会联动下方图表。
5. **月度天气趋势 → 天气信息 → 每日摘要**。默认过去十二个月，可筛选年月和指标。温度、降水、湿度、风速共用逐日数据。按方向键浏览，点击固定，按 Esc 退出读数。双表分别统计极值与四项日值的最大、平均和最小。降雪量用 cm，液态水量用 mm。

![3.4 实测，武汉区域地图](docs/3.4-集成验收/地图.png)

### 资料范围

- 地图的雷达回波来自 RainViewer 历史观测。MET Norway 短临外推只在服务覆盖的选点有有效资料时显示。只有回波与选点预测都连续且时长满足要求时，地图才提供组合四小时视图。每小时预报里的四小时降水图使用另一套模型数据。
- 天气预警支持香港天文台和美国 NWS 的可查询地区。闪电来源为 FMI，限欧洲北部部分地区。热带气旋使用 GDACS 的事件和路径，实时查询不可用时标明历史日期。无返回记录不能说明当地安全。
- 武汉、北京、上海参考网格有内置常年资料，其他地点按需下载。没有可核验的数据时保留空缺。更新时间以界面标注为准，热带气旋事件的公历日期标注 UTC。
- 程序使用原生 WinUI 3 控件与 Fluent 资源，Win2D 和 Composition 负责绘图、风场及动态背景。详细来源与条件见[气象与地理资料](Notices/Weather-3.4.txt)。

![武汉在线数据，深色每小时预报](docs/3.3-每小时预报/画面/live-dark.png)

## 每小时预报

- 标准宽度同时显示概览、降水、风速、湿度、云量、气压、紫外线、可见度和体感温度。小窗从标题旁的菜单切换。切到列表，展开可查看云量、可见度、阵风、湿度、露点、气压和紫外线。
- 默认从当前整点往前两小时起展示 24 小时。日期条的箭头只移动日期卡，图中的箭头切换当地自然日。点「回到当前」恢复滚动窗口。昨天使用历史模型数据。日卡包括今天在内最多展示十个预报日，具体取决于接口返回。
- 悬停看读数，点按固定。时间标签间的每一个小时都可选。图表和列表共用一条时间轴。日出、日落按分钟定位，月相按所选城市傍晚估算。温度和体感可互相对照，湿度可叠加露点，风速可叠加阵风。
- 降水量对应标注时刻之前的区间，统一使用水当量。降水柱为 mm/h，累计线为本图起点以来的 mm。日卡用服务提供的日总量和全天最高降水概率。四小时图来自 16 个连续的 15 分钟区间，部分地区由小时模型插值。缓存模式和缺少短时数据时停用这个选项。
- 日卡温度采用日预报。其他高低值取完整自然日内的有效小时，云量按昼夜分别取平均，日夜图标取相应时段最常见的天气码。可见度文字仅供快速比较。未知值用「—」显示，缺测处曲线断开。

本版保留 3.2 的 12 座城市、196 幅风景。按原画分别标出路面、栏杆、水域和灯具，随窗口裁切一起变换。实况与演示均使用本地素材。

![武汉洪山区的华中科技大学，晴天场景演示](docs/3.2-场景重制/画面/420111-day-full.jpg)

## 从武汉到 12 座热门城市

点标题栏的 **使用当前位置**，或打开 **地点与定位 → 武汉 → 洪山区**。按 **Ctrl+F** 搜索“华科”、`HUST`、`wuchang`、黄鹤楼、木兰天池或全名。输入“光谷”时选择洪山区或江夏区。点星标可以分别收藏多个区县。

| 武汉样板 | 洪山区 | 武昌区 | 黄陂区 |
| --- | --- | --- | --- |
| 风景 | 华中科技大学 | 黄鹤楼 | 木兰天池 |
| 演示 | ![校园晴天](docs/3.2-场景重制/画面/420111-day-full.jpg) | ![黄鹤楼夜景](docs/3.2-场景重制/画面/420106-night-full.jpg) | ![木兰天池晚霞](docs/3.2-场景重制/画面/420116-dusk-full.jpg) |

热门城市按原版地点菜单选取。武汉、北京、上海、广州、深圳、杭州、成都、重庆、南京、西安、长沙、天津共覆盖 **184 个区、县、自治县和县级市**，各有一幅独立插画。另有 12 幅全市风景。参见 [各区县地标清单](docs/区县与风景.md)。

- **实况** 使用区内代表点查询。地标用于辨认地点，预报对应的模型网格可能覆盖多个相邻地区。用户可以照常检索其他城市并查看经典山湖背景。
- **演示** 点风景右下角的图标或地标名称可以自由换景，返回列表可切换城市或选“经典山湖”。此时实况、收藏和缓存保持独立。退出演示回到实况。在实况中点地标会切换预报地点。窗口较窄且系统文字过大时，仍可使用顶部的地点菜单。
- **使用当前位置** 点击后向 Windows 申请一次位置。只有可靠来源、精度在 3 公里内、唯一匹配且误差范围避开区界时才自动选区县。靠近区界会列出候选项。按 Esc 或取消保留原地点。
- **确认城市** 若只能判断大致位置，定位中心在已收录区内且误差不超过 50 公里，可以确认全市或手选区县。误差超过 25 公里时只建议城市。涉及多座已收录城市会先让你选城市。默认位置、来源不明、超出范围时可手选或按 Ctrl+F 搜索。未确认前不切换天气。
- **无法定位** 可在原菜单中重试或手选。权限被拒绝时可主动查看 Windows 位置设置。定位和天气更新分别处理，天气服务限流时仍可选择地点、查看已有缓存。
- **离线覆盖** 只在上述 12 城内判断区县。设备坐标仅用于本地匹配，应用不保存或向天气服务提交设备坐标。没有接入在线逆地理编码。区界来自 [OpenStreetMap 贡献者](https://www.openstreetmap.org/copyright)，使用 [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/)。[来源与数据](Notices/Places-Data.txt) · [离线索引重建](Tools/Places/README.md)
- **场景** 读取本地插画，用 Win2D 叠加环境效果。夜间点亮部分建筑，水面与街道使用不同的风雨效果。区县图片缺失时优先回到所属城市，再回到经典山湖。所有地标均为艺术演绎。

## 看 3.2 的变化

1. 洪山区选晴天、阴天和雨天，观察树冠、脚底和路面。武昌区的黄鹤楼从广场看向主楼，只保留此视角看得到的石阶与树林。黄陂区的木兰天池在晴夜保留暗山和湖水。
2. 切到成都成华区，收起风景再展开，检查鞋底和护栏。112 幅有可站立的地面。另 84 幅以高空、山谷、水面等为前景，隐藏旅行者并保留衣服按钮。每幅的原因见[站位说明](Art/3.2/standby.json)。
3. 打开设置，分别调整 **场景光影** 的节能、标准、精细三档和 **天气动效** 的标准、轻量、关闭三档。换成天津红桥区、上海浦东新区或重庆渝中区的晴夜，观察轮体、灯带和水面。
4. 画面保持固定季节和机位。32 幅有估计朝向，其他画面减弱直射光，省去无依据的定向长影。星空、亮灯、积雪和波纹是视觉演绎。逐景资料与局限见[制图档案](Art/3.2/README.md)。

![黄陂木兰天池的晴夜与树冠](docs/3.2-场景重制/画面/420116-night-banner.jpg)

## 天气与旅行者

![旅行者在经典山湖场景中迎风扶帽](docs/wind.png)

选一座城市或一个区县，查看逐小时趋势和独立的七日预报。风向和风速会改变湖面与草木的运动，体感温度决定旅行者的衣物。可以打开场景演示，试着让风从静止升至 34 km/h，再升至 45 km/h，观察旅行者怎样扶住帽檐、收起帽子。

| 常用操作 | 快捷键 |
| --- | --- |
| 展开或收起天气导航 | F6 |
| 搜索城市、区县、拼音或地标 | Ctrl+F |
| 查看次日当地 08:00 的风速 | Ctrl+M |
| 回到原来的时段或退出演示 | Esc |
| 刷新实况 | F5 |

<details>
<summary>展开查看区县实况首页</summary>

![夜间实况、逐小时曲线、七日预报、风速、相对湿度与日出日落](docs/3.2-场景重制/画面/420106-live.png)

</details>

窗口、控件与弹出层使用原生 WinUI 3 XAML。景色来自 GPT 图片生成工具，场景由 Win2D 和 Microsoft.UI.Composition 在本地实时绘制。便携版包含运行时，无需开发环境或图片服务密钥。

## 第一次使用

完整解压便携包后双击 `Oblivious.exe`，所有依赖和子目录应一起保留。默认城市是武汉。按 **Ctrl+F** 搜索城市，按 **F5** 刷新，按 **Esc** 退出场景演示。应用未做数字签名。

1. 选 **场景演示 → 晴天 → 展开风景**。将体感设为 30°C，风从 0 调至 34 km/h，再把来向从 90° 调到 270°。看花草、发梢、衣角、湖面和扶帽动作。
2. 将体感调至 −5、5、14、22、30°C，比较同一位旅行者的五套穿搭。点人物或衣服图标查看依据。隐藏后可从设置重新显示。
3. 试试雨天，风速持续达到 30 km/h 后会收起伞，改穿带帽雨衣。雷雨时默认穿雨衣。雪天加保暖层和雪地靴，日照较强的温暖晴天会戴遮阳帽。
4. 可以单独开启环境音。声音由本地合成器生成，默认静音。窗口失去焦点、最小化或横幅滚出视口后静音。Windows 关闭系统动画时保留静态风景。
5. 演示的天气、体感、风速、风向互相配合。选择另一个天气会加载一套演示读数，之后可分别调节。演示期间，横幅下的城市预报仍是真实查询结果。退出演示或换城即恢复实况，不会把演示读数写入缓存。首次离线也能单独进入演示。
6. 将键盘焦点移入日期条、逐时图表或横向列表。左右键逐小时移动，Page Up、Page Down 翻页，Home、End 到首尾，Ctrl+M 查看次日 08:00 的风速，Esc 返回原指标和时段。首个跨日时刻标记日期。七日表的颜色条反映当天最低到最高的温度在这一周中的位置，百分数为全天最高降水概率。悬停或点按某天查看完整日期。

## 动效和预报实现

1. `Core/TravelerMotion.cs` 把读数、阵风反应与道具状态分开。帽子和伞的风速边界分别是 39 和 30 km/h。普通越界持续约 0.6 秒才切换，雷雨优先收伞。关闭动画后直接落在最终穿戴状态。
2. `Core/TravelerActing.cs` 负责视线、眨眼、呼吸、重心、肢体跟随与手指定位。肩肘腕共用一套关节解算，肩头积雪在接触后散开，围巾根部固定。渲染路径在 `Scene/TravelerRig.cs`、`Clothing.cs` 和 `Portrait.cs`。
3. `HourlyPanel.cs`、`HourlyDates.cs`、`HourlyInteraction.cs` 和 `KeyboardNavigation.cs` 管理逐时控件与焦点。`Core/ForecastTimeline.cs` 按绝对时间定位，按城市时区划分日期。夏令时切换日允许 23 或 25 小时。`Core/ForecastPlot.cs` 统一柱、读数、标签与太阳事件坐标，`HourlyTrend.cs` 对连续样本分段绘制，`HourlyIcons.cs` 绘制常用天气图标。`WeatherService.cs` 同时保留从当时起 24 至 48 小时及未来七日的旧接口，使用 v2 缓存并兼容读取 v1。
4. `WeatherTransition.cs`、`Core/SceneBlend.cs` 与 `ExpandView.cs` 管理异步解码、切换权重、遮罩与可中断的展开。图表详情淡入 83 ms，指标切换淡入 167 ms，完整展开约 250 ms，天气交叠 333 ms。最小化和风景滚出视口后暂停。验证程序模拟慢解码、坏图与连续请求。
5. 十种天气各有独立的光照、风场与环境表现，五档衣物可以叠加雨具、围巾和雪地靴。隐藏人物、环境音、系统主题及动效设置保持独立。实况按城市时区计算，明早快捷入口按预报基准日的次日定位，离线显示绝对日期。

## 场景与穿搭

| 体感温度 | 旅行者的基础衣物 |
| --- | --- |
| 低于 0°C | 羽绒服、围巾、毛线帽和手套 |
| 0 至不足 10°C | 厚夹克、针织内搭和长裤 |
| 10 至不足 18°C | 防风外套和长裤 |
| 18 至不足 26°C | 轻薄上衣和休闲裤 |
| 26°C 起 | 透气短袖和短裤 |

实况优先按体感选衣，缺测时按气温。实况同一城市在衣物分档边界使用约 1°C 的缓冲，演示采用精确分档。天气附加物会覆盖基础搭配。缺失的风速、风向和降水量保留缺测状态。有估计朝向的场景将气象风向换算到镜头坐标，其余场景沿用朝北视角。短时风力起伏是视觉模拟。山湖景色、人物及穿搭是艺术演绎。

- `src/Core` 负责天气、地名、缓存、风向平滑、穿搭和立体声合成。风矢量和绘制时间独立于底图切换。
- `src/Scene` 绘制云雾、水纹、飞鸟、花草、光照、雨雪与旅行者。人物使用关节、骨段和服装路径，脚底与近景岩岸共享投影。人物参考图不会在运行时整张变形播放。
- `src/Atmosphere.cs` 管理 Win2D 设备、绘图表面、动画节奏和资源释放。标准模式跟随 WinUI 合成帧，预算上限约 60 次/秒，合成回调停顿时由低频计时器补绘。轻量模式约 16 次/秒。关闭动效后只在画面参数或尺寸变化时重绘。最小化和横幅完全滚出视口时暂停。
- `src/Showcase.cs` 管理演示、展开、穿搭说明和可见性。`src/Soundscape.cs` 使用 Windows WinMM 输出风、鸟和雨声。`src/MainWindow.xaml`、`Dashboard.cs`、`Menus.cs`、`Charts.cs`、`Details.cs` 管理原生控件与预报。
- `src/Core/PlaceIndex.cs` 读取 `src/Assets/Places` 中的区界、目录及 JPEG。`LocationFlyout.cs` 处理单次定位、确认、重试和取消，`Places.cs` 负责地点列表与区县选择。`Core/StagePlan.cs`、`Core/SurfaceData.cs` 与 `Scene/RegisteredScenery.cs` 管理投影和实景分区，`PlaceLighting.cs` 和 `CityLights.cs` 计算光照、窗灯和水面倒影。查看 [3.2 生成记录](Art/3.2/generation.json) 或 [3.1 旧版提示词](Art/区县风景提示词.md)。
- `src/Assets/Scenes` 含十张原始全景图，`src/Assets/Life` 含两个透明岸景。`Art` 含旅行者和植被设计参考。完整生成记录见 [背景提示词](背景生成提示词.md) 和 [新增美术提示词](Art/追加美术提示词.md)。内置生成工具未返回可核验的具体模型版本号。

## 在 Windows x64 上构建

使用 .NET 10 SDK、PowerShell 和官方 NuGet 源。验证环境使用 SDK 10.0.405、Microsoft.WindowsAppSDK 1.8.260921001、Microsoft.Graphics.Win2D 1.4.0。下列命令从源码包根目录执行。普通版与验证版应分目录发布。

```powershell
dotnet build .\src\Oblivious.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -t:Rebuild -warnaserror --source https://api.nuget.org/v3/index.json
dotnet publish .\src\Oblivious.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o .\publish --no-restore -warnaserror
Copy-Item -LiteralPath .\Notices -Destination .\publish -Recurse
Copy-Item -LiteralPath .\使用说明.txt -Destination .\publish
.\publish\Oblivious.exe
```

为发布选择新的空目录。先使用相同的无符号参数重新生成，可避免增量构建复用含本机 PDB 路径的程序集。保留项目中的 `PublishWinUIResources` 目标。它负责将 App.xbf、MainWindow.xbf、MonthlyView.xbf、TrendView.xbf、AtlasView.xbf 和 Oblivious.pri 复制到发布目录。运行时及资源需和可执行文件一起分发。

## 开发验证

```powershell
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --34
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --hourly
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --stages
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --motion
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --places
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --reverse-simulation
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --location-timing
dotnet run --project .\CoreTests\CoreTests.csproj -c Release
$localCheck = Start-Process -FilePath .\publish\Oblivious.exe -ArgumentList '--self-test-offline' -WindowStyle Hidden -Wait -PassThru
$localCheck.ExitCode
$check = Start-Process -FilePath .\publish\Oblivious.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$check.ExitCode
```

`--self-test-offline` 在独立目录检查内置场景、武汉样板天气、缺省状态、地理数据、常年资料、历史事件和编译页面，写出 `self-test-offline.json`。`--self-test` 会访问公开天气接口，逐区渲染十个目标，检查详情卡、空气质量、月历、摘要及同窗地图。发布版自检在工作目录内创建独立的 `ObliviousCheck-*` 文件夹，在不激活窗口的情况下查询武汉、遍历逐时指标和视图、核对地区目录和图片、模拟三处武汉坐标、载入区县风景及十种天气、检查五套衣物、风中扶帽、收伞换帽、跳至次日早晨及返回，然后退出。退出码 0 且存在 `self-test.json` 表示通过。自检不接触日常用户配置。系统禁用动画时跳过动态扶帽判断。

可将下方命令中的测试名称换成表中任一组，普通版与验证版使用不同输出目录。

```powershell
dotnet publish .\src\Oblivious.csproj -c Release -r win-x64 --self-contained true -p:VerifyApp=true -o .\qa --source https://api.nuget.org/v3/index.json
$env:QING_TEST = Join-Path $PWD ("check-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $env:QING_TEST | Out-Null
$env:OB_SUITES = "all"
$run = Start-Process -FilePath .\qa\Oblivious.exe -WindowStyle Hidden -Wait -PassThru
$run.ExitCode
Get-Content (Join-Path $env:QING_TEST "check.log") -Tail 6
$env:OB_SUITES = $null
$env:QING_TEST = $null
```

验证专用代码由 `-p:VerifyApp=true` 启用。仅在验证版中，启动时读取进程变量 `QING_TEST` 指定的独立空目录，渲染非激活窗口，运行检查并退出。查看该目录 `check.log` 最后一行的 PASS 和详细记录。每次选择一个测试变量，使用新的目录，普通版不会读取这些测试变量。

### 发布前 WinUI 回归

在 Windows 11 上用 PowerShell 7.2 或更高版本运行。先按上文单独发布带 `VerifyApp=true` 的验证版。脚本为每一项检查创建独立目录，输出 `results.csv`、各项的 `check.log` 和原生截图。不要将个人配置目录用作样本。

```powershell
.\Tools\VerifyWinUI.ps1 -Verifier .\qa\Oblivious.exe
```

默认先联网跑一轮 `integrated`，再用本轮的武汉缓存检查启动、断网恢复、焦点、标题栏、控件、绘图、缩放和大字布局。已有一份通过的集成验证结果时，可传入 `-Seed 路径` 指向含 `check.log` 与 `Cache` 的该次测试目录。需要将报告另存到指定位置时，用 `-Directory 路径` 指定一个尚未创建的目录。缓存有时间和资料覆盖范围限制。测试结果与限制见[预发布说明](docs/Release-3.4-R2.md)。

加上 `-ReplayWorkflows` 可在验证版中用同一次集成测试保存的武汉、上海响应，额外重跑普通入口、`--hourly` 入口与小时刷新边界。加上 `-Seed` 可跳过首次联网。回放过程只读取测试样本，时间与数据完整度仍以样本为准。实时服务可用性需用正式版单独检查。参见[定位界面示例](docs/Release-3.4-R2.md#当前位置)。

第二轮专项需一份通过的集成测试和单独的武汉、洪山区、武昌区、黄陂区公共预报响应。传入 `-Seed` 与 `-LocationResponses` 可离线串行验证，缺少样本会在启动前停止。定位回放只使用合成输入。另见[构建与复测](docs/Release-3.4-R2.md#构建与复测)。

| 验证进程变量 | 检查内容 |
| --- | --- |
| `OB_SUITES=focus-path` | 冷启动、程序设焦和侧栏的建议框打开计数。可加命令行 `--hourly`。离线测试需隔离的 Cache 副本与 `OB_OFFLINE=1` |
| `OB_SUITES=sidebar` | 侧栏断点、悬停与键盘、连续 20 轮切换、四类晚到搜索结果 |
| `OB_SUITES=extras` | 详情卡、四档列数、跳转与独立 AQI 故障 |
| `OB_SUITES=history` | 日历、概况、预报边界和返回原焦点 |
| `OB_SUITES=trends` | 四类趋势、累计值、闰月及两表选择 |
| `OB_SUITES=maps` | 地图视口、图层、缓存、跨城及离屏停播 |
| `OB_SUITES=special` | 访问第三方专业图层接口，依赖当时服务覆盖 |
| `OB_SUITES=mapstress` | 在完整地图中播放 30 分钟，记录绘制时耗、私有内存和请求次数 |
| `OB_SUITES=integrated` | 默认入口与加 `--hourly` 各跑一次，检查十区导航、切城和状态恢复 |
| 不另设变量 | 十种场景、换城、浅深色、单位和窗口布局 |
| `OB_SUITES=hourly` | 在线预报、晴天及雨雪重放、九项指标、列表、DIP 布局、短时降水、日期和离线数据 |
| `OB_SUITES=edge33` | 实际命中区、自动化名称、刷新、时段切换、浮层边缘、雨雪动效暂停与城市切换 |
| `OB_SUITES=size33` | 只检查常用参考宽度及几何尺寸 |
| `QING_INSPECT=all` | 实际控件调用、缓存、断网、动画暂停、恢复和 WinMM 静音缓冲区 |
| `QING_PRESENT=1` | 偏好持久化、快速切换城市、长城市名、缺测数值及 20 档宽度 |
| `QING_LAYOUT=1` | 五种温度、雨具、展开及窄窗口 |
| `OB_SUITES=all` | 穿戴阈值及文字、转场故障注入、缩放目标、键盘、焦点、窄窗和对比度分支 |
| `OB_SUITES=locate` | 在 `OB_REPLAY=1` 下验证区县、跨市、城市确认、取消、超时和天气限流。验证版不请求系统定位 |
| `locate-layout`、`locate-speed`、`locate-close` | 用同一批 QA 样本测定位菜单断点、大字、耗时和关闭取消 |
| `panels`、`graphics` | 原生菜单失活与键盘焦点、独立软件绘图设备与共享设备切换、最小化和视口恢复 |
| `OB_SUITES=cities` | 每座热门城市选择一个区县，通过搜索加载实况、逐小时和七日预报，核对地标 |
| `OB_SUITES=names` | 自治县全名、窄窗口简称与跨城市收藏列表 |
| `OB_SUITES=places` | 三个武汉样板区的实际天气请求、收藏、回退、缓存与场景切换 |
| `OB_SUITES=gallery` | 依次打开 196 个地点，核对标题、图片加载和旧背景释放 |
| `OB_SUITES=matrix` | 逐一渲染 196 个地点的十种天气，抽取像素检查昼夜与天气差异 |
| `OB_SUITES=type` | 在主读数上实际放大字形并核对人物、工具栏和文字边界，不修改系统设置 |
| `OB_SUITES=proof` | 196 × 10 × 3 三种布局。另设 `OB_PIXEL32=1` 记录各层像素和分区，同时设 `OB_RECORD_PLATE=1` 保存中性底图 |
| `OB_SUITES=camera32` | 窗口宽度、Win2D 表面缩放、夜间光影档、朝霞、夜雨、夜雪与全阴夜 |
| `OB_SUITES=quality32` | 全部天气、动效和光影的 17,640 种组合 |
| `OB_SUITES=motion32` | 收展关键帧、中断、延迟解码、关闭动画后恢复 |
| `OB_SUITES=switch32` | 跨区、昼转夜与夜转昼各五个过渡阶段 |
| `OB_SUITES=lights32` | 各灯光路径单独点亮、全关与全开，检查灯芯和反射 |
| `OB_SUITES=dawn32` | 预设同一日期的十个当地时刻 |
| `OB_SUITES=reel32` | 每景 12 秒 WinUI 实机无声片段，1180 × 786，24 fps |
| `OB_SUITES=bench32`、`stress32` | 武汉九组场景重复两轮，或四轮全库切换 |
| `OB_SUITES=faults32` | 在[专用故障副本](Tools/Review32/New-FaultCopy.ps1)中模拟缺图、损坏或配置失配 |
| `OB_PORTRAIT=1` | 固定时间采样，输出扶帽、收伞、拂雪、换装、雾天和晴夜动作分解图 |
| `QING_CLIP=inspection` | 十种天气各 60 秒。逐秒记录像素摘要、关节位置和状态，输出无声 MP4 与静态场景对照 |
| `QING_CLIP=show` | 从界面进入演示，输出完整的 24 fps MP4，立体声由应用合成器按脚本预混 |
| `QING_PROFILE=full` | 约 30 分钟连续绘制，记录更新间隔、CPU、进程最忙 GPU 引擎、帧数和内存 |
| `QING_CLIP=tour` 或 `steady` | 录制 WinUI 横幅原始 BGRA 帧与原生合成器的 PCM，分别约 4.7 GB 和 3.4 GB |

3.2 新增的场景检查可设 `OB_CHECK_CODES=420111,420106,420116` 先运行三个武汉样板，基础合成和画质组合还可用 `OB_CHECK_WEATHER` 指定天气键。重测全量前清空这两个可选变量。[验收工具与步骤](Tools/Review32/README.md) 列出采样条件、输入文件与检查范围。

`inspection` 和 `show` 通过 `ProbeLong.cs` 边采集边编码，运行目录须可写。`Tools/Encoder` 供离线复核和旧式原始帧导出使用。读取视频可运行 `clip.exe --probe 路径 时间秒数 输出图.png`。编码使用 Windows Media Foundation 生成 MP4。命令参数为 BGRA 文件、全新输出路径、宽度、高度、帧率 24、双声道 PCM 文件。宽高以 `check.log` 为准。`Tools/FrameCheck` 针对 `steady` 模式下 1132×480、24 fps 的晴天录制，按原始帧检查不同区域随时间的变化。

## 切回旧版

退出 3.4，重新打开单独保留的旧版目录中的 `Oblivious.exe`。如需保留切换版本之前的偏好，请在应用完全退出后另存整个本地数据目录。两版的文件夹应分开保留。

## 数据、网络与声明

默认每 15 分钟刷新。天气和日出日落采用所选城市当地时间。断网时优先显示可用缓存并标明其时间。城市、收藏、偏好和缓存保存在 `%LOCALAPPDATA%\QingLanWeather2`，沿用改名前 2.0 的数据目录，不改变 1.0 数据。2.0、3.0、3.1、3.2、3.3 与 3.4 共用此目录，建议一次只运行一个版本。应用不读取麦克风。

新增资料缓存保存在 `Cache\Weather34`。地图请求还会使用所选城市附近的代表点、格点或地图上临时选择的点，闪电请求使用区域框。地图播放复用已取得的帧。可用 `CoreTests` 的 `--maps34`、`--special34` 分别检查区域及专业数据服务，二者均需联网，数据随时刻变化。

按下定位按钮后调用 [Windows 定位服务](https://learn.microsoft.com/en-us/windows/apps/develop/maps-and-location/get-location)。请求的目标精度为 100 米，实际精度取决于系统和设备。应用在本机用区界和误差半径判断候选，不在设置或缓存中保存设备定位点。区县预报会向天气接口发送所选区县的公开代表坐标。城市预报发送所选城市的坐标。内置地名在本机检索，使用在线检索时会向地名服务发送搜索词。

预报来自 [Open-Meteo](https://open-meteo.com/en/docs)，地名由 [Open-Meteo Geocoding](https://open-meteo.com/en/docs/geocoding-api) 和 [GeoNames](https://www.geonames.org/) 提供。数据按 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 标明来源。应用翻译天气码，换算时间和单位，绘制图表并估算露点。当前天气为模型估计。此版本接入 [免费非商业接口](https://open-meteo.com/en/terms)。

开发参考 [WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/)、[自定义标题栏](https://learn.microsoft.com/windows/apps/develop/title-bar)、[Win2D](https://learn.microsoft.com/windows/apps/develop/win2d/quick-start) 与 [CanvasComposition](https://microsoft.github.io/Win2D/WinUI3/html/T_Microsoft_Graphics_Canvas_UI_Composition_CanvasComposition.htm)。依赖说明见 `Notices` 内的运行时声明、[Win2D 包元数据](https://www.nuget.org/packages/Microsoft.Graphics.Win2D/1.4.0) 及其[源码仓库许可](https://github.com/microsoft/Win2D/blob/winappsdk/main/LICENSE.txt)。
