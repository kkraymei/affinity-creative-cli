using System;
using System.Linq;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Text.RegularExpressions;
internal static class Assets {
    public static string Palette(string v){
        string[] cs=v.Split(',');if(cs.Length>64||cs.Any(c=>!Regex.IsMatch(c,@"\A#?[a-fA-F0-9]{6}\z")))throw App.Fail("invalid_colors","Use 1 to 64 comma-separated six-digit RGB colors.");
        int cols=Math.Min(8,cs.Length),rows=(cs.Length+cols-1)/cols;XNamespace s="http://www.w3.org/2000/svg";
        var svg=new XElement(s+"svg",new XAttribute("width",cols*128),new XAttribute("height",rows*104),new XAttribute("viewBox","0 0 "+cols*128+" "+rows*104),new XElement(s+"title","RGB swatches"));
        for(int i=0;i<cs.Length;i++){int x=i%cols*128,y=i/cols*104;string color="#"+cs[i].TrimStart('#').ToUpperInvariant();
            svg.Add(new XElement(s+"g",new XAttribute("id","swatch-"+(i+1)),new XElement(s+"rect",new XAttribute("x",x),new XAttribute("y",y),new XAttribute("width",128),new XAttribute("height",80),new XAttribute("fill",color)),new XElement(s+"text",new XAttribute("x",x+4),new XAttribute("y",y+97),new XAttribute("font-family","sans-serif"),new XAttribute("font-size",14),color)));}
        return svg.ToString(SaveOptions.DisableFormatting)+"\n";
    }
    public static object InspectSvg(Stream f){
        if(f.Length>32*1024*1024)throw App.Fail("input_too_large","SVG inspection limit: 32 MiB.");
        using(var r=XmlReader.Create(f,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=32*1024*1024})){
            var root=XDocument.Load(r).Root;XNamespace s="http://www.w3.org/2000/svg";if(root==null||root.Name!=s+"svg")throw App.Fail("invalid_svg","Not an SVG document.");
            return new {width=(string)root.Attribute("width"),height=(string)root.Attribute("height"),viewBox=(string)root.Attribute("viewBox"),rectangles=root.Descendants(s+"rect").Count(),labels=root.Descendants(s+"text").Count()};}
    }
    // These fixed sources only use documented host SDK methods. No eval/network/disk calls.
    public static string Source(string recipe){
        const string header="'use strict';\nconst {Document} = require('/document.js');\n";
        if(recipe=="audit")return header+@"(function () {
  const doc = Document.current;
  if (!doc) { alert('No active document.'); return; }
  const nodes = doc.selection.nodes.toArray();
  const centers = nodes.map(node => {
    const c = node.getSpreadBaseBox().centre;
    return [c.x, c.y];
  });
  alert(JSON.stringify({selectedCount: nodes.length, spreadCenters: centers}));
})();"+"\n";
        if(recipe=="align-x")return header+@"const {CompoundCommandBuilder, DocumentCommand} = require('/commands.js');
const {Transform} = require('/geometry.js');
const {Selection} = require('/selections.js');
(function () {
  const doc = Document.current;
  if (!doc) { alert('No active document.'); return; }
  const nodes = doc.selection.nodes.toArray();
  if (nodes.length < 2) { alert('Select two or more separate objects.'); return; }
  const xs = nodes.map(n => n.getSpreadBaseBox().centre.x);
  if (xs.some(x => !Number.isFinite(x))) { alert('Invalid object bounds.'); return; }
  const target = xs.reduce((a, b) => Math.min(a, b));
  const batch = CompoundCommandBuilder.create();
  let moved = 0;
  nodes.forEach((node, i) => {
    const dx = target - xs[i];
    if (!dx) return;
    const selection = Selection.create(doc, node);
    const translation = Transform.createTranslate(dx, 0);
    batch.addCommand(DocumentCommand.createTransform(selection, translation));
    moved++;
  });
  if (moved) doc.executeCommand(batch.createCommand());
})();"+"\n";
        throw App.Fail("unknown_recipe","Use audit or align-x.");
    }
}
