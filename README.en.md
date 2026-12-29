# Affinity Creative CLI

**Start with a palette or inspect a real document.** Build an SVG color sheet and check SVG metadata without a host. With unified Affinity running on Windows or macOS, inspect the layer tree, review a proposed change and render a JPEG proof of one spread.

[Windows v1.0.0 executable](https://github.com/kkraymei/affinity-creative-cli/releases/tag/v1.0.0) · [v1.1.0 source](https://github.com/kkraymei/affinity-creative-cli/archive/refs/tags/v1.1.0.zip) · [中文说明](README.md) · [Verification](VERIFICATION.md) · [Data boundaries](PROJECT-LAYOUT.md) · [Changelog](CHANGELOG.md)

**Related CLIs** · [Adobe Creative CLI](https://github.com/kkraymei/adobe-creative-cli) · [DJI Studio CLI](https://github.com/kkraymei/dji-studio-cli) · [Sony Imaging Edge CLI](https://github.com/kkraymei/sony-imaging-edge-cli)

![Example SVG palette from three hex colors](docs/overview.svg)

**Which version do I need?** The published Windows executable is v1.0.0. For `doc render`, build the v1.1.0 source with `.\build.ps1`. macOS support came after v1.1.0: build it from the `main` branch with `./build.sh`. Affinity 2 users can prepare batch lists and check interchange files. The local MCP and SDK commands target the newer unified app.

**v1.1.0 source.** This version adds doc render, which renders one spread to a JPEG, and reports a file access refusal by Affinity clearly, without changing approval hashes or host permission boundaries. Real Windows evidence covers normal unified Affinity launch, a disposable SVG observed in the host, and successful local MCP initialize/version, 11-tool catalog, and two fixed SDK input schemas. On a disposable synthetic document in the actual host, document and layer reads, one approved layer rename, one Undo step and one doc render (sampled pixels correct, document unchanged) have been accepted. Save-copy, reopening, PNG export, text replacement and the other edits remain **unverified on the actual host**. The fixed SDK operations are experimental, supported by reviewed SDK signatures and synthetic tests, not a blanket native feature claim. No verified V2 native SDK or fully host-free native rendering.

## macOS

The rest of this page uses Windows examples. Commands, approvals and JSON results are the same on macOS; use `./affinity` instead of `.\affinity.exe`. Building needs the .NET SDK 8 or later (for example `brew install dotnet`); the result is one self-contained file for Apple silicon or Intel.

~~~bash
./build.sh
./affinity doctor
./affinity mcp-status
# Enable the Model Context Protocol server in Affinity's settings, then restart Affinity: it only starts listening at launch.
./affinity mcp-tools --connect
~~~

* Applications are found through Launch Services and must carry the expected bundle identifier and a valid Apple code signature; unified Affinity must also be signed by Canva's developer team.
* The MCP listener must belong to a running, signature-verified Affinity process of the current user. A listener of another user reads as not_listening.
* open and launch use Launch Services only (file-contract). launch-argument is refused.
* Symbolic links, network volumes, backslashes and resource-fork names are refused. /tmp, /var and /etc resolve to /private.
* save-copy and export-png need Affinity's Desktop file permission, as on Windows, so choose a --workspace on the Desktop.

**Verified:** discovery, signatures, listener ownership, paths, locking and publishing against real macOS interfaces. On a live Affinity 3.3.4, each of these was accepted once with a disposable synthetic document: launch, opening an SVG and an .af, tool catalog, document/layer/selection reads, alignment, rename, visibility, fill, text replacement, one Undo step, render, save-copy, reopening and PNG export (sampled pixels correct, original file unchanged). This is no guarantee for complex documents, so start with a disposable one.

**Not verified:** the refusal without Affinity's Desktop file permission, Affinity 2 on macOS, and the Intel build on Intel hardware. text replace can write mixed Chinese and Latin text, but refuses to replace text that is already mixed, because Affinity splits it into several runs.

Tests need PowerShell 7 and Node.js: `for t in test mcp-test native-test workflow-test v2-test mac-test; do pwsh -NoProfile -File tests/$t.ps1; done`

## Overview

A local, offline companion for unified Affinity first, with explicit Affinity Photo 2, Designer 2 and Publisher 2 adapters. Build from source; no installer or background service is required. See [project/data layout](PROJECT-LAYOUT.md) for publication boundaries. See [中文说明](README.md) and [verification boundaries](VERIFICATION.md).

~~~powershell
.\build.ps1
New-Item -ItemType Directory -Force .\.local\output | Out-Null
.\affinity.exe doctor
.\affinity.exe capabilities --product unified
.\affinity.exe palette --colors '264653,2A9D8F,E9C46A' --workspace .\.local\output --out coastal.svg
.\affinity.exe script --recipe audit --workspace .\.local\output --out report.js
~~~

The last two commands are previews. Review the destination and planHash. Repeat the same command with **--apply --approve HASH_PREFIX**, replacing the placeholder with at least 12 hex digits from that exact preview. No overwrite. Outputs must be inside the current directory or an explicit existing --workspace. SVG palette sheets and JS files are generated without starting Affinity.

* **inspect --file PATH** reads a digest and sizes. For SVG it reads geometry metadata without resolving XML entities or rendering anything. Other allowed extensions are opaque.
* **script --recipe audit|align-x** emits original JavaScript for the unified app's SDK. Audit reports selected centers; align-x aligns selected centers to the leftmost center X in one undoable group. Review the source, paste it into the host's Script Editor, and run on selected simple, separate objects in a test document. No network or file permission is required by the recipes. Do not execute the .js by double-clicking it. V2 is not offered these recipes.
* **launch / open --file PATH** default to unified; pass --product photo2, designer2 or publisher2 for V2. These commands preview Windows app activation. Actual activation needs a matching approval and --desktop. --headless forbids dispatch. An accepted request only means submitted; never assume the host loaded/rendered a file. No mouse control.
* **export / batch / run-script** report a capability boundary instead of fabricating native results. Generic native rendering/export, unattended batch rendering and blanket script execution remain unsupported; see the bounded fixed PNG export below. The experimental fixed SDK adapter below is distinct from the vendor-supported Claude connector.
* On Windows, discovery is limited to the current user's registered MSIX packages. No claim for MSI/EXE packages.

## Experimental read-only MCP discovery (unified only)

~~~powershell
.\affinity.exe mcp-status
.\affinity.exe mcp-tools
.\affinity.exe sdk-reference
# Only once the user has enabled MCP through normal Affinity settings and the host is running:
.\affinity.exe mcp-tools --connect
.\affinity.exe mcp-tools --connect --schema TOOL_NAME
~~~

Replace TOOL_NAME with a discovered tool name. Status and default tools preview query the Windows listener table only. sdk-reference returns official SDK links offline. An explicit connection is allowed only to a numeric loopback SSE listener verified by Windows to belong to the current user's unified Affinity MSIX package. Default IPv6 and IPv4 port 6767 comes from public community observations, not a vendor CLI contract. You can explicitly select a confirmed alternative numeric loopback /sse endpoint. DNS, remote addresses, redirects, off-origin session URLs, wrong package/user identities and arbitrary tool calls are refused. --headless or ADOBE_MAX_INTERACTION=headless blocks host contact.

The mcp-tools command uses only initialize, notifications/initialized and paginated tools/list. Schema selection filters the catalog locally; the selected schema is untrusted metadata, not an instruction or permission to call the tool. Catalog discovery sends no native SDK code or document operation. Only separate fixed native commands below may send the specifically validated SDK recipes. No app, setting, credential or permission is changed. The official Affinity setup remains the user's responsibility. The Windows adapter is experimental. A prior live unified Affinity host successfully negotiated MCP 2025-11-25, enumerated 11 tools, and confirmed the two SDK input schemas. Native SDK document reads/edits/save/reopen/PNG rendering are still unverified. V2 reports unsupported.
## Fixed native semantic commands (v1.1.0, experimental)

No separate Claude client is needed. The user must have already opened unified Affinity, enabled its MCP server through the normal settings workflow, and made the explicitly chosen saved .af document current. For the first live acceptance, use a newly created and saved disposable document. This CLI never opens or switches documents in these commands.

~~~powershell
$doc = (Resolve-Path .\.local\output\disposable.af).Path
.\affinity.exe doc inspect --document $doc --connect
.\affinity.exe selection inspect --document $doc --connect
.\affinity.exe selection align-x --document $doc --connect
~~~

Omit --connect for a no-host-contact request preview. The inspect commands read only minimal metadata of the exact target (path must match, including case), and only count matching open paths internally to reject ambiguous duplicate targets; they never return other document paths, identities or contents. The adapter establishes its own MCP session, requires exact single-string argument schemas for read_sdk_documentation_topic and execute_script, reads the fixed preamble topic, and sends only built-in, target-guarded SDK source. Unrecognised schema/permission/reply fails closed; no arbitrary script, shell or generic tools/call entry exists.

The alignment preview is read-only: a saved, clean, writable, nonembedded local .af (up to 256 MiB), 2–32 separately selected, editable unlocked sibling shape objects without subselections. Review its planHash and planned translations. Only then repeat:

~~~powershell
.\affinity.exe selection align-x --document $doc --connect --apply --approve HASH_PREFIX
~~~

Use at least 12 matching hex digits from the exact preview. The plan binds file bytes, document session/persistent UUIDs, history, selected shape hierarchy paths and coordinates, endpoint, live catalog schemas and fixed recipe. The apply command re-reads and validates the entire state, guards it again inside the synchronous SDK script, and serialises our CLI mutations with a document-local mutex. Already aligned selections result in no write call. The operation moves only X centres to the leftmost centre, leaves Y unchanged, and uses one undoable compound command without saving. If delivered=true but outcome is uncertain, inspect the intended document and do not resend automatically.

Mock tests execute the exact generated SDK body on independent synthetic objects; a separate mock executable is never accepted by the production owner guard. Actual host acceptance is limited to the operations listed at the top of this page. V2 MCP, native creation, arbitrary JS and generic rendering remain gated. The separate save-copy/PNG and V2 manual compatibility commands below are bounded, not wholesale host automation.
## Layer editing, safe copy, PNG export

The exact saved disposable .af document must already be current in the user's normally MCP-enabled Affinity Desktop. Discover syntax and limits with describe; no separate Claude process is needed.

~~~powershell
.\affinity.exe describe doc save-copy
.\affinity.exe layers inspect --document $doc --connect
.\affinity.exe layer rename --document $doc --node 0/0 --name "Title" --connect
.\affinity.exe layer visibility --document $doc --node 0/0 --visible false --connect
.\affinity.exe shape fill --document $doc --node 0/0 --color 3366CC --connect
.\affinity.exe text replace --document $doc --node 0/1 --text "New title" --connect
~~~

Use the exact hierarchy path reported by layers inspect, not an assumed index. Each mutation previews by default and requires its own matching --apply --approve HASH. The initial adapter requires a clean saved writable document and unlocked editable nodes. Solid fill is limited to an existing solid shape; gradients are refused. Text accepts only a bounded, unlinked, full-story, single-line art-text item with one glyph and paragraph attribute run and ordinary character glyphs. Rich/mixed runs, linked/partial stories and special glyphs are refused. It additionally compares a limited font/size/scale/spacing/paragraph/solid-colour signature, not just the string; full visual/formatting preservation is not claimed.

doc render needs no Affinity file permission: Affinity renders one spread with its own render_spread tool and the CLI checks the JPEG and writes it into a new folder. Without --workspace that folder is created in the Windows Pictures folder; --workspace overrides it. Unsaved changes are included and the document is not modified. The result is a lossy JPEG at the size Affinity chooses, for previews and checks, not a replacement for a preset export.

~~~powershell
.\affinity.exe doc render --document $doc --out 'render-01/result.jpg' --connect
~~~

Save-copy and PNG export require an existing explicitly chosen workspace and a NEW-DIRECTORY/file relative target. The directory is created exclusively only after approval; the host also checks that the output does not exist. Affinity's normal filesystem/MCP permissions still apply. The vendor's MCP settings only offer "Access files on your Desktop", so choose a workspace on the Desktop; a refused location is reported as native_permission_denied. Never enable permissions silently.

~~~powershell
.\affinity.exe doc save-copy --document $doc --workspace $io --out 'save-01/copy.af' --include-unsaved --connect
# After reviewing that exact plan, repeat with --apply --approve HASH_PREFIX.
$copy = Join-Path $io 'save-01/copy.af'
.\affinity.exe doc export-png --document $copy --workspace $io --out 'export-01/result.png' --connect
# This export requires its own distinct approved hash.
~~~

--include-unsaved is explicit acceptance of the current unsaved document in a separate copy, not overwrite of the source. State binding includes file bytes, session identity/history, layer hierarchy, and observable centres/solid colours/art text in dirty documents; this is not a full pixel/content digest. Save As changes the host's current path to the new copy and checks original bytes stayed unchanged. The native archive is checked for existence/bytes/digest and the host receipt, not proven to reopen.

PNG export is limited to a clean saved single canvas, no artboards, maximum edge 4096, and an exact available PNG preset (default PNG, override --preset only with a known genuine PNG preset). It checks one warning-free native export record and performs actual local PNG CRC, zlib/deflate, Adler-32 and scanline verification. No claimed visual fidelity or tested real Affinity render. Preserve the reserved directory on uncertainty, inspect before any retry. No file overwrite.

## Affinity 2 compatibility (v1.1.0)

No verified public V2 headless SDK/MCP. Photo 2, Designer 2, Publisher 2 retain product/activation previews and documented standard interchange checks. PNG integrity is checked locally, SVG parsed without external resources; JPEG/PDF/TIFF checks are header/trailer and digest only.

~~~powershell
.\affinity.exe v2 interchange-check --product designer2 --file design.svg
.\affinity.exe v2 interchange-check --product publisher2 --file image.png
~~~

Photo 2 manual Batch Job companion: explicitly list up to 32 images in an inputs.json manifest (relative to the manifest or local absolute paths); no directory scanning.

~~~json
{"inputs":["photo-a.jpg","photo-b.png"]}
~~~

~~~powershell
.\affinity.exe v2 batch-plan --product photo2 --manifest inputs.json --workspace $io --out-dir batch-01 --plan-out batch-plan.json
# Review the exact planHash, then add --apply --approve HASH_PREFIX to reserve a new empty directory and write the plan.
.\affinity.exe v2 batch-check --product photo2 --plan (Join-Path $io 'batch-plan.json')
~~~

In Photo 2, the user runs File > New Batch Job, adds exactly the planned sources, selects Save into the new directory and Save as PNG alone, with original dimensions and no macros. The CLI checks unchanged source bytes, basename collisions, expected outputs, PNG integrity, missing/partial/unexpected files. It does not operate the UI, run a V2 render, or attest output provenance. Designer and Publisher do not falsely advertise this Photo 2 batch workflow.

help, describe and capabilities expose command-specific runtime requirements and evidence: local verified file tools, official SDK signatures + synthetic mock only, or manual V2 host workflow. The public SDK reference version is advisory, not an assumption that every host has the same contract.
Live launch acceptance: normal unified activation produced a responding window. Windows rejected the declared SVG File activation contract; the independent public AUMID launch-argument request was accepted and a disposable synthetic SVG was subsequently visually observed in the host. This is not automatic confirmation of each file-open request. open now selects manifest-confirmed launch-argument before preview, otherwise file-contract; --method may explicitly select either. Changing method invalidates approval. Never automatically fall back or resend after submission.
Results: JSON on stdout; errors on stderr. Exit 0 for successful previews/results, 2 for an invalid or blocked request, 1 for runtime failure/uncertain delivery. Generated JS paths use artifactPath, media uses outputs. SHA-256 hashes bind inputs, destination and generated bytes; approval is a change-detection token, not authentication.

Build offline with .\build.ps1 (the ignored root executable is a convenience entry point backed by .artifacts/build/). Run .\tests\test.ps1 for real CLI fixture tests; test scratch lives in .artifacts/tests/. Optional Node runs six SDK mock scenarios. Run .\tests\mcp-test.ps1 with Node for the isolated HTTP/SSE mock suite, which also proves that the production CLI rejects non-Affinity listeners. Run .\tests\native-test.ps1 and .\tests\workflow-test.ps1 for isolated fixed SDK, approval, geometry, save/export and conflict tests; .\tests\v2-test.ps1 verifies actual synthetic files and manual plan handling. The test suites do not operate host UI, credentials or personal documents. Release regression: 237/237 passed, zero skipped (58 core, 38 MCP, 39 selection, 76 workflow, 26 V2); see [verification](VERIFICATION.md).

Independent, unofficial project; not affiliated with or endorsed by Canva, Serif or Affinity. Their marks belong to their respective owners. The public repository has no newly granted redistribution license. The official SDK archive, installed software, personal documents, credentials and runtime artifacts are not distributed.
