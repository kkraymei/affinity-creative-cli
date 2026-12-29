# Project and data boundaries / 项目与数据边界

The source of Affinity Creative CLI is separated from generated development outputs and private local data. 项目本体、开发环境与个人数据分离。

| Category | Locations | Git |
|---|---|---|
| Source and reproducible build | App.cs, Products.cs, SafeIO.cs, Assets.cs, McpOwner.cs, McpWire.cs, NativeOps.cs, WorkflowOps.cs, Workflow.js, V2Batch.cs, CommandInfo.cs, build.ps1; macOS: build.sh, mac/affinity.csproj, mac/MacPlatform.cs, mac/JsonCompat.cs | Reviewed allowlist |
| Public documentation and maintenance | README.md, README.en.md, VERIFICATION.md, PROJECT-LAYOUT.md, CHANGELOG.md, docs/overview.svg, review-publication.ps1, skills/affinity-creative-cli/SKILL.md | Reviewed allowlist |
| Synthetic fixture generators | The exact listed tests/*.ps1, tests/*.cs and tests/*.js | Reviewed allowlist |
| Build and generated local test files | affinity.exe, affinity, .artifacts/dotnet/, .artifacts/build/, .artifacts/tests/, .artifacts/live-tests/, .artifacts/logs/ | Never track |
| SDK reference cache and local environment | .artifacts/sdk-reference/, .artifacts/cache/, .local/verification.md | Never track; official SDK archive is not redistributed |
| Personal configuration, inputs and outputs | .local/config/, .local/assets/, .local/output/, or a separate local workspace | Never track |
| Credentials | User-managed credential facilities if ever needed; this CLI needs no credentials | Never put secrets in source, logs, fixtures or JSON |

Build with .\build.ps1 on Windows or ./build.sh on macOS, then run the tests in README. Platform-specific code in shared files is marked #if AFFINITY_MAC; shared and macOS sources stay at C# 5 so the Windows compiler keeps accepting them. The executable is generated locally and the previous build is retained in ignored artifacts. The tests create their own fresh scratch directories, and the public fixtures are original synthetic generators, not host documents.

.gitignore is default-deny: newly created source/doc/test files need an exact reviewed exception and any required parent directory exception. Explicit ignores follow the allowlist. Run .\review-publication.ps1 before staging; inspect its exact candidate list and Git index mismatch counts. It is not a content scan, and ignore rules do not remove already tracked files. Manually review staged data, path safety, binaries/embedded resources, all histories and commit author/committer privacy before each release. Never force-add ignored artifacts.

Internal handoff, personal development records and real host evidence stay private. Never publish machine-specific paths, user/device names, native test documents, SDK archive, real screenshots/raw logs or personal configuration. Keep them only in ignored areas. Git records source bytes and paths, not Windows local ACLs; these directories are not encryption/access-control boundaries. Avoid credentials entirely. Do not change system PATH, install software, operate personal projects or publish additional material automatically.

项目新文件需要审阅后加入白名单；本机真实测试证据保留在忽略目录。提交前除了检查忽略规则，还需检查真实 Git index 和内容、历史、身份与发布附件。
