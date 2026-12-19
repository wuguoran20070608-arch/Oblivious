# Oblivious

**Windows 11 天气应用** · WinUI 3 · Fluent UI · Win2D

[下载 Windows x64 便携版](https://github.com/wuguoran20070608-arch/Oblivious/releases/download/v3.0.0/Oblivious-3.0-Windows-x64.zip) · [查看 3.0 发布说明和校验值](https://github.com/wuguoran20070608-arch/Oblivious/releases/tag/v3.0.0) · [构建源码](#在-windows-x64-上构建)

![晴日里，旅行者迎风扶住帽檐，湖面、花草与枝叶随风变化](docs/wind.png)

选一座城市，查看最多 48 小时的逐小时趋势和未来七天的预报。风向和风速会改变湖面与草木的运动，体感温度决定旅行者的衣物。可以打开场景演示，试着让风从静止升至 34 km/h，再升至 45 km/h，观察旅行者怎样扶住帽檐、收起帽子。

| 常用操作 | 快捷键 |
| --- | --- |
| 搜索城市 | Ctrl+F |
| 查看次日当地 08:00 的风速 | Ctrl+M |
| 回到原来的时段或退出演示 | Esc |
| 刷新实况 | F5 |

<details>
<summary>展开查看实况首页</summary>

![夜间实况、逐小时曲线、七日预报、风速、相对湿度与日出日落](docs/forecast.png)

</details>

窗口、控件与弹出层使用原生 WinUI 3 XAML。景色来自 GPT 图片生成工具，场景由 Win2D 和 Microsoft.UI.Composition 在本地实时绘制。便携版包含运行时，无需开发环境或图片服务密钥。

## 第一次使用

完整解压便携包后双击 `Oblivious.exe`，所有依赖和子目录应一起保留。默认城市是武汉。按 **Ctrl+F** 搜索城市，按 **F5** 刷新，按 **Esc** 退出场景演示。应用未做数字签名。

1. 选 **场景演示 → 晴天 → 展开风景**。将体感设为 30°C，风从 0 调至 34 km/h，再把来向从 90° 调到 270°。看花草、发梢、衣角、湖面和扶帽动作。
2. 将体感调至 −5、5、14、22、30°C，比较同一位旅行者的五套穿搭。点人物或衣服图标查看依据。隐藏后可从设置重新显示。
3. 试试雨天，风速持续达到 30 km/h 后会收起伞，改穿带帽雨衣。雷雨时默认穿雨衣。雪天加保暖层和雪地靴，日照较强的温暖晴天会戴遮阳帽。
4. 可以单独开启环境音。声音由本地合成器生成，默认静音。窗口失去焦点、最小化或横幅滚出视口后静音。Windows 关闭系统动画时保留静态风景。
5. 演示的天气、体感、风速、风向互相配合。选择另一个天气会加载一套演示读数，之后可分别调节。演示期间，横幅下的城市预报仍是真实查询结果。退出演示或换城即恢复实况，不会把演示读数写入缓存。首次离线也能单独进入演示。
6. 逐小时曲线最多覆盖 48 小时，可切换气温、降水概率与风速。左右键逐小时移动，Page Up、Page Down 翻页，Home、End 到首尾，Ctrl+M 查看次日 08:00 的风速，Esc 返回原指标和时段。首个跨日时刻标记日期。七日表的颜色条反映当天最低到最高的温度在这一周中的位置，百分数为全天最高降水概率。悬停或点按某天查看完整日期。

## 五项正式改动

1. `Core/TravelerMotion.cs` 把读数、阵风反应与道具状态分开。帽子和伞的风速边界分别是 39 和 30 km/h。普通越界持续约 0.6 秒才切换，雷雨优先收伞。关闭动画后直接落在最终穿戴状态。
2. `Core/TravelerActing.cs` 负责视线、眨眼、呼吸、重心、肢体跟随与手指定位。肩肘腕共用一套关节解算，肩头积雪在接触后散开，围巾根部固定。渲染路径在 `Scene/TravelerRig.cs`、`Clothing.cs` 和 `Portrait.cs`。
3. `KeyboardNavigation.cs` 和 `Charts.cs` 保留逐小时控件实例与键盘焦点。天气服务从原有七日响应中读取最多 48 小时。缺少第二天完整数据时仍接受至少 24 小时的预报。缺测风速在曲线上断开，跨日按当地日历标注。
4. `WeatherTransition.cs`、`Core/SceneBlend.cs` 与 `ExpandView.cs` 管理异步解码、切换权重、遮罩与可中断的展开。图表详情淡入 83 ms，指标选中线 167 ms，完整展开约 250 ms，天气交叠 333 ms。最小化和风景滚出视口后暂停。验证程序模拟慢解码、坏图与连续请求。
5. 十种天气各有独立的光照、风场与环境表现，五档衣物可以叠加雨具、围巾和雪地靴。隐藏人物、环境音、系统主题及动效设置保持独立。实况按城市时区计算，明早快捷入口按预报基准日的次日定位，离线显示绝对日期。

## 场景与穿搭

| 体感温度 | 旅行者的基础衣物 |
| --- | --- |
| 低于 0°C | 羽绒服、围巾、毛线帽和手套 |
| 0 至不足 10°C | 厚夹克、针织内搭和长裤 |
| 10 至不足 18°C | 防风外套和长裤 |
| 18 至不足 26°C | 轻薄上衣和休闲裤 |
| 26°C 起 | 透气短袖和短裤 |

实况优先按体感选衣，缺测时按气温。实况同一城市在衣物分档边界使用约 1°C 的缓冲，演示采用精确分档。天气附加物会覆盖基础搭配。缺失的风速、风向和降水量保留缺测状态。画面按北向镜头解释气象来向，东风向左、北风由远及近。短时风力起伏是视觉模拟。山湖景色、人物及穿搭是艺术演绎。

- `src/Core` 负责天气、地名、缓存、风向平滑、穿搭和立体声合成。风矢量和绘制时间独立于底图切换。
- `src/Scene` 绘制云雾、水纹、飞鸟、花草、光照、雨雪与旅行者。人物使用关节、骨段和服装路径，脚底与近景岩岸共享投影。人物参考图不会在运行时整张变形播放。
- `src/Atmosphere.cs` 管理 Win2D 设备、绘图表面、动画节奏和资源释放。标准模式跟随 WinUI 合成帧，预算上限约 60 次/秒，合成回调停顿时由低频计时器补绘。轻量模式约 16 次/秒。关闭动效后只在画面参数或尺寸变化时重绘。最小化和横幅完全滚出视口时暂停。
- `src/Showcase.cs` 管理演示、展开、穿搭说明和可见性。`src/Soundscape.cs` 使用 Windows WinMM 输出风、鸟和雨声。`src/MainWindow.xaml`、`Dashboard.cs`、`Menus.cs`、`Charts.cs`、`Details.cs` 管理原生控件与预报。
- `src/Assets/Scenes` 含十张原始全景图，`src/Assets/Life` 含两个透明岸景。`Art` 含旅行者和植被设计参考。完整生成记录见 [背景提示词](背景生成提示词.md) 和 [新增美术提示词](Art/追加美术提示词.md)。内置生成工具未返回可核验的具体模型版本号。

## 在 Windows x64 上构建

使用 .NET 10 SDK、PowerShell 和官方 NuGet 源。验证环境使用 SDK 10.0.405、Microsoft.WindowsAppSDK 1.8.260921001、Microsoft.Graphics.Win2D 1.4.0。下列命令从源码包根目录执行。普通版与验证版应分目录发布。

```powershell
dotnet publish .\src\Oblivious.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o .\publish --source https://api.nuget.org/v3/index.json
Copy-Item -LiteralPath .\Notices -Destination .\publish -Recurse
Copy-Item -LiteralPath .\使用说明.txt -Destination .\publish
.\publish\Oblivious.exe
```

保留项目中的 `PublishWinUIResources` 目标。它负责将 App.xbf、MainWindow.xbf 和 Oblivious.pri 复制到发布目录。运行时及资源需和可执行文件一起分发。

## 开发验证

```powershell
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --motion
dotnet run --project .\CoreTests\CoreTests.csproj -c Release
$check = Start-Process -FilePath .\publish\Oblivious.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$check.ExitCode
```

联网测试访问真实公开天气接口。发布版自检在工作目录内创建独立的 `ObliviousCheck-*` 文件夹，在不激活窗口的情况下查询武汉、载入预报和十张底图、检查五套衣物、风中扶帽、收伞换帽、跳至次日早晨及返回，然后退出。退出码 0 且存在 `self-test.json` 表示通过。自检不接触日常用户配置。系统禁用动画时跳过动态扶帽判断。

可将下方命令中的测试名称换成表中任一组，普通版与验证版使用不同输出目录。

```powershell
dotnet publish .\src\Oblivious.csproj -c Release -r win-x64 --self-contained true -p:VerifyApp=true -o .\qa --source https://api.nuget.org/v3/index.json
$env:QING_TEST = Join-Path $PWD ("check-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $env:QING_TEST | Out-Null
$env:OB_SUITES = "all"
& .\qa\Oblivious.exe | Out-Null
Get-Content (Join-Path $env:QING_TEST "check.log") -Tail 6
$env:OB_SUITES = $null
$env:QING_TEST = $null
```

验证专用代码由 `-p:VerifyApp=true` 启用。仅在验证版中，启动时读取进程变量 `QING_TEST` 指定的独立空目录，渲染非激活窗口，运行检查并退出。查看该目录 `check.log` 最后一行的 PASS 和详细记录。每次选择一个测试变量，使用新的目录，普通版不会读取这些测试变量。

| 验证进程变量 | 检查内容 |
| --- | --- |
| 不另设变量 | 十种场景、换城、浅深色、单位和窗口布局 |
| `QING_INSPECT=all` | 实际控件调用、缓存、断网、动画暂停、恢复和 WinMM 静音缓冲区 |
| `QING_PRESENT=1` | 偏好持久化、快速切换城市、长城市名、缺测数值及 20 档宽度 |
| `QING_LAYOUT=1` | 五种温度、雨具、展开及窄窗口 |
| `OB_SUITES=all` | 穿戴阈值及文字、转场故障注入、缩放目标、键盘、焦点、窄窗和对比度分支 |
| `OB_SUITES=type` | 在主读数上实际放大字形并核对人物、工具栏和文字边界，不修改系统设置 |
| `OB_PORTRAIT=1` | 固定时间采样，输出扶帽、收伞、拂雪、换装、雾天和晴夜动作分解图 |
| `QING_CLIP=inspection` | 十种天气各 60 秒。逐秒记录像素摘要、关节位置和状态，输出无声 MP4 与静态场景对照 |
| `QING_CLIP=show` | 从界面进入演示，输出完整的 24 fps MP4，立体声由应用合成器按脚本预混 |
| `QING_PROFILE=full` | 约 30 分钟连续绘制，记录更新间隔、CPU、进程最忙 GPU 引擎、帧数和内存 |
| `QING_CLIP=tour` 或 `steady` | 录制 WinUI 横幅原始 BGRA 帧与原生合成器的 PCM，分别约 4.7 GB 和 3.4 GB |

`inspection` 和 `show` 通过 `ProbeLong.cs` 边采集边编码，运行目录须可写。`Tools/Encoder` 供离线复核和旧式原始帧导出使用。读取视频可运行 `clip.exe --probe 路径 时间秒数 输出图.png`。编码使用 Windows Media Foundation 生成 MP4。命令参数为 BGRA 文件、全新输出路径、宽度、高度、帧率 24、双声道 PCM 文件。宽高以 `check.log` 为准。`Tools/FrameCheck` 针对 `steady` 模式下 1132×480、24 fps 的晴天录制，按原始帧检查不同区域随时间的变化。

## 数据、网络与声明

默认每 15 分钟刷新。天气和日出日落采用所选城市当地时间。断网时优先显示可用缓存并标明其时间。城市、收藏、偏好和缓存保存在 `%LOCALAPPDATA%\QingLanWeather2`，沿用改名前 2.0 的数据目录，不改变 1.0 数据。应用不读取麦克风或设备定位。在线检索会把搜索词发送到地名接口，预报请求会发送所选城市的经纬度。

预报来自 [Open-Meteo](https://open-meteo.com/en/docs)，地名由 [Open-Meteo Geocoding](https://open-meteo.com/en/docs/geocoding-api) 和 [GeoNames](https://www.geonames.org/) 提供。数据按 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) 标明来源。应用翻译天气码，换算时间和单位，绘制图表并估算露点。当前天气为模型估计。此版本接入 [免费非商业接口](https://open-meteo.com/en/terms)。

开发参考 [WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/)、[自定义标题栏](https://learn.microsoft.com/windows/apps/develop/title-bar)、[Win2D](https://learn.microsoft.com/windows/apps/develop/win2d/quick-start) 与 [CanvasComposition](https://microsoft.github.io/Win2D/WinUI3/html/T_Microsoft_Graphics_Canvas_UI_Composition_CanvasComposition.htm)。依赖说明见 `Notices` 内的运行时声明、[Win2D 包元数据](https://www.nuget.org/packages/Microsoft.Graphics.Win2D/1.4.0) 及其[源码仓库许可](https://github.com/microsoft/Win2D/blob/winappsdk/main/LICENSE.txt)。
