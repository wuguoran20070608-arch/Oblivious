# Oblivious 3.2 验收工具

3.4 R2 增加验证进程变量 `OB_SUMMARY32=1`，仅用于 `quality32`、`lights32`、`dawn32`。每帧仍实际渲染、取像素、检查曝光、计算校验值并执行原有断言。保留 CSV 和诊断遮罩，省略逐帧 JPEG。需要检查画面时去掉该变量，并用 `OB_CHECK_CODES=420111,420106,420116` 等明确指定地点。全量执行前先用三地样板核对。

从项目根目录按 [README](../../README.md) 构建验证版。验证程序使用 QING_TEST 指向新的独立目录，按 OB_SUITES 选择检查。正常发行版不含这些验证入口。测试数据仅在本机生成。

```powershell
dotnet build Tools/Review32/Review.csproj -c Release
$review = 'Tools/Review32/bin/Release/net10.0-windows10.0.22621.0/Review.dll'
dotnet $review --landings work/landing.csv
dotnet $review --fringe work/atlas work/edgeAll.csv
dotnet $review --films work/films work/filmCheck.csv
```

输出目标需为新文件。先用 proof 和 OB_PIXEL32=1、OB_RECORD_PLATE=1 采集 atlas。films 来自 reel32。--compare 比较两次完整采样目录并输出 CSV。--tour 核对武汉合片。Join-Wuhan.mjs 只适用本录制器的单轨 AVC。New-FaultCopy.ps1 创建故障验证专用副本。New-Baseline31.ps1 从对应 3.1 源码压缩包新建验证项目，加入 before 和 bench32。

交付制档脚本使用 Node.js。OB_REVIEW_ROOT 选择采集根目录。build-viewer.mjs --check 检查完整的 atlas、baseline01、finalLights、finalSun、finalFades、variants、expand、views、films 和汇总 CSV。去掉 --check 在新的输出目录生成验收页。write-records.mjs 编排逐图记录。retain-evidence.mjs 与 ArchiveArt.mjs 还依赖制作时保留的中间稿和本地采集目录。源码包可独立构建程序，制档脚本需另有这些历史输入。参见[制图档案](../../Art/3.2/README.md)和[运行图目录](../../docs/区县与风景.md)。
