# Changelog

## Unreleased — macOS support / macOS 支持

- New native macOS edition built from the same sources with ./build.sh: one self-contained file, no runtime to install. Windows keeps build.ps1 and its behaviour.
- Applications are found through Launch Services and checked by Apple code signature. The MCP listener must belong to a running, signature-verified Affinity process of the current user, and is checked again around every request.
- macOS path rules: symbolic links, network volumes and resource-fork names are refused; /tmp, /var and /etc resolve to /private. Host paths match across composed and decomposed Unicode names.
- Output is published with an atomic no-overwrite rename. The document lock covers all terminal windows of the user. Finder's .DS_Store and ._ files no longer count as unexpected batch results.
- A host that stalls in the middle of a reply is now cut off at the session time budget on macOS too.
- All five suites also run on macOS, plus a new macOS suite. All fixed operations were accepted once on a live macOS Affinity 3.3.4 with a disposable synthetic document.
- Text replacement now works on the real host: the closing paragraph mark is accepted in the story range, and one style split by writing system is accepted after an edit. This shared fix has not been run on Windows.
- Affinity's own lock file beside a saved copy no longer makes save-copy fail on macOS.

## v1.1.0 — Render output / 渲染输出

- New doc render: Affinity renders one spread and the CLI writes the JPEG into a new folder, by default in the Windows Pictures folder. Needs an approved plan, but no Affinity file permission.
- A file access refusal by Affinity is now reported as native_permission_denied with the Desktop requirement, not as a generic SDK exception.
- First document operations accepted on a real host with a disposable synthetic document: reads, one layer rename, one Undo step and one render. Save-copy, reopening, PNG export and text replacement are still unverified.
- 237/237 independent regression checks passed, zero skipped (58 core, 38 MCP, 39 selection, 76 workflow, 26 V2).

## v1.0.0 — Windows performance update / Windows 性能改进

- Faster local MCP requests: fixed POSTs no longer wait for an interim 100 Continue; the fixture now rejects an Expect header.
- Faster file digests through the Windows CNG SHA-256 implementation; unchanged SHA-256 and approval hash semantics, tested at empty and buffer-boundary sizes.
- The installed-package lookup is reused within one process. Listener, PID, package identity and user token checks still run every time.
- The stable release name/version is 1.0.0; native fixed SDK and V2 host workflows remain experimental or manual as before. Prior live MCP handshake and catalog evidence is not native document/render acceptance.
- 207/207 independent regression checks passed, zero skipped (58 core, 38 MCP, 39 selection, 46 workflow, 26 V2). No host launched during release validation.
- Independent source, reproducible synthetic tests and public verification only; private development records excluded.

## v0.1.0 — First public release / 首次公开发布

Independent Windows CLI for unified Affinity by Canva, with selected Affinity 2 companion workflows.

- Windows MSIX discovery for unified, Photo 2, Designer 2 and Publisher 2; JSON, help/describe/capabilities, explicit plan/apply approval.
- SVG preflight and palette generation, fixed SDK script source.
- Real local unified MCP handshake and 11-tool catalog; owner-bound loopback, strict schema gates and duplicate SSE media header repair.
- Experimental fixed native SDK document/selection/layer inspections, alignment, rename/visibility, solid fill, restricted text, save-copy and bounded PNG export. Native document-action and rendered-pixel acceptance remain pending.
- Preview/approved normal Windows launch/open; unified launch and disposable SVG observed, not universal verified load.
- V2 interchange preflight and Photo 2 manual batch plan/check, not V2 native rendering.
- Final candidate: 200/200 independent regression checks, zero skipped (51 core, 38 MCP, 39 selection, 46 workflow, 26 V2).
- Source separated from local development and personal data. No official SDK archive, personal assets, credentials, generated binaries or logs are tracked.

新版统一 Affinity 优先、Affinity 2 向下兼容。已验证真实 MCP 协议与目录（11 工具），固定 SDK 读改存导出仍为合成测试、需要真正宿主验收。无已验证的全原生 headless 渲染。Windows 在根目录构建 affinity.exe，Node 仅用于测试。

Independent, unofficial project; no additional license grant has been made.
