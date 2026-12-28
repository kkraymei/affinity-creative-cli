# Affinity Creative CLI v1.1.0 — Technical verification / 技术验证

## Evidence and compatibility

The Windows CLI prioritizes current unified Affinity, then V2 companion workflows. Current-user MSIX registration discovery is supported; versions are advisory and actual interfaces are checked when needed. No official relation to Canva/Serif/Affinity.

- Prior real Windows host evidence: a normal unified application activation, visually observed disposable synthetic SVG, and local official Affinity MCP protocol 2025-11-25 with 11 tools and two expected SDK input schemas. This confirms the integration transport and catalog, not actual SDK document operations.
- This release's tests exercise file safety, protocol and fixed SDK recipes against independently generated synthetic inputs and mock services, with explicit source/destination/hash-bound approvals. No real Affinity UI launched or manipulated during release validation. Separately, on a disposable synthetic document in a real host: document and layer reads, one approved layer rename, one Undo step, refusals for a changed document and an existing output, and one doc render were accepted. The rendered JPEG had the expected sampled colours; the document and all source files were unchanged. Without the Affinity file permission, save-copy was refused and wrote nothing. Save-copy itself, reopening, native PNG export, text replacement, the other edits, the largest render size and actual V2 host operation remain **unverified**. A structurally valid synthetic PNG is not original Affinity rendering.
- Windows SHA-256 uses CNG. File digest tests compare independent SHA-256 at empty, small, buffer-boundary and multiple-buffer sizes. MCP fixed POSTs omit the Expect header to avoid unnecessary interim-response waits; installed-product registration is reused inside the short-lived process, but loopback ownership, PID, live package identity and user token checks are unchanged. No blanket performance or host version guarantees.
- V2 Photo 2 batch job remains a separately user-operated official dialog, with CLI preparation and file/outcome verification. Designer/Publisher: registered activation preview and standard interchange preflight. No verified headless native renderer or V2 SDK.

**v1.1.0 release regression: 237/237 passed, zero skipped** (58 core, 38 MCP, 39 selection, 76 workflow, 26 V2). All five suites ran independently; no real host launch or manipulation. 精确版本及六种 SHA-256 边界测试均通过。

## Reproduce the tests

Windows PowerShell, Windows .NET Framework compiler and Node for independent fixtures. Run the commands from the source checkout:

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

Test workspaces are generated in ignored .artifacts directories. The build embeds only the separately reviewed Workflow.js source; no proprietary SDK archive, media, credentials, logs or machine-specific state belong to the release.

## Safety model

Use explicitly saved/open local .af paths for native commands, never implicit current documents. Loopback listener owned by the unified current-user MSIX package is required. The protocol validates server identity, exact SDK tool contract and bounded response; it does not expose generic API/JavaScript invocation. Native previews bind input content, observed target state and deterministic recipe; apply requires matching approval. Changes are unsaved until explicitly approved save-copy; no automatic replay or overwrite. Selection and text operations have deliberately narrow supported types. See README for exact limits and examples.

## Next real-host acceptance (only with separate explicit authorization)

Use independently created disposable synthetic and decoy documents, record original/decoy/output sentinel hashes, verify bounded SDK reads, selection state, approved in-memory edit and Undo. Separately approve save-copy and normal host file permission if required, reopen only that copy, verify native PNG actual decoded pixel values, preserve original/decoy/sentinel. Test rich/linked/mixed text rejection and visual formatting before expanding scope. Do not operate personal projects. V2 real-host tests are separate.

Public reference: [Official Affinity SDK](https://sdk.affinity.studio/), [MCP setup](https://www.affinity.studio/help/ai-connector-setup/), [script permissions](https://www.affinity.studio/help/desktop-settings-scripting/), [Photo 2 batch jobs](https://affinity.help/photo2/en-US.lproj/pages/Macros_Batch/batchjobs.html), [MCP transport](https://modelcontextprotocol.io/specification/2024-11-05/basic/transports). Original CLI source and synthetic fixtures are distributed; official SDK/reference package is not.
