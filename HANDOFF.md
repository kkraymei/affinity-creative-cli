# Affinity Creative CLI · v0.1.0 engineering handoff

## Scope and verified evidence

Prioritize unified Affinity on Windows, then Affinity 2. This is the first public release, with prior internal 0.1–0.6.x functionality retained. The public CLI is 0.1.0; plan protocol namespaces and historical local MCP client identifier remain stable compatibility identifiers. No implied vendor support; no version-only hard block.

- Local verified: current-user MSIX registration discovery for four product IDs; SVG file inspection/generation and fixed source; no-overwrite guards; V2 manual-plan/file structure checks.
- Prior real host: normal Windows AUMID launch accepted and responding unified window observed. Declared SVG file-contract actually rejected; manifest-confirmed normal AUMID launch-argument submitted, and a disposable four-rectangle SVG subsequently observed. Submission does not automatically confirm each file-load.
- Prior real local MCP: official host enabled normally with only local MCP retained, unnecessary file/network/AI/script library/prompt memory/sharing off. Numeric IPv6 loopback ownership verified as current-user unified MSIX; legacy HTTP/SSE initialize negotiated 2025-11-25, 11 tools enumerated, execute_script and read_sdk_documentation_topic each had one required direct string input. Duplicate identical Content-Type headers in the real response were fixed by accepting bounded valid SSE repetition only; conflicting types refused. No bypass or remote endpoint.
- Real native SDK actions remain pending: document/selection/layer inspection, editing, Undo, save/reopen, native rendering, PNG pixel validation and V2 host runs. Prior live test was stopped, do not resume implicitly during build/release. Real local fixture evidence and proprietary SDK reference archive are excluded.
- Final public v0.1.0 candidate: **200/200** regression checks passed, zero skipped (51 core, 38 MCP, 39 selection, 46 workflow, 26 V2). No real host launch, native action or personal files during this release validation. A test pass is not native verification.

## Architecture and safeguards

App.cs: JSON CLI, options, interaction/approval. Products.cs: Windows MSIX and public application activation, full-trust manifest method chosen before preview, no fallback or replay. SafeIO.cs: local path, SHA plan, no-overwrite publication. Assets.cs: standard SVG and original SDK source. McpOwner.cs: Windows listener owner identity/user token, numeric loopback only. McpWire.cs: bounded SSE/session/catalog, server identity and exact fixed schema checks. NativeOps.cs: explicit saved target, bounded selection, mutex and grouped alignment. Workflow.js/WorkflowOps.cs: embedded original fixed SDK layer/edit/save/export recipes, canonical LF, bounded output checks. V2Batch.cs: manual batch companion/interchange metadata. CommandInfo.cs: command evidence.

No generic script/shell/tool invocation or automatic permission change. Production executable rejects non-Affinity listeners; independent fixture executables model only trusted fixed generated scripts. Actual native commands validate exact schemas, read fixed preamble, send locally authored static source with JSON-encoded parameters, accept bounded expected records. No arbitrary remote URL, redirect, credentials, private client emulation, injection, scans or bypass.

Write preview and user approval are separate. Mutation plan binds exact existing local .af bytes, case-sensitive current target path, session/persistent IDs, history, observable hierarchy/geometry/style state, actual schemas and fixed recipe. Duplicate target paths refused without reading other contents. Current target rechecked inside script; document-local mutex. No blanket approvals. In-memory edits are unsaved. Align X: 2–32 editable unlocked sibling shapes, no subselection, same Y. Layer rename/visibility and solid RGB fill: editable unlocked exact node. Text: ordinary unlinked single-line full story, single glyph and paragraph attribute runs, no rich/linked/partial story or special glyphs; limited pre/post font/paragraph/fill fingerprint, not visual proof.

Save-copy: documented desktop saveAs to new exclusive directory, explicit --include-unsaved for dirty changes; active path becomes new copy, original digest unchanged. Approval cannot fingerprint all unobservable in-memory pixels. Archive bytes/digest do not prove reopening. Export: clean saved one-canvas document without artboards, max 4096 edge, exact available PNG preset, one warning-free expected record; local signature/IHDR/CRC, zlib/deflate, Adler-32 and scanline checks. Structural validity is not native provenance/visual correctness. No automatic retry/delete for uncertain delivered operations. Ordinary explicit host file permission and approved workspace required; SDK open/save restriction specifically concerns iPad, not Desktop.

V2 Photo 2: official manual File > New Batch Job; up to 32 explicit inputs, exclusive output directory and plan; source hashes, missing/extra/partial output and PNG structure checks. Designer/Publisher: documented interchange and activation preview. No V2 native SDK.

## Reproduce independent validation

Windows PowerShell, inbox .NET Framework compiler, Node only for independent fixtures. No third-party runtime installation:

~~~powershell
.\build.ps1
.\affinity.exe help
.\tests\test.ps1
.\tests\mcp-test.ps1
.\tests\native-test.ps1
.\tests\workflow-test.ps1
.\tests\v2-test.ps1
.\review-publication.ps1
~~~

Builds/tests use independent ignored scratch; inputs are original synthetic generators. No test launches a real host, uses real host documents or credentials, or establishes native output provenance. Run exactly the release build before tagging.

## Next real-host acceptance (explicit request, disposable documents only)

1. Confirm official MCP enabled and verified listener. No additional permissions without owner approval. Verify actual read-only catalog and matching SDK schema; do not contact an unknown port.
2. Create independent 320×180 synthetic white canvas with red D02020 (60,60), blue 2060D0 (210,60), green 20A050 (160,140) and distinct decoy via ordinary UI; save new .af paths in authorized test workspace. Record source SVG/decoy/existing-output sentinel hashes. Switch or close only test documents.
3. doc inspect / layers inspect / selection inspect explicit current .af. Verify identity, dimensions, hierarchy and exact/ambiguous-target rejection. Approve one precise layer/selection edit; inspect actual effect and one Undo. If delivered but uncertain, stop.
4. Only with separate approval of normal Desktop file access when required and exact plan: save-copy to new .af, reopen, inspect edited layer and compare original/decoy hashes; existing destination refuses write. Header/hash alone does not prove reopen.
5. Approve independent export plan for clean test copy; decode actual PNG samples and verify appearance of edited/unaffected areas, width/height, original/decoy/sentinel unchanged. Test rich/linked/mixed art text refusal; formatting needs visual verification. No synthetic PNG claims of native rendering.
6. Independent requested V2 session: normal Photo 2 batch of synthetic images into approved new folder, local checks and real provenance/visual verification. Designer/Publisher standard interchange if requested. Never test on personal material.

## Primary references

- Official [SDK](https://sdk.affinity.studio/), [versioned reference](https://sdk.affinity.studio/33001/index.html), [Document](https://sdk.affinity.studio/33001/js/apis/DocumentApi/index.html), [Node](https://sdk.affinity.studio/33001/js/apis/NodeApi/index.html), [FileSystem](https://sdk.affinity.studio/33001/js/apis/FileSystemApi/index.html), [saveAs](https://sdk.affinity.studio/33001/js/apis/DocumentApi/saveAs.html), [swap objects](https://www.affinity.studio/help/scripting-tutorial-swap-objects/) and [split story](https://www.affinity.studio/help/scripting-tutorial-split-story/).
- Official [MCP setup](https://www.affinity.studio/help/ai-connector-setup/), [scripting permissions](https://www.affinity.studio/help/desktop-settings-scripting/), [desktop versus iPad scripting](https://www.affinity.studio/help/scripting-in-affinity/).
- Official Photo 2 [batch jobs](https://affinity.help/photo2/en-US.lproj/pages/Macros_Batch/batchjobs.html), [formats](https://affinity.help/photo2/en-US.lproj/pages/Appendix/fileformat.html), Designer 2 [formats](https://affinity.help/designer2/en-US.lproj/pages/Appendix/fileformat.html), Publisher 2 [formats](https://affinity.help/publisher2/en-US.lproj/pages/Appendix/fileformat.html).
- Public [MCP legacy HTTP/SSE](https://modelcontextprotocol.io/specification/2024-11-05/basic/transports), [lifecycle](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle), [tool catalog](https://modelcontextprotocol.io/specification/2025-06-18/server/tools); Windows [TCP owner table](https://learn.microsoft.com/en-us/windows/win32/api/iphlpapi/nf-iphlpapi-getextendedtcptable), [GetPackageFamilyName](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getpackagefamilyname), [ActivateApplication](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iapplicationactivationmanager-activateapplication), [ActivateForFile](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-iapplicationactivationmanager-activateforfile).
- Public community observations informed the SSE address/tool contracts, not a vendor guarantee. Independently written implementation and original SDK recipes; no third-party bridge, official SDK archive, vendor binary or private data redistributed.

See PROJECT-LAYOUT.md for file/privacy boundary. No permissions, user documents, installation or publishing side effects are part of routine tests.
