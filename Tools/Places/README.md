# 本机区县索引

随应用分发的 [districts.json](../../src/Assets/Places/districts.json) 和 [places.tsv](../../src/Assets/Places/places.tsv) 足以构建程序。运行和定位都不依赖 Python、在线地图或区界下载。数据来源与格式见 [区界声明](../../Notices/Places-Data.txt)。

## 从原始数据重建

1. 使用 [Geofabrik 的中国分省提取](https://download.geofabrik.de/asia/china.html) 准备 [geofabrik.md5](geofabrik.md5) 列出的 13 个文件。将每个 `省名-latest.osm.pbf` 另存为 `省名.osm.pbf`。尽量使用相同快照，各省互补跨界与飞地关系。随附文件指纹对应 2026-12-19 21:20:56 UTC 的 OSM 快照。网站的 latest 会更新。
2. 在独立的 Python 3.12 环境安装 [requirements.txt](requirements.txt) 中的 osmium 和 shapely。两个脚本仅处理本地文件。数据源相同的重建示例从仓库根目录运行。

   ```powershell
   $env:PYTHONUTF8 = '1'
   $env:OSMIUM_POOL_THREADS = '2'
   python .\Tools\Places\build.py .\work\pbf .\work\areas-new.json
   python .\Tools\Places\validate.py .\work\areas-new.json
   Get-FileHash -Algorithm SHA256 -LiteralPath .\work\areas-new.json, .\src\Assets\Places\districts.json
   ```

3. 构建程序会先在临时目录处理各省关系，用相邻省份补齐缺失线段。沿用旧编号的关系按 ID 校正，同名区县按编号与所在地区分。碰到缺失边、重名冲突、条目数或区名不一致时停止。对照下文和城市主管部门资料检查新增差异。请在新文件中重建并确认结果，保留原件用于比较。

4. 本版重建后的 JSON SHA-256 为 `3FA1E02FB2A1155F587F33B105A7421EF1DA014255E83026AFD5CA1B876E3D2B`。区界简化容差为 0.00009 度，以十万分之一度的整数保存。代表点优先选区内的行政中心，其次是标注点。两者都不可用时在主要多边形内取远离边界的一点。3.1 索引中三类分别有 102、79 和 3 个。代表点不等同于某一气象站。

5. 校验全部区县的坐标、边界、名称与素材可在仓库根目录执行 `dotnet run --project .\CoreTests\CoreTests.csproj -c Release -- --places`。本地检查通过后，可在 WinUI 验证版运行 `OB_SUITES=gallery` 和 `OB_SUITES=matrix` 检查图片及 10 种天气，详见 [开发验证](../../README.md#开发验证)。

## 维护地标

每行用制表符分隔，共八列。

| 字段 | 用途 |
| --- | --- |
| code | 六位标识，决定同目录 JPEG 文件名 |
| city | 匹配 `WeatherService.Popular` 中的中文名 |
| district | 区、县、县级市或自治县，空白表示全市 |
| pinyin | 无声调拼音，市区连写、空格和西安的撇号由检索逻辑处理 |
| landmark | 场景按钮和区县列表中的地标名 |
| horizon | 水面起始位置占图高的百分数，0 表示陆地 |
| focus | 在窄窗口里尽量保留的地标横向中心，单位为图宽的百分数 |
| aliases | 用竖线分隔的简称、旧称或额外搜索词，共用别名触发候选确认 |

每张图保持 3∶1。地标需要给左侧读数、人物和顶部菜单留空间。插画属于独立作品，应用没有将地图图块绘入风景图。若更换城市天际线，检查 `src/CityLights.cs` 中窗灯区域，并在昼夜、展开、收起、窄窗下核对画面。
