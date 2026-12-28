using System;
using System.Linq;
internal static class CommandInfo {
    internal static object Describe(string command,string product){
        string c=command.Trim().ToLowerInvariant();bool unified=product=="unified";
        bool legacyNative=new[]{"doc inspect","selection inspect","selection align-x"}.Contains(c);
        if(legacyNative||WorkflowOps.Supports(c)){
            bool file=WorkflowOps.Supports(c)&&WorkflowOps.WritesFile(c),render=WorkflowOps.Renders(c);
            bool read=c=="doc inspect"||c=="selection inspect"||c=="layers inspect";
            string extra=c=="doc save-copy"?" --workspace DIR --out NEW-DIR/copy.af [--include-unsaved]":
                c=="doc export-png"?" --workspace DIR --out NEW-DIR/image.png [--preset PNG]":
                render?" --out NEW-DIR/image.jpg [--workspace DIR] [--spread 0]":
                c=="layer rename"?" --node HIERARCHY --name NAME":
                c=="layer visibility"?" --node HIERARCHY --visible true|false":
                c=="shape fill"?" --node HIERARCHY --color RRGGBB":
                c=="text replace"?" --node HIERARCHY --text TEXT":"";
            string syntax=c+" --document FILE --connect"+extra+(read?"":" [--apply --approve HASH]");
            return new {command=c,product=product,available=unified,backend=unified?"fixed native Affinity SDK via owner/schema-verified MCP": "unsupported on V2",
                evidence=unified?"official SDK signatures + synthetic native SDK tests; prior live MCP catalog confirmed; native task validation pending":"no verified V2 scripting/MCP adapter",
                needsRunningHost=unified,needsUserEnabledMcp=unified,needsFilePermission=file,readsOnly=read,needsApprovedPlan=!read,
                noOverwrite=file||render,arbitraryCode=false,realHostVerified=false,previewDefault=true,syntax=syntax,sdkReference="Public 3.3.1 reference; installed version is advisory, actual MCP catalog checked per session",
                limits=render?"one spread as a lossy JPEG at the size the host chooses; the CLI writes it into a new folder under --workspace, or under the Windows Pictures folder by default, so no Affinity file permission is needed; unsaved changes are included; not a preset export":
                    file?"new exclusive output directory; save-copy to new path, or one <=4096px PNG canvas; outputs verified, no visual proof":
                    c=="text replace"?"single bounded art-text layer, clean saved .af; no formatting preservation guarantee":
                    "explicit saved .af current, bounded metadata/clean edit restrictions; no host launching"};
        }
        if(c=="v2 batch-plan"||c=="v2 batch-check"){
            return new {command=c,product=product,available=product=="photo2",backend="manual documented Photo 2 Batch Job UI + local CLI preflight/verification",
              evidence="official Photo 2 UI documentation + real local synthetic PNG/file plan checks; native V2 run pending",needsRunningHost=false,
              needsHostForProcessing=true,needsApprovedPlan=c=="v2 batch-plan",realHostVerified=false,noAutomaticGui=true,compatibility="Affinity Photo 2.x documented manual batch dialog; no public headless V2 SDK verified",
              syntax=c=="v2 batch-plan"?"v2 batch-plan --product photo2 --manifest JSON --workspace DIR --out-dir NEW --plan-out PLAN.json [--apply --approve HASH]":"v2 batch-check --product photo2 --plan PLAN.json"};
        }
        if(c=="v2 interchange-check")return new {command=c,product=product,available=!unified,backend="local documented exchange-format preflight",
          evidence="real file header/XML/PNG validation; native V2 opening not verified",needsRunningHost=false,realHostVerified=false,
          syntax="v2 interchange-check --product photo2|designer2|publisher2 --file PATH"};
        if(new[]{"doctor","capabilities","help","describe","inspect","palette","script","sdk-reference","mcp-status","mcp-tools","open","launch"}.Contains(c)){
            bool host=c=="open"||c=="launch"||c=="mcp-tools";
            bool onlyUnified=c=="script"||c=="sdk-reference"||c=="mcp-status"||c=="mcp-tools";
            return new {command=c,product=product,available=!onlyUnified||unified,backend=host?"Windows activation preview or explicit local MCP catalog":"local CLI",
                evidence=c=="launch"&&unified?"Normal public activation and responding unified window observed; native document operations not proven":c=="open"&&unified?"Prior live unified host: file-contract rejected; normal launch-argument request submitted and disposable SVG visually observed; per-request load not automatically verified":c=="mcp-tools"&&unified?"Prior live unified Affinity MCP initialize + 11-tool catalog verified; no SDK document operation tested":host?"preview/transport/identity synthetic and local checks":"local file/metadata functionality verified",
                needsRunningHost=c=="mcp-tools",realHostVerified=false,needsApprovedPlan=c=="palette"||c=="script"||c=="open"||c=="launch"};
        }
        return new {command=c,product=product,available=false,backend="unsupported or not added",evidence="No verified implementation for this command.",realHostVerified=false};
    }
}
