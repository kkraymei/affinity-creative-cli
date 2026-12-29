# Affinity Creative CLI

**在 Windows 或 macOS 上预检 SVG、生成色板，或从命令行检查 Affinity 文档和图层。** 需要改名或渲染预览时，先核对目标与计划，再批准执行。

Generate SVG palettes without opening Affinity. Connect to the unified app on Windows or macOS to inspect layers, preview a rename or render one spread to JPEG using the experimental SDK.

[Windows v1.0.0 EXE](https://github.com/kkraymei/affinity-creative-cli/releases/tag/v1.0.0) · [v1.1.0 源码 / Source](https://github.com/kkraymei/affinity-creative-cli/archive/refs/tags/v1.1.0.zip) · [English](README.en.md) · [技术验证](VERIFICATION.md) · [隐私边界](PROJECT-LAYOUT.md) · [版本说明](CHANGELOG.md)

**关联项目 / Related CLIs** · [Adobe Creative CLI](https://github.com/kkraymei/adobe-creative-cli) · [DJI Studio CLI](https://github.com/kkraymei/dji-studio-cli) · [Sony Imaging Edge CLI](https://github.com/kkraymei/sony-imaging-edge-cli)

![用三个十六进制色值生成 SVG 色板的示例。Sample palette for the command below.](docs/overview.svg)

## 配套工作流 / Companion workflows

| 项目 / CLI | 文件与操作 / Workflow |
| --- | --- |
| [Sony Imaging Edge CLI](https://github.com/kkraymei/sony-imaging-edge-cli) | 用 Sony Edit 将 ARW 显影为 TIFF 或 JPEG，再用 `affinity.exe open` 预览打开计划。 / Develop an ARW in Sony Edit, then preview opening the TIFF or JPEG in Affinity. |
| [Adobe Creative CLI](https://github.com/kkraymei/adobe-creative-cli) | 在 Windows 运行 `adobe affinity doctor` 检查配置，再从 Adobe Flow 调用 Affinity。 / Check the Windows setup with `adobe affinity doctor` before using Affinity in Adobe Flow. |
| [DJI Studio CLI](https://github.com/kkraymei/dji-studio-cli) | 用 DJI Studio CLI 导出粗剪时间线，在 Affinity 中制作片头并导出 PNG，将两者分别导入 Premiere。 / Export a title card from Affinity as a PNG. Import it into Premiere alongside the rough-cut XML from DJI Studio CLI. |

## 选择入口

| 你的任务 | 建议入口 | 条件 |
| --- | --- | --- |
| 生成上图的三色色板 | [构建并预览色板](#构建帮助与无宿主操作) | 不需要安装 Affinity |
| 检查当前文档、选择或图层 | [本地 MCP 与固定 SDK](#新版本地-mcp-与固定-sdk) | 新版 Affinity by Canva 需运行并启用本地连接 |
| 预览一个画布，包括未保存的修改 | [渲染 JPEG](#渲染图片) | 使用 v1.1.0 源码构建，需要新版宿主 |
| 整理 Photo 2 批处理清单、检查交换文件 | [Affinity 2 配套流程](#affinity-2-配套流程) | 原生批处理由用户在 Photo 2 内执行 |

**版本选择** · Releases 的现成 `affinity.exe` 为 v1.0.0。`doc render` 从 v1.1.0 开始提供，请下载对应源码并运行 `.\build.ps1`。macOS 版在 v1.1.0 之后加入，目前需从 `main` 分支源码运行 `./build.sh` 构建。本项目是独立工具，与 Canva、Serif 及 Affinity 官方无关联。

> **macOS 用户请看 [macOS 版](#macos-版)。** 其余章节以 Windows 为例；命令、审批流程和 JSON 结果相同，把 `.\affinity.exe` 换成 `./affinity` 即可。

## 当前状态与功能边界

**v1.1.0** 新增 doc render（把一个画布渲染成 JPEG），并在 Affinity 拒绝访问文件时给出明确错误；不改变审批哈希或宿主权限边界。已实机核验新版 Windows Affinity 可响应正常启动，合成 SVG 已在宿主中显示；官方本地 MCP 完成协议协商（2025-11-25）与 11 项工具目录读取，并核验固定 SDK 两个参数结构。在真实宿主的一次性合成文档上，已验收读取文档与图层、一次批准的图层改名、一步撤销，以及一次 doc render（抽样像素正确，文档未改动）。**另存、重新打开、原生 PNG 导出、文字替换和其他编辑尚未完成真实宿主验收。** 下列固定 SDK 操作是官方 SDK 签名与独立合成测试验证的实验性功能。Affinity 2 原生 SDK、静默渲染尚未验证。

| 功能 | 新版统一 Affinity | Affinity 2 |
|---|---|---|
| doctor / capabilities / describe / help | 本机当前用户 MSIX 注册及命令证据 | Photo、Designer、Publisher 分别识别 |
| inspect / palette | 安全 SVG 元数据预检、标准 SVG 色板生成，无宿主 | 同左，不是原厂渲染 |
| launch / open | 显式批准 Windows 正常启动/打开，提交不等于完成 | 注册/计划；实机 V2 打开尚待验收 |
| script --recipe audit / align-x | 生成受审固定 SDK JS，用户在宿主运行 | 不支持新版 SDK |
| mcp-status / mcp-tools / sdk-reference | 本机监听与目录；真实连接/目录已验证 | 不支持 |
| doc inspect / selection inspect / selection align-x | 实验性固定 SDK，宿主运行、明确目标和审批 | 不支持 |
| layers inspect / layer rename / layer visibility / shape fill / text replace | 实验性图层、形状、严格限定的简单文字操作 | 不支持 |
| doc save-copy / doc export-png | 实验性另存和单画布输出；需宿主及正常文件权限 | 不支持 |
| doc render | 实验性渲染一个画布为 JPEG；需宿主，由 CLI 写文件，不需要 Affinity 的文件权限 | 不支持 |
| v2 batch-plan / batch-check / interchange-check | 不适用 | Photo 2 官方手工批处理配套与三产品文件预检 |

软件版本号是兼容性参考，不是全局硬性门槛；运行时核验实际产品与接口，不支持的命令单独报错。Windows 仅覆盖当前用户的 MSIX 安装，未验证 MSI/EXE 安装或 iPad；macOS 的验证范围见下文。不存在已验证的完全无宿主原生渲染后端。

## macOS 版

需要 .NET SDK 8 或更高版本（仅构建时需要，例如 `brew install dotnet`），支持 Apple 芯片和 Intel。生成的 `affinity` 是单个文件，运行时不依赖 .NET。

~~~bash
./build.sh
mkdir -p .local/output
./affinity doctor
./affinity palette --colors '264653,2A9D8F,E9C46A' --workspace .local/output --out sheet.svg
# 核对 planHash 后，重复同一命令并加上 --apply --approve HASH_PREFIX
~~~

连接 Affinity：在 Affinity 的“设置 → 模型上下文协议”中启用服务，然后**重启 Affinity**（只在启动时开始监听），再执行：

~~~bash
./affinity mcp-status
./affinity mcp-tools --connect
./affinity layers inspect --document "$HOME/Desktop/disposable.af" --connect
~~~

与 Windows 的区别：

| 项目 | macOS 的做法 |
|---|---|
| 识别应用 | 通过 Launch Services 查找，并校验 Bundle ID 与 Apple 代码签名；统一版还校验 Canva 的开发者团队 |
| 连接 MCP | 监听进程必须属于当前用户，且运行中的代码签名确为 Affinity。其他用户的监听显示为 not_listening |
| open / launch | 只有 Launch Services 一种方式（file-contract）；launch-argument 会被拒绝 |
| 路径 | 拒绝符号链接、网络卷、反斜杠和资源分支；/tmp、/var、/etc 自动解析到 /private |
| doc render 默认位置 | “图片”文件夹 |
| 另存与 PNG 导出 | 与 Windows 相同，需要“访问桌面上的文件”，--workspace 应选桌面上的文件夹 |

**验证范围：** 应用识别、签名校验、监听归属、路径、文件锁和发布均在真实 macOS 接口上测试。在真实的 Affinity 3.3.4 上，用一次性合成文档各验收过一次：启动、打开 SVG 和 .af、工具目录、读取文档/图层/选区、对齐、改名、显示/隐藏、填色、文字替换、单步撤销、渲染、另存、重新打开和 PNG 导出（抽样像素正确，原文件未变）。这不等于对复杂文档的保证，首次使用请用可丢弃的文档。

**尚未验证：** 没有桌面文件权限时的报错、macOS 版 Affinity 2，以及 Intel 真机。text replace 可以写入中英混排，但已经混排的文字不能再次替换（Affinity 会把它拆成多段，CLI 会拒绝）。

测试需要 PowerShell 7 和 Node.js：

~~~bash
for t in test mcp-test native-test workflow-test v2-test mac-test; do pwsh -NoProfile -File tests/$t.ps1; done
~~~

## 构建、帮助与无宿主操作

Windows PowerShell，系统内置 .NET Framework C# 编译器；运行无需第三方运行时。Node.js 仅用于独立测试。克隆源码后进入项目根目录：

~~~powershell
.\build.ps1
New-Item -ItemType Directory -Force .\.local\output | Out-Null
.\affinity.exe help
.\affinity.exe doctor
.\affinity.exe capabilities --product unified
.\affinity.exe describe doc save-copy
.\affinity.exe palette --colors '264653,2A9D8F,E9C46A' --workspace .\.local\output --out sheet.svg
~~~

生成文件的操作默认预览，核对目标、操作和返回的 planHash 后再重复同一命令，加上 --apply --approve HASH_PREFIX（至少 12 位实际哈希）。新建输出，不覆盖、拒绝不安全路径。哈希不是身份认证或授权凭据。示例：

~~~powershell
.\affinity.exe palette --colors '264653,2A9D8F,E9C46A' --workspace .\.local\output --out sheet.svg --apply --approve HASH_PREFIX
.\affinity.exe inspect --file .\.local\output\sheet.svg
.\affinity.exe script --recipe audit --workspace .\.local\output --out audit.js
.\affinity.exe script --recipe align-x --workspace .\.local\output --out align.js
~~~

SVG 是标准可编辑格式，不是 Affinity 原厂色板/渲染。预检不执行 XML 脚本或加载外部资源。生成 JS 需在正常启用相应脚本功能的新版宿主 Script Editor 中审核后使用，切勿双击执行。

~~~powershell
.\affinity.exe open --product unified --file .\.local\output\sheet.svg
# 核对计划后再使用 --desktop --apply --approve HASH_PREFIX
~~~

launch / open 默认预览；只有显式 --desktop 和该计划批准才提交正常 Windows 应用调用。支持 photo2、designer2、publisher2。--method launch-argument|file-contract 可选；默认根据公开注册清单在预览前选择，修改方式需新批准。有提交不代表已打开/渲染，不自动回退或重试。

## 新版本地 MCP 与固定 SDK

先由用户在 Affinity “编辑 → 设置 → 模型上下文协议” 正常启用主开关；保持不必要的网络、AI、脚本库、提示记录及共享权限关闭。CLI 不更改权限、登录或设置，无需另外安装 Claude。宿主须运行；MCP 并不意味着完全 headless。允许默认 IPv6/IPv4 6767 的明确数字回环地址 /sse，端点须由 Windows 验证为当前用户统一 Affinity MSIX 进程；不扫描端口、不连接远端、不跟随重定向、不绕过授权。

~~~powershell
.\affinity.exe mcp-status
.\affinity.exe mcp-tools
.\affinity.exe sdk-reference
.\affinity.exe mcp-tools --connect
.\affinity.exe mcp-tools --connect --schema execute_script
~~~

无 --connect 不发 HTTP。目录命令仅 initialize / notifications/initialized / tools/list；参数结构是元数据，不是执行授权。--headless 禁止宿主连接。首次试用固定 SDK 命令请仅使用可丢弃合成文档；通过正常 UI 另存为本机 .af 并切至该文档：

~~~powershell
$doc = (Resolve-Path .\.local\output\disposable.af).Path
.\affinity.exe doc inspect --document $doc --connect
.\affinity.exe selection inspect --document $doc --connect
.\affinity.exe selection align-x --document $doc --connect
.\affinity.exe layers inspect --document $doc --connect
.\affinity.exe layer rename --document $doc --node 0/0 --name "Title" --connect
.\affinity.exe layer visibility --document $doc --node 0/0 --visible false --connect
.\affinity.exe shape fill --document $doc --node 0/0 --color 3366CC --connect
.\affinity.exe text replace --document $doc --node 0/1 --text "New title" --connect
~~~

须使用实际 layers inspect 的节点路径，不猜测。所有修改单独预览、批准，要求显式当前已保存本地 .af、无歧义目标、干净可写文档、未锁定可编辑节点；对齐仅针对 2–32 个同级独立形状，仅改变 X 中心。形状仅已存在实色填充；文字限单行、单一 glyph/run 与 paragraph/run、未链接的普通全 story 字符，复杂/富文本拒绝；并不保证视觉或完整格式保留。独立修改只在内存中，不自动保存。明确 --include-unsaved 才将全部当前未保存工作另存到全新路径。

~~~powershell
$io = (Resolve-Path .\.local\output).Path
.\affinity.exe doc save-copy --document $doc --workspace $io --out 'save-01/copy.af' --include-unsaved --connect
# 核对后以该命令自己的 --apply --approve HASH_PREFIX 执行。
$copy = Join-Path $io 'save-01/copy.af'
.\affinity.exe doc export-png --document $copy --workspace $io --out 'export-01/result.png' --connect
# 导出也需单独的计划批准。
~~~

Save As 会改变当前文档路径为新副本，原文件字节保持不变；需要宿主正常文件访问授权，禁止擅自开启。Affinity 的 MCP 设置只提供“访问桌面上的文件”这一项，因此 --workspace 应选桌面上的文件夹；其他位置会报 native_permission_denied。输出只允许全新目录和文件。PNG 限干净保存的单一画布（无画板，最长边 4096，实际可用 PNG preset），校验 CRC、deflate、Adler-32 和扫描线结构，不等同于原生视觉正确或真实渲染已验。若 delivered=true 但结果不确定，检查独立文档后再决定，不自动重放。

## 渲染图片

~~~powershell
.\affinity.exe doc render --document $doc --out 'render-01/result.jpg' --connect
# 核对后以同一命令加 --apply --approve HASH_PREFIX 执行。
~~~

Affinity 用自带的 render_spread 渲染，CLI 检查后写入全新文件夹，因此不需要“访问桌面上的文件”权限。不写 --workspace 时存到 Windows 的“图片”文件夹，写了就以它为准；--spread 选择画布，从 0 开始。可以渲染未保存的修改，不改动文档；渲染期间文档有变化则不写文件。结果是有损 JPEG，尺寸由 Affinity 决定，适合预览和核对，不能代替 doc export-png 的正式导出。

## Affinity 2 配套流程

~~~powershell
.\affinity.exe v2 interchange-check --product designer2 --file design.svg
.\affinity.exe v2 interchange-check --product publisher2 --file image.png
~~~

Photo 2 官方 File → New Batch Job 手工工作流可用 CLI 配套。显式清单（不自动扫描目录）：

~~~json
{"inputs":["photo-a.jpg","photo-b.png"]}
~~~

~~~powershell
.\affinity.exe v2 batch-plan --product photo2 --manifest inputs.json --workspace $io --out-dir batch-01 --plan-out batch-plan.json
# 核对计划，重复加 --apply --approve HASH_PREFIX。
# 用户使用 Photo 2 批处理界面原尺寸导出 PNG，不使用宏。
.\affinity.exe v2 batch-check --product photo2 --plan (Join-Path $io 'batch-plan.json')
~~~

CLI 负责源哈希、路径冲突、输出存在/多余/缺失与 PNG 结构验证，不替代 V2 的原生渲染或操作鼠标。

## 测试与注意事项

~~~powershell
.\tests\test.ps1
.\tests\mcp-test.ps1
.\tests\native-test.ps1
.\tests\workflow-test.ps1
.\tests\v2-test.ps1
.\review-publication.ps1
~~~

本版 237/237 项独立回归通过，0 跳过（核心 58、MCP 38、选择 39、工作流 76、V2 26）。详见 [技术验证](VERIFICATION.md)。所有测试均用独立合成数据，运行时不会启动 Affinity 或操作用户图像；测试 Node 模拟服务器与生产 CLI 严格分离。成功/预览退出码 0，非法/阻断 2，运行故障或不确定交付 1。JSON 结果在 stdout、错误在 stderr。开发与真实验证范围见 VERIFICATION.md。

源代码不含官方 SDK 归档、第三方软件、个人素材或凭据。Affinity / Canva / Serif 为各自权利人的商标；本工具不代表、不隶属、不获得其官方背书。本仓库未添加再分发许可证；公开可见不意味着授予额外使用或分发许可。
