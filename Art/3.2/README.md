# Oblivious 3.2 制图档案

196 幅画分 8 批重绘。先从武汉洪山、武昌和黄陂开始，再覆盖其余 193 幅。所有场景都沿用同一幅日间结构底图，通过 WinUI 3 和 Win2D 在运行时处理天气、人物、灯光与倒影。

## 找到一幅画

以洪山区为例，先在 `evidence.json` 找到代码 `420111`，查看机位、可见结构和资料来源。再查 `generation.json` 的 `scenes`，按 `selected` 找到 `originals` 中同名记录，核对提示词、输入次序、尺寸和 SHA-256。本仓库包含运行用 JPEG 和相关制图记录，可单独构建。PNG 原稿另行保存。

| 文件 | 内容 |
| --- | --- |
| `evidence.json` | 每幅的实景来源、取景、结构核对、光照取舍、资料限制、复查日和素材指纹 |
| `generation.json` | 196 幅选用稿和进入其输入链的 15 幅前稿，共 211 幅。保存生成提示词、引用关系和 SHA-256。未收录其余淘汰稿 |
| `observations.json` | 196 组实际展开横幅的昼夜对照目检笔记 |
| `standby.json` | 无法安放旅行者的 84 个机位及各自原因 |
| 源码中的 `src/Assets/Places` | 地标目录、区界、运行底图、逐图分区与灯光参数 |
| 源码中的 `docs/区县与风景.md` | 按区县查看 196 幅运行插画 |

生成过程使用公开实景图片辅助构图，包内保留原网页链接和原创绘画。网站的实拍原件未随应用和档案分发。`reference` 指向提供该实景的页面。`earlierOriginal` 指向在此基础上继续修订的前稿。早期未逐一记录网页映射的 8 个输入用 `sourceGroup` 对应到同一场景的参考组，不追填推测地址。`addedAtReview` 表示交付时补查，没有用于原始绘制。网页标题、网页出现的日期和摄影日期分别记录。只有明确的拍摄日期才写入 `photoDate`。网站会改版，`reopened` 仅表示本轮交付复核时能否再次访问。

## 从原稿到运行横幅

- PNG 是生成工具返回的绘画。所选原稿转成 JPEG 后按代码载入。程序根据实际画面补上经过核对的题字、结构及局部修正。要看文字、桥轮或灯具的准确落位，请在应用中打开相应地点的横幅。
- `stages.json` 使用原图左上角为原点，坐标按宽、高分别归一为 0–100。每幅 `Stamp` 是随包 JPEG 的 SHA-256 前 16 位。焦点和顶部保护区随构图设定。
- `Contacts` 的四项依次为允许的水平范围起止、鞋底高度坐标和人物参考身高，第一项为主站位。真实身高还受可见高度、宽度与工具栏约束。可站面由 `Floor` 描出，`Barrier` 排除人物后方障碍，`Front` 还会遮挡人像。
- `Sky` 与 `Water` 限定天空和可见水域。几何边界结合底图细化为 720 × 240 分区。`NightSky` 表示市区、近郊或郊野的夜空亮度类别。`Crowns` 是另行校准的树冠投影。未核实的朝向记作 −1，定向长影停用。
- `Lamps` 的首三项为样式、相对画高的千分宽度、强度百分比，余项为控制点。一个路径可描出多个连续灯位或受光面。`Fixtures` 保护灯具边缘，`Posts` 定义可见灯柱，`ReflectionAxes` 修正指定路径的反射起点。灯光路径数和灯泡数量没有一一对应关系。
- 星光、夜间灯色、天气与季节都是插画处理。保留的机位简化和不确定处见 `limits`。来源只支持相应实体和视角的辨认，不承诺现场的实时开灯情况或测绘精度。

## 核对文件

在解压后的绘图原稿目录运行以下 PowerShell。缺文件、同名内容被替换或重复记录都会中止检查。

```powershell
$ErrorActionPreference = 'Stop'
$archive = Get-Content -LiteralPath ./generation.json -Encoding utf8 -Raw | ConvertFrom-Json
if ($archive.scenes.Count -ne 196 -or $archive.originals.Count -ne 211) { throw 'Unexpected count' }
$names = [System.Collections.Generic.HashSet[string]]::new()
foreach ($art in $archive.originals) {
    if ($art.filename -notmatch '^\d{6}[a-z]\d*\.png$' -or !$names.Add($art.filename)) { throw $art.filename }
    if ((Get-FileHash -LiteralPath $art.filename -Algorithm SHA256).Hash -ne $art.sha256) { throw $art.filename }
}
'211 PNG verified'
```
