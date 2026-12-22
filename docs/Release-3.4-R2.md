# Oblivious 3.4 R2 预发布版

[Windows x64 运行包](https://github.com/wuguoran20070608-arch/Oblivious/releases/download/v3.4.0-r2/Oblivious-3.4-Windows-x64.zip) · [预发布页与校验值](https://github.com/wuguoran20070608-arch/Oblivious/releases/tag/v3.4.0-r2) · [使用说明](../使用说明.txt) · [数据与许可](../Notices/Weather-3.4.txt)

这是面向 Windows 11 x64 的测试版本。应用中的文件版本为 `3.4.0.0`。运行包包含 .NET、Windows App SDK 和应用资源，无需开发环境。请完整解压到新目录，保留所有子目录，再运行 `Oblivious.exe`。此包尚未进行数字签名。

## 先试这三步

1. 从首页按 **F6** 打开导航，进入“天气详细信息”。选择温度卡可跳到逐时温度曲线，按 **Esc** 回去。启动与导航时搜索建议应保持关闭。
2. 打开“天气地图”，选取地点、切换图层并拖动时间轴。地图上的临时选点不会替换首页城市。不同地区和时刻的数据可用性会有差异。
3. 进入“月度天气”。选择年月后，日历和天气概况同步更新。点“查看该月趋势”继续浏览月度曲线和每日摘要。

| 十二张详情卡 | 天气趋势和每日摘要 |
| --- | --- |
| ![详情卡](3.4-集成验收/十二卡.png) | ![趋势与摘要](3.4-集成验收/每日摘要.png) |

## 当前位置

只有点击“使用当前位置”才会向 Windows 请求一次位置，系统可能要求授权。也可以直接按 **Ctrl+F** 搜索，或从“地点与定位”选择城市和区县。

| 系统返回 | 可以怎么做 |
| --- | --- |
| 可靠来源、精度在 3 公里以内，误差范围避开区界且只有一个匹配 | 自动选中区县 |
| 只能大致判断位置 | 先确认城市，可以看全市、手选区县或取消。精度不足时不自动换城 |
| 涉及多座已收录城市 | 选择城市后再决定看全市还是区县 |
| 超时、被拒绝、位置不可信或超出本地覆盖 | 保留原地点。按提示手选、搜索或重试 |

| 可能在武汉附近 | 跨市候选 | 超时恢复 |
| --- | --- | --- |
| ![确认后再切换地点](WinUI-Audit-R2/images/confirm-city.png) | ![在深圳和广州间选择](WinUI-Audit-R2/images/cross-city.png) | ![保留原地点，允许重新定位](WinUI-Audit-R2/images/timeout.png) |

以上画面来自合成测试。区界匹配覆盖 [12 城、184 个区县](区县与风景.md)。Windows 提供的设备坐标只用于本机匹配，应用不保存该定位点，也没有接入在线逆地理编码。普通天气请求使用所选地点的代表坐标。在线搜索、地图选点、区域图层等功能会分别向资料服务发送搜索词、选点或区域信息。网络服务可以看到请求来源 IP。

## 验证情况

| 项目 | 结果 |
| --- | --- |
| Release 构建 | Windows x64，0 警告、0 错误 |
| 运行包 | 离线检查 223 个视图，196 个场景，绘制错误 0 |
| 联网样本 | 武汉公开测试地点，十个板块、12 张详情卡、240 小时地图、10 个图层和 4 行摘要 |
| 原生界面 | 独立验证版通过 26 组回归，包含导航焦点、定位分支、错误恢复及显示适配 |
| 地理检查 | 独立运行 400,132 次区界查询，断言失败 0。真实设备能否获得位置取决于系统和环境 |
| 地图播放 | 本地样本连续播放 30 分钟，44 项通过。首次切入风速层仍可能出现约 60 毫秒的绘制耗时 |

已修复切换动效后反复创建绘图表面的问题，并改进了图形设备重建、窄窗菜单焦点、定位确认页缩放和天气重试。一次真实 Windows 定位测试超时，尚未完整验证不同设备的授权流程。跨屏 DPI、系统对比度主题、讲述人、中文输入法和无开发环境设备仍需更多实机测试。此前的偶发启动异常在本轮未复现。

## 校验与回退

下载同一预发布页中的 `SHA256SUMS.txt`，用 PowerShell 查看本地压缩包的摘要，核对文件名及完整的 64 位十六进制值。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\Oblivious-3.4-Windows-x64.zip
```

3.0 和 3.4 共用 `%LOCALAPPDATA%\QingLanWeather2`。建议先退出旧版并备份该目录，避免两版同时写入。需要回退时关闭 3.4，打开单独保存的 [3.0 正式版](https://github.com/wuguoran20070608-arch/Oblivious/releases/tag/v3.0.0)。卸载便携版时请保留仍需使用的设置和收藏。

## 构建与复测

请按 [README 中的构建步骤](../README.md#在-windows-x64-上构建)准备 SDK。运行地名、逆地理编码模拟和独立区界复核可使用下面的命令。

```powershell
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --places
dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --reverse-simulation
dotnet run --project .\docs\WinUI-Audit-R2\BoundarySweep\BoundarySweep.csproj -c Release
```

源码包含应用、测试、随包资源与制作工具。预报回放和逐项检查日志不随版本发布。请使用独立的测试目录。常规回归可从联网的 `integrated` 开始。离线定位回放另需武汉、洪山、武昌和黄陂的公开测试响应。请勿把个人设置或设备定位结果作为样本提交。

天气服务使用 [Open-Meteo 非商业接口](https://open-meteo.com/en/terms)。天气地图含 © [OpenStreetMap 贡献者](https://www.openstreetmap.org/copyright) 的派生资料，按 [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/) 提供。武汉地图与区界数据保留在源码和运行包中。专业图层受 [RainViewer](https://www.rainviewer.com/api/weather-maps-api.html)、[MET Norway](https://api.met.no/doc/TermsOfService) 等服务的地区覆盖及使用条件限制。更多信息见 [资料说明](../Notices/Weather-3.4.txt)。
