// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Charts.Model;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Media.Captions;
using PowerSharp.Tests.Pictures;
using PowerSharp.Tests.Tables;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// After a dry run a deck is saved byte for byte as if nothing had happened (FR-AIX-032), for every registered operation: a new operation needs a row
/// in <see cref="s_batches"/>. Each row also runs for real, so that a row that changes nothing does not pass unnoticed; an operation that only reads changes nothing then either.
/// </summary>
/// <remarks>
/// <c>@name</c> in a row is the ref of the shape of that name, <c>@n:text</c> of the SmartArt node with that text, <c>@S1</c> and <c>@S2</c> of the slides
/// and <c>@M</c> of the master; <c>@xliff</c> is the export of the deck with targets and <c>@log</c> an operation log that begins at its version. A row may hold operations before the named one that make what it works on.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-032")]
public sealed class DryRunSaveTests
{
    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
    private const string File1 = "data:application/octet-stream;base64,aGVsbG8=";
    private const string Box = """{ "x": 100, "y": 100, "width": 914400, "height": 914400 }""";
    private const string Extension = "urn:test:extension";

    internal static readonly Dictionary<string, string> Batches = new(StringComparer.Ordinal)
    {
        ["addCaptions"] = """{ "op": "addCaptions", "target": "@Film", "source": { "dataUri": "data:text/vtt;base64,V0VCVlRUCgowMDowMC4wMDAgLS0+IDAwOjAxLjAwMApIaQo=" }, "format": "vtt", "label": "Two" }""",
        ["addComment"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }""",
        ["replyToComment"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "replyToComment", "comment": "$c", "text": "Done", "author": { "name": "Grace" } }""",
        ["editComment"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "editComment", "comment": "$c", "text": "Look again" }""",
        ["deleteComment"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "addComment", "slide": "@S1", "text": "Stays", "author": { "name": "Ada" } }, { "op": "deleteComment", "comment": "$c" }""",
        ["resolveComment"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "resolveComment", "comment": "$c" }""",
        ["convertComments"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "convertComments", "to": "legacy" }""",
        ["setHeaderFooter"] = """{ "op": "setHeaderFooter", "scope": "slides", "footer": { "text": "Contoso" } }""",
        ["setSlideShowSettings"] = """{ "op": "setSlideShowSettings", "mode": "kiosk" }""",
        ["addCustomShow"] = """{ "op": "addCustomShow", "name": "Short", "slides": [ "@S1" ] }""",
        ["updateCustomShow"] = """{ "op": "updateCustomShow", "showId": @show, "name": "Longer" }""",
        ["deleteCustomShow"] = """{ "op": "deleteCustomShow", "showId": @show }""",
        ["setViewProperties"] = """{ "op": "setViewProperties", "showComments": false }""",
        ["pseudoLocalize"] = """{ "op": "pseudoLocalize", "asNewDeck": false }""",
        ["mirrorForRtl"] = """{ "op": "mirrorForRtl", "targetLanguage": "ar" }""",
        ["setTags"] = """{ "op": "setTags", "target": "@S1", "set": { "kind": "cover" } }""",
        ["addCustomXmlPart"] = """{ "op": "addCustomXmlPart", "xml": "<r/>", "attachTo": [ "@S1" ] }""",
        ["deleteCustomXmlPart"] = """{ "op": "deleteCustomXmlPart", "itemId": "6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31" }""",
        ["addLayout"] = """{ "op": "addLayout", "master": "@M", "type": "blank", "name": "Extra", "as": "l" }""",
        ["renameLayout"] = """{ "op": "addLayout", "master": "@M", "type": "blank", "name": "Extra", "as": "l" }, { "op": "renameLayout", "layout": "$l", "name": "Other" }""",
        ["addPlaceholder"] = """{ "op": "addLayout", "master": "@M", "type": "blank", "name": "Extra", "as": "l" }, { "op": "addPlaceholder", "layout": "$l", "kind": "content", "bounds": { "x": 0, "y": 0, "width": 914400, "height": 914400 } }""",
        ["deleteLayout"] = """{ "op": "removeUnusedLayouts", "masters": [ "@M2" ] }, { "op": "addLayout", "master": "@M", "type": "blank", "name": "Extra", "as": "l" }, { "op": "addLayout", "master": "@M", "type": "blank", "name": "Stays" }, { "op": "deleteLayout", "layout": "$l" }""",
        ["removeUnusedLayouts"] = """{ "op": "removeUnusedLayouts" }""",
        ["removeUnusedMasters"] = """{ "op": "removeUnusedMasters" }""",
        ["deleteMaster"] = """{ "op": "deleteMaster", "master": "@M2" }""",
        ["previewConversion"] = """{ "op": "previewConversion", "format": "ppt" }""",
        ["removeHyperlinks"] = """{ "op": "setHyperlink", "target": "@A", "event": "click", "link": { "action": "nextSlide" } }, { "op": "removeHyperlinks", "scope": "deck" }""",
        ["applyTheme"] = """{ "op": "applyTheme", "theme": { "builtIn": "@theme" } }""",
        ["applyDesign"] = """{ "op": "applyDesign", "template": { "deck": "brand" } }""",
        ["applyColorVariant"] = """{ "op": "applyColorVariant", "variant": 0 }""",
        ["renameTheme"] = """{ "op": "renameTheme", "master": "@M", "name": "Contoso" }""",
        ["setThemeColors"] = """{ "op": "setThemeColors", "colors": { "accent1": "#123456" } }""",
        ["setThemeFonts"] = """{ "op": "setThemeFonts", "minor": { "latin": "Verdana" } }""",
        ["setThemeFormatStyle"] = """{ "op": "setThemeFormatStyle", "list": "fill", "index": 1, "value": "#123456" }""",
        ["setColorMap"] = """{ "op": "setColorMap", "target": "@S1", "map": "inverted" }""",
        ["setThemeOverride"] = """{ "op": "setThemeOverride", "target": "@S1", "colors": { "accent1": "#123456" } }""",
        ["clearThemeOverride"] = """{ "op": "setThemeOverride", "target": "@S2", "colors": { "accent1": "#123456" } }, { "op": "setThemeOverride", "target": "@S1", "colors": { "accent1": "#123456" } }, { "op": "clearThemeOverride", "target": "@S1" }""",
        ["setShapeStyle"] = """{ "op": "setShapeStyle", "shape": "@A", "fill": { "index": 3, "color": "accent2" } }""",
        ["convertColorsToTheme"] = """{ "op": "setThemeColors", "colors": { "accent6": "#3A7D44" } }, { "op": "setFill", "targets": [ "@A" ], "fill": "#3A7D44" }, { "op": "convertColorsToTheme", "scope": "deck" }""",
        ["addActiveXControl"] = $$"""{ "op": "addActiveXControl", "parent": "@S1", "kind": "windowsMediaPlayer", "bounds": {{Box}}, "properties": { "URL": "a.wmv" }, "allowActiveX": true }""",
        ["setActiveXProperties"] = $$"""{ "op": "addActiveXControl", "parent": "@S1", "kind": "windowsMediaPlayer", "bounds": {{Box}}, "allowActiveX": true }, { "op": "setActiveXProperties", "target": "@S1/control:1", "properties": { "URL": "b.wmv" } }""",
        ["addModel3D"] = $$"""{ "op": "addModel3D", "parent": "@S1", "bounds": {{Box}}, "source": { "dataUri": "data:model/gltf-binary;base64,Z2xURgIAAAAwAAAAHAAAAEpTT057ImFzc2V0Ijp7InZlcnNpb24iOiIyLjAifX0g" } }""",
        ["setModel3DView"] = $$"""{ "op": "addModel3D", "parent": "@S1", "bounds": {{Box}}, "source": { "dataUri": "data:model/gltf-binary;base64,Z2xURgIAAAAwAAAAHAAAAEpTT057ImFzc2V0Ijp7InZlcnNpb24iOiIyLjAifX0g" }, "as": "m" }, { "op": "setModel3DView", "target": "$m", "view": { "rotation": { "y": 45 } } }""",
        ["addInk"] = """{ "op": "addInk", "parent": "@S1", "units": "pt", "traces": [ { "points": [ [ 10, 10 ], [ 110, 60 ] ] } ] }""",
        ["addMedia"] = $$"""{ "op": "addMedia", "parent": "@S1", "kind": "audio", "source": { "dataUri": "data:audio/wav;base64,@wave" }, "bounds": {{Box}} }""",
        ["addOleObject"] = $$"""{ "op": "addOleObject", "parent": "@S1", "bounds": {{Box}}, "source": { "file": { "dataUri": "{{File1}}" }, "fileName": "a.txt" } }""",
        ["addPicture"] = $$"""{ "op": "addPicture", "target": "@S1", "source": { "dataUri": "{{Png}}" }, "bounds": {{Box}} }""",
        ["addChart"] = $$"""{ "op": "addChart", "slide": "@S1", "bounds": {{Box}}, "type": "clusteredColumn", "csv": "k,North\r\nQ1,1" }""",
        ["refreshImported"] = """{ "op": "importWorkbookTable", "source": { "dataUri": "data:application/octet-stream;base64,@book" }, "range": "Data!A1:B3", "slide": "@S1", "as": "t" }, { "op": "refreshImported", "target": "$t", "source": { "dataUri": "data:application/octet-stream;base64,@book" } }""",
        ["mergeTextBoxes"] = $$"""{ "op": "addShape", "parent": "@S1", "kind": "textBox", "bounds": {{Box}}, "text": "New", "as": "a" }, { "op": "addShape", "parent": "@S1", "kind": "textBox", "bounds": {{Box}}, "text": "Newer", "as": "b" }, { "op": "mergeTextBoxes", "targets": [ "$a", "$b" ] }""",
        ["importWorkbookTable"] = """{ "op": "importWorkbookTable", "source": { "dataUri": "data:application/octet-stream;base64,@book" }, "range": "Data!A1:B3", "slide": "@S1" }""",
        ["importWorkbookChart"] = """{ "op": "importWorkbookChart", "source": { "dataUri": "data:application/octet-stream;base64,@book" }, "sheet": "Data", "chart": "Chart 1", "slide": "@S1" }""",
        ["addShape"] = $$"""{ "op": "addShape", "parent": "@S1", "kind": "textBox", "bounds": {{Box}}, "text": "New" }""",
        ["addSmartArt"] = $$"""{ "op": "addSmartArt", "target": "@S2", "bounds": {{Box}}, "nodes": [ { "text": "One" } ] }""",
        ["addSmartArtNode"] = """{ "op": "addSmartArtNode", "target": "@Diagram", "text": "Ship" }""",
        ["addZoom"] = $$"""{ "op": "addZoom", "parent": "@S1", "kind": "slide", "target": "@S2", "bounds": {{Box}} }""",
        ["alignShapes"] = """{ "op": "alignShapes", "targets": [ "@A", "@B" ], "alignment": "top" }""",
        ["applyBrandKit"] = """{ "op": "applyBrandKit", "kit": { "gridSpacing": 36 } }""",
        ["fixReadingOrder"] = """{ "op": "setZOrder", "targets": [ "@Text" ], "action": "bringToFront" }, { "op": "fixReadingOrder", "targets": [ "@S1" ] }""",
        ["fixTableHeaders"] = """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0, "columnSpan": 3 }, "format": { "fill": "accent1" } }, { "op": "fixTableHeaders" }""",
        ["fixAltText"] = """{ "op": "fixAltText" }""",
        ["fixContrast"] = """{ "op": "fixContrast", "apply": true }""",
        ["autoFitTable"] = """{ "op": "autoFitTable", "target": "@Table", "mode": "columns" }""",
        ["connectShapes"] = """{ "op": "connectShapes", "connector": "@Link", "start": { "shape": "@B", "site": 0 }, "end": { "shape": "@C", "site": 1 } }""",
        ["bindTemplate"] = """{ "op": "setText", "target": "@A", "text": "{{name}}" }, { "op": "bindTemplate", "data": { "name": "Contoso" } }""",
        ["cropImage"] = """{ "op": "cropImage", "target": "@Photo", "crop": { "left": 0.1 } }""",
        ["deleteColumns"] = """{ "op": "deleteColumns", "target": "@Table", "index": 0 }""",
        ["deleteElement"] = """{ "op": "deleteElement", "targets": [ "@A" ] }""",
        ["deleteParagraph"] = """{ "op": "deleteParagraph", "target": "@Text/text/para:0" }""",
        ["deleteRows"] = """{ "op": "deleteRows", "target": "@Table", "index": 0 }""",
        ["deleteSmartArtNode"] = """{ "op": "deleteSmartArtNode", "target": "@n:Build" }""",
        ["deleteText"] = """{ "op": "deleteText", "target": "@Text/text/para:0@0..2" }""",
        ["demoteSmartArtNode"] = """{ "op": "demoteSmartArtNode", "target": "@n:Build" }""",
        ["distributeShapes"] = """{ "op": "distributeShapes", "targets": [ "@A", "@B", "@C" ], "direction": "horizontal" }""",
        ["duplicateShape"] = """{ "op": "duplicateShape", "target": "@A" }""",
        ["embedLinkedImages"] = """{ "op": "setImageLink", "target": "@Photo", "link": "cat.png" }, { "op": "embedLinkedImages" }""",
        ["generateCaptions"] = """{ "op": "generateCaptions", "target": "@Film", "label": "Auto" }""",
        ["replayOperationLog"] = """{ "op": "replayOperationLog", "log": "@log" }""",
        ["importXliff"] = """{ "op": "importXliff", "xliff": "@xliff" }""",
        ["insertColumns"] = """{ "op": "insertColumns", "target": "@Table", "index": 1 }""",
        ["insertField"] = """{ "op": "insertField", "target": "@Text/text/para:0@0..0", "type": "slidenum" }""",
        ["insertParagraph"] = """{ "op": "insertParagraph", "target": "@Text/text", "text": "Third" }""",
        ["insertRows"] = """{ "op": "insertRows", "target": "@Table", "index": 1 }""",
        ["insertText"] = """{ "op": "insertText", "target": "@Text/text/para:0@0..0", "text": "Very " }""",
        ["mergeCells"] = """{ "op": "mergeCells", "target": "@Table", "range": { "row": 0, "column": 0, "rowSpan": 2, "columnSpan": 2 } }""",
        ["mergeParagraphs"] = """{ "op": "mergeParagraphs", "target": "@Text/text/para:0" }""",
        ["moveParagraph"] = """{ "op": "moveParagraph", "target": "@Text/text/para:0", "toIndex": 1 }""",
        ["moveSmartArtNode"] = """{ "op": "moveSmartArtNode", "target": "@n:Build", "parent": "@n:Plan", "position": 0 }""",
        ["promoteSmartArtNode"] = """{ "op": "promoteSmartArtNode", "target": "@n:Scope" }""",
        ["removeCaptions"] = """{ "op": "removeCaptions", "target": "@Film", "caption": 0 }""",
        ["removePreservedContent"] = """{ "op": "removePreservedContent", "scope": "deck", "kinds": [ "extension", "element", "attribute", "alternateContent", "part" ] }""",
        ["removeUnusedImages"] = """{ "op": "deleteElement", "targets": [ "@Photo" ] }, { "op": "removeUnusedImages" }""",
        ["sanitizeDocument"] = """{ "op": "sanitizeDocument", "categories": [ "comments", "speakerNotes", "embeddedObjects", "piiRedaction" ] }""",
        ["replaceImage"] = """{ "op": "replaceImage", "target": "@Photo", "source": { "dataUri": "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==" } }""",
        ["replaceMedia"] = """{ "op": "replaceMedia", "target": "@Film", "source": { "dataUri": "data:video/mp4;base64,BAUG" } }""",
        ["replaceOleData"] = """{ "op": "replaceOleData", "target": "@Object", "source": { "file": { "dataUri": "data:application/octet-stream;base64,d29ybGQ=" }, "fileName": "b.txt" } }""",
        ["rerouteConnector"] = """{ "op": "setBounds", "target": "@A", "y": 3000000, "connectors": "none" }, { "op": "rerouteConnector", "targets": [ "@Link" ] }""",
        ["scalePicture"] = """{ "op": "scalePicture", "target": "@Photo", "scale": { "width": 50, "height": 50 } }""",
        ["formatText"] = """{ "op": "formatText", "target": "@Text/text", "format": { "bold": true } }""",
        ["replaceText"] = """{ "op": "replaceText", "find": "a", "replace": "b" }""",
        ["highlightText"] = """{ "op": "highlightText", "find": "a", "color": "#FFFF00" }""",
        ["normalizeRuns"] = """{ "op": "formatText", "target": "@Text/text@0..1", "normalize": false, "format": { "language": "fr-FR" } }, { "op": "normalizeRuns", "ignore": [ "language" ] }""",
        ["copyFormat"] = """{ "op": "formatText", "target": "@Text/text@0..1", "format": { "underline": "double" } }, { "op": "copyFormat", "source": "@Text/text@0..1", "targets": [ "@Text/text@1..2" ] }, { "op": "copyFormat", "source": "@A", "targets": [ "@Text" ] }""",
        ["materializeFormatting"] = """{ "op": "materializeFormatting", "target": "@Text" }""",
        ["removeRedundantFormatting"] = """{ "op": "removeRedundantFormatting" }""",
        ["setFill"] = """{ "op": "setFill", "targets": [ "@A" ], "fill": "accent2" }""",
        ["setLine"] = """{ "op": "setLine", "targets": [ "@A" ], "line": { "width": "2pt", "color": "accent3" } }""",
        ["setEffects"] = """{ "op": "setEffects", "targets": [ "@A" ], "effects": { "outerShadow": "mediumShadow" } }""",
        ["set3D"] = """{ "op": "set3D", "targets": [ "@A" ], "shape": { "bevelTop": { "preset": "circle", "width": "6pt", "height": "6pt" } } }""",
        ["setBackground"] = """{ "op": "setBackground", "target": "@S1", "fill": "accent5" }""",
        ["convertSmartArtToText"] = """{ "op": "convertSmartArtToText", "target": "@Diagram" }""",
        ["convertTextToSmartArt"] = """{ "op": "convertTextToSmartArt", "target": "@Text" }""",
        ["convertSmartArtToShapes"] = """{ "op": "convertSmartArtToShapes", "target": "@Diagram" }""",
        ["refreshSmartArtDrawing"] = """{ "op": "setSmartArtNodeText", "target": "@n:Plan", "text": "Design" }, { "op": "refreshSmartArtDrawing", "target": "@Diagram" }""",
        ["setOrgChartBranch"] = """{ "op": "setSmartArtLayout", "target": "@Diagram", "layout": "OrganizationChart" }, { "op": "setOrgChartBranch", "target": "@n:Plan", "branch": "bothHanging" }""",
        ["compressImages"] = """{ "op": "cropImage", "target": "@Photo", "crop": { "left": 0.1 } }, { "op": "compressImages", "targetPpi": 150, "deleteCroppedAreas": true }""",
        ["refreshSvgFallbacks"] = """{ "op": "setAltText", "target": "@A", "altText": "A box" }, { "op": "refreshSvgFallbacks" }""",
        ["addSection"] = """{ "op": "addSection", "name": "Results", "firstSlide": "@S2" }""",
        ["addSlide"] = """{ "op": "addSlide", "layout": { "hint": "bullets" }, "placeholders": { "title": "Results", "body": "Revenue grew" } }""",
        ["applyLayout"] = """{ "op": "applyLayout", "slides": [ "@S1" ], "layout": { "type": "titleOnly" } }""",
        ["deleteNotes"] = """{ "op": "setNotes", "slide": "@S1", "text": "Thank the team." }, { "op": "deleteNotes", "slide": "@S1" }""",
        ["deleteSection"] = """{ "op": "deleteSection", "section": "section:1" }""",
        ["deleteSlide"] = """{ "op": "deleteSlide", "slides": [ "@S2" ] }""",
        ["duplicateSlide"] = """{ "op": "duplicateSlide", "slide": "@S1" }""",
        ["importSlides"] = """{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "slide:256" ] }""",
        ["moveSection"] = """{ "op": "moveSection", "section": "section:2", "position": 0 }""",
        ["moveSlide"] = """{ "op": "moveSlide", "slides": [ "@S2" ], "position": 0 }""",
        ["moveSlidesToSection"] = """{ "op": "moveSlidesToSection", "slides": [ "@S1" ], "section": "section:2" }""",
        ["renameSection"] = """{ "op": "renameSection", "section": "section:1", "name": "Outlook" }""",
        ["resetSlide"] = """{ "op": "resetSlide", "slides": [ "@S1" ] }""",
        ["setFirstSlideNumber"] = """{ "op": "setFirstSlideNumber", "value": 5 }""",
        ["setNotes"] = """{ "op": "setNotes", "slide": "@S1", "text": "Thank the team." }""",
        ["setPresentationSettings"] = """{ "op": "setPresentationSettings", "removePersonalInfoOnSave": true }""",
        ["setProperties"] = """{ "op": "setProperties", "core": { "title": "Quarterly results" } }""",
        ["setSlideHidden"] = """{ "op": "setSlideHidden", "slides": [ "@S1" ], "hidden": true }""",
        ["setSlideName"] = """{ "op": "setSlideName", "slides": [ "@S1" ], "name": "Results" }""",
        ["resizeSlides"] = """{ "op": "resizeSlides", "size": "screen4x3", "mode": "stretch" }""",
        ["setSlideSize"] = """{ "op": "setSlideSize", "preset": "screen4x3" }""",
        ["applyChartSummary"] = """{ "op": "applyChartSummary", "target": "@Graph/chart" }""",
        ["setChartData"] = """{ "op": "setChartData", "target": "@Graph/chart", "series": [ { "name": "North", "values": [ 5, 6 ] } ] }""",
        ["setPointValue"] = """{ "op": "setPointValue", "target": "@Graph/chart/series:0/point:0", "value": 9 }""",
        ["addSeries"] = """{ "op": "addSeries", "target": "@Graph/chart", "name": "East", "values": [ 5, 6 ] }""",
        ["deleteSeries"] = """{ "op": "deleteSeries", "target": "@Graph/chart/series:0" }""",
        ["moveSeries"] = """{ "op": "moveSeries", "target": "@Graph/chart/series:0", "position": 1 }""",
        ["setChartType"] = """{ "op": "setChartType", "target": "@Graph/chart", "type": "clusteredBar" }""",
        ["setSeriesType"] = """{ "op": "setSeriesType", "target": "@Graph/chart/series:0", "type": "line", "axisGroup": "secondary" }""",
        ["setChartTitle"] = """{ "op": "setChartTitle", "target": "@Graph/chart", "text": "Sales" }""",
        ["setLegend"] = """{ "op": "setLegend", "target": "@Graph/chart", "visible": true, "position": "top" }""",
        ["setAxis"] = """{ "op": "setAxis", "target": "@Graph/chart/axis:value", "min": 0, "max": 20 }""",
        ["setDataLabels"] = """{ "op": "setDataLabels", "target": "@Graph/chart", "show": { "value": true } }""",
        ["setWorkbookCells"] = """{ "op": "setWorkbookCells", "target": "@Graph/chart", "anchor": "Sheet1!B2", "values": [ [ 14 ] ] }""",
        ["switchRowColumn"] = """{ "op": "switchRowColumn", "target": "@Graph/chart" }""",
        ["linkExternalWorkbook"] = """{ "op": "linkExternalWorkbook", "target": "@Graph/chart", "uri": "data.xlsx" }""",
        ["embedWorkbook"] = """{ "op": "embedWorkbook", "target": "@Linked/chart" }""",
        ["refreshChartData"] = """{ "op": "refreshChartData", "target": "@Stale/chart" }""",
        ["setChartStyle"] = """{ "op": "setChartStyle", "target": "@Graph/chart", "palette": "Accessible1" }""",
        ["setChartExOptions"] = """{ "op": "setChartExOptions", "target": "@Wide/chart", "showConnectorLines": false }""",
        ["setSeriesFormat"] = """{ "op": "setSeriesFormat", "target": "@Graph/chart/series:0", "fill": "accent3" }""",
        ["setPointFormat"] = """{ "op": "setPointFormat", "target": "@Graph/chart/series:0/point:1", "fill": "accent4" }""",
        ["addTrendline"] = """{ "op": "addTrendline", "target": "@Graph/chart/series:0", "type": "linear" }""",
        ["setTrendline"] = """{ "op": "addTrendline", "target": "@Graph/chart/series:0", "type": "linear" }, { "op": "setTrendline", "target": "@Graph/chart/series:0/trendline:0", "forward": 1 }""",
        ["removeTrendline"] = """{ "op": "addTrendline", "target": "@Graph/chart/series:0", "type": "linear" }, { "op": "setChartTitle", "target": "@Graph/chart", "text": "Kept" }, { "op": "removeTrendline", "target": "@Graph/chart/series:0/trendline:0" }""",
        ["setErrorBars"] = """{ "op": "setErrorBars", "target": "@Graph/chart/series:0", "valueType": "fixed", "value": 1 }""",
        ["setChartLines"] = """{ "op": "setChartType", "target": "@Graph/chart", "type": "line" }, { "op": "setChartLines", "target": "@Graph/chart", "dropLines": true }""",
        ["setDataTable"] = """{ "op": "setDataTable", "target": "@Graph/chart", "visible": true }""",
        ["setView3D"] = """{ "op": "setChartType", "target": "@Graph/chart", "type": "clusteredColumn3D" }, { "op": "setView3D", "target": "@Graph/chart", "rotX": 30 }""",
        ["setChartLayout"] = """{ "op": "setChartLayout", "target": "@Graph/chart/plotArea", "layout": { "x": 0.1, "y": 0.1, "width": 0.8, "height": 0.7 } }""",
        ["setChartText"] = """{ "op": "setChartText", "target": "@Graph/chart", "fontSize": 14 }""",
        ["setChartOptions"] = """{ "op": "setChartOptions", "target": "@Graph/chart", "gapWidth": 60 }""",
        ["addChartShape"] = """{ "op": "addChartShape", "target": "@Graph/chart", "kind": "textBox", "from": { "x": 0.1, "y": 0.1 }, "to": { "x": 0.4, "y": 0.2 }, "text": "Note" }""",
        ["addTable"] = """{ "op": "addTable", "parent": "@S1", "bounds": { "x": "1in", "y": "1.5in", "width": "8in" }, "headers": [ "Region", "Sales" ], "data": [ [ "North", "120" ] ] }""",
        ["setCellFormat"] = """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0 }, "format": { "fill": "accent1" } }""",
        ["setCells"] = """{ "op": "setCells", "target": "@Table", "start": { "row": 0, "column": 0 }, "values": [ [ "North" ] ] }""",
        ["setImageEffects"] = """{ "op": "setImageEffects", "targets": [ "@Photo" ], "effects": { "type": "grayscale" } }""",
        ["setTableBackground"] = """{ "op": "setTableBackground", "target": "@Table", "fill": "accent2" }""",
        ["setTableStyle"] = """{ "op": "setTableStyle", "target": "@Table", "style": "Light Style 1 - Accent 2" }""",
        ["setAltText"] = """{ "op": "setAltText", "target": "@A", "altText": "A box" }""",
        ["setAutofit"] = """{ "op": "setAutofit", "target": "@Text", "mode": "normal", "fontScale": 70 }""",
        ["setBackgroundGraphicsVisible"] = """{ "op": "setBackgroundGraphicsVisible", "target": "@S1", "visible": false }""",
        ["setBlackWhiteMode"] = """{ "op": "setBlackWhiteMode", "targets": [ "@A" ], "mode": "gray" }""",
        ["setBounds"] = """{ "op": "setBounds", "target": "@A", "x": 5 }""",
        ["setBullets"] = """{ "op": "setBullets", "target": "@Text", "bullet": { "kind": "number" } }""",
        ["setColumnWidth"] = """{ "op": "setColumnWidth", "target": "@Table", "columns": 0, "width": 2000000 }""",
        ["setCustomGeometry"] = """{ "op": "setCustomGeometry", "target": "@C", "svgPath": "M 0 0 L 10 0 L 10 10 Z", "viewBox": [ 0, 0, 10, 10 ] }""",
        ["setDecorative"] = """{ "op": "setDecorative", "target": "@A", "decorative": true }""",
        ["setFlip"] = """{ "op": "setFlip", "target": "@A", "horizontal": true }""",
        ["setGeometry"] = """{ "op": "setGeometry", "target": "@A", "preset": "ellipse" }""",
        ["setHidden"] = """{ "op": "setHidden", "targets": [ "@A" ], "hidden": true }""",
        ["setHyperlink"] = """{ "op": "setHyperlink", "target": "@A", "event": "click", "link": { "url": "https://example.com/" } }""",
        ["setImageLink"] = """{ "op": "setImageLink", "target": "@Photo", "link": "cat.png" }""",
        ["setInkBrush"] = """{ "op": "setInkBrush", "target": "@Ink", "brush": { "width": 100 } }""",
        ["setLanguage"] = """{ "op": "setLanguage", "target": "@Text", "language": "de-DE" }""",
        ["tagLanguages"] = """{ "op": "setText", "target": "@Text", "text": "Der Umsatz ist in diesem Jahr gestiegen, und die Kosten sind nicht gewachsen." }, { "op": "tagLanguages", "target": "@Text" }""",
        ["applyTypography"] = """{ "op": "setText", "target": "@Text", "text": "Revenue 'grew' in 2025..." }, { "op": "applyTypography", "target": "@Text" }""",
        ["insertMath"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2" }""",
        ["setMath"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "setMath", "target": "$eq", "latex": "a+b" }""",
        ["deleteMath"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "deleteMath", "target": "$eq" }""",
        ["setMathFormat"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "setMathFormat", "target": "$eq", "size": 30 }""",
        ["convertLatexText"] = """{ "op": "setText", "target": "@Text", "text": "Energy $E=mc^2$ of mass" }, { "op": "convertLatexText", "target": "@Text" }""",
        ["convertMathToText"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "convertMathToText", "target": "$eq" }""",
        ["setLocks"] = """{ "op": "setLocks", "target": "@A", "locks": { "move": true } }""",
        ["setMediaBookmarks"] = """{ "op": "setMediaBookmarks", "target": "@Sound", "bookmarks": [ { "name": "Start", "time": 100 } ] }""",
        ["setMediaPlayback"] = """{ "op": "setMediaPlayback", "target": "@Sound", "loop": true }""",
        ["setMediaTrim"] = """{ "op": "setMediaTrim", "target": "@Sound", "start": 100 }""",
        ["setOleDisplay"] = """{ "op": "setOleDisplay", "target": "@Object", "displayAsIcon": true, "label": "Notes" }""",
        ["setParagraphFormat"] = """{ "op": "setParagraphFormat", "target": "@Text", "format": { "alignment": "right" } }""",
        ["setPictureLocks"] = """{ "op": "setPictureLocks", "target": "@Photo", "locks": { "noResize": true } }""",
        ["setPosterFrame"] = $$"""{ "op": "setPosterFrame", "target": "@Film", "image": { "dataUri": "{{Png}}" } }""",
        ["setRotation"] = """{ "op": "setRotation", "target": "@A", "degrees": 30 }""",
        ["setRowHeight"] = """{ "op": "setRowHeight", "target": "@Table", "rows": 0, "height": 900000 }""",
        ["ungroup"] = """{ "op": "ungroup", "target": "@Pair" }""",
        ["group"] = """{ "op": "group", "targets": [ "@A", "@B" ] }""",
        ["setShapeName"] = """{ "op": "setShapeName", "target": "@A", "name": "Renamed" }""",
        ["setSmartArtBackground"] = """{ "op": "setSmartArtBackground", "target": "@Diagram", "fill": "accent4" }""",
        ["setSmartArtLayout"] = """{ "op": "setSmartArtLayout", "target": "@Diagram", "layout": "BasicProcess" }""",
        ["setSmartArtNodeAssistant"] = """{ "op": "setSmartArtLayout", "target": "@Diagram", "layout": "OrganizationChart" }, { "op": "setSmartArtNodeAssistant", "target": "@n:Scope", "isAssistant": true }""",
        ["setSmartArtNodeFormat"] = """{ "op": "setSmartArtNodeFormat", "target": "@n:Plan", "geometry": "ellipse" }""",
        ["setSmartArtNodePicture"] = $$"""{ "op": "setSmartArtNodePicture", "target": "@n:Plan", "image": { "dataUri": "{{Png}}" } }""",
        ["setSmartArtNodeText"] = """{ "op": "setSmartArtNodeText", "target": "@n:Plan", "text": "Design" }""",
        ["setSmartArtNodes"] = """{ "op": "setSmartArtNodes", "target": "@Diagram", "nodes": [ { "text": "Only" } ] }""",
        ["setSmartArtReversed"] = """{ "op": "setSmartArtReversed", "target": "@Diagram", "reversed": true }""",
        ["setSmartArtStyle"] = """{ "op": "setSmartArtStyle", "target": "@Diagram", "quickStyle": "WhiteOutline" }""",
        ["setSummaryZoomSections"] = """{ "op": "setSummaryZoomSections", "target": "@Summary", "sections": [ "section:2" ] }""",
        ["setText"] = """{ "op": "setText", "target": "@Text", "text": "Other" }""",
        ["setTextBodyFormat"] = """{ "op": "setTextBodyFormat", "target": "@Text", "columns": 2 }""",
        ["setTextStyle"] = """{ "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "size": 22 } }""",
        ["setZOrder"] = """{ "op": "setZOrder", "targets": [ "@A" ], "action": "bringToFront" }""",
        ["setZoomOptions"] = """{ "op": "setZoomOptions", "target": "@Zoom", "returnToParent": true }""",
        ["setZoomTarget"] = """{ "op": "setZoomTarget", "target": "@Zoom", "slide": "@S1" }""",
        ["setAnimation"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }""",
        ["removeAnimation"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "removeAnimation", "target": "@S1/timing/main/effect:0" }""",
        ["moveAnimation"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "setAnimation", "target": "@B", "effect": "fade", "class": "entrance" }, { "op": "moveAnimation", "effect": "@S1/timing/main/effect:1", "toIndex": 0 }""",
        ["clearAnimations"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "clearAnimations", "slide": "@S1" }""",
        ["setAnimationTiming"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "setAnimationTiming", "effect": "@S1/timing/main/effect:0", "durationMs": 750 }""",
        ["setTextBuild"] = """{ "op": "setAnimation", "target": "@Text", "effect": "fade", "class": "entrance" }, { "op": "setTextBuild", "effect": "@S1/timing/main/effect:0", "build": "byLevel" }""",
        ["setMotionPath"] = """{ "op": "setMotionPath", "target": "@A", "path": { "preset": "line", "direction": "down" } }""",
        ["setEffectBehaviors"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "setEffectBehaviors", "effect": "@S1/timing/main/effect:0", "behaviors": [ { "kind": "set", "attributes": [ "style.visibility" ], "to": "visible", "durationMs": 1 } ] }""",
        ["normalizeTiming"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "normalizeTiming", "slide": "@S1" }""",
        ["setTransition"] = """{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "direction": "up" } }""",
        ["removeTransition"] = """{ "op": "setTransition", "slides": [ "@S1" ], "kind": "fade" }, { "op": "removeTransition", "slides": "all" }""",
        ["applyTransitionToAll"] = """{ "op": "setTransition", "slides": [ "@S1" ], "kind": "fade" }, { "op": "applyTransitionToAll", "from": "@S1" }""",
        ["animateIntent"] = """{ "op": "animateIntent", "intent": "emphasizeShape", "target": "@A" }""",
        ["replaceFont"] = """{ "op": "formatText", "target": "@Text/text", "format": { "font": "Old One" } }, { "op": "replaceFont", "from": "Old One", "to": "New One" }""",
        ["embedFont"] = """{ "op": "embedFont", "typeface": "Aptos" }""",
        ["removeEmbeddedFont"] = """{ "op": "removeEmbeddedFont", "typeface": "Aptos" }""",
        ["setFontEmbedding"] = """{ "op": "setFontEmbedding", "embedTrueTypeFonts": true, "scope": "usedCharacters" }""",
        ["compressEmbeddedFonts"] = """{ "op": "compressEmbeddedFonts" }""",
        ["compressPresentation"] = """{ "op": "compressPresentation", "compressImages": false, "subsetFonts": false }""",
        ["removeUnusedMedia"] = """{ "op": "deleteElement", "targets": [ "@Photo" ] }, { "op": "removeUnusedMedia" }""",
        ["fitText"] = """{ "op": "fitText", "target": "@Text" }""",
        ["splitCell"] = """{ "op": "splitCell", "target": "@Table/cell:r0c0", "columns": 2 }""",
        ["setPassword"] = """{ "op": "setPassword", "secretRef": "deck" }""",
        ["removePassword"] = """{ "op": "setPassword", "secretRef": "deck" }, { "op": "removePassword" }""",
        ["setWriteProtection"] = """{ "op": "setWriteProtection", "secretRef": "deck" }""",
        ["removeWriteProtection"] = """{ "op": "setWriteProtection", "secretRef": "deck" }, { "op": "removeWriteProtection" }""",
        ["setReadOnlyRecommended"] = """{ "op": "setReadOnlyRecommended", "value": true }""",
        ["setMarkedAsFinal"] = """{ "op": "setMarkedAsFinal", "value": true }""",
        ["setSensitivityLabel"] = """{ "op": "setSensitivityLabel", "labelId": "11111111-2222-3333-4444-555555555555", "siteId": "66666666-7777-8888-9999-aaaaaaaaaaaa" }""",
        ["removeSensitivityLabel"] = """{ "op": "setSensitivityLabel", "labelId": "11111111-2222-3333-4444-555555555555", "siteId": "66666666-7777-8888-9999-aaaaaaaaaaaa" }, { "op": "setSensitivityLabel", "labelId": "22222222-2222-3333-4444-555555555555", "siteId": "77777777-7777-8888-9999-aaaaaaaaaaaa" }, { "op": "removeSensitivityLabel", "labelId": "11111111-2222-3333-4444-555555555555" }""",
        ["signPresentation"] = """{ "op": "signPresentation", "certificateRef": "rsa" }""",
        ["removeSignatures"] = """{ "op": "signPresentation", "certificateRef": "rsa" }, { "op": "removeSignatures", "all": true }""",
        ["verifySignatures"] = """{ "op": "verifySignatures" }""",
        ["describeMacros"] = """{ "op": "describeMacros" }""",
        ["analyzeMacros"] = """{ "op": "analyzeMacros" }""",
        ["getMacroSource"] = """{ "op": "getMacroSource", "module": "Helpers" }""",
        ["setMacroSource"] = """{ "op": "setMacroSource", "module": "Helpers", "source": "Sub Tidy()\nEnd Sub\n" }""",
        ["removeModule"] = """{ "op": "removeModule", "module": "Helpers" }""",
        ["removeVbaProject"] = """{ "op": "removeVbaProject" }, { "op": "removeModule", "module": "Helpers" }""",
        ["setMacroReference"] = """{ "op": "setMacroReference", "name": "stdole", "libId": "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#stdole2.tlb#OLE Automation" }, { "op": "removeModule", "module": "Helpers" }""",
        ["removeMacroReference"] = """{ "op": "removeMacroReference", "name": "stdole" }""",
        ["splitParagraph"] = """{ "op": "splitParagraph", "target": "@Text/text/para:0@3..3" }""",
    };

    // No layout of the library with a definition has a shape for a picture yet, so this operation can only be refused. The font operations need the rendering
    // package or an embedded font; FontOperationMatrixTests covers them there. The deck has no macros and the host no secret and no certificate, since what they write is new in each save;
    // MacroOperationsTests, PasswordOperationsTests and SignatureOperationsTests cover those.
    internal static readonly HashSet<string> Refused = new(StringComparer.Ordinal) { "setSmartArtNodePicture", "compressImages", "refreshSvgFallbacks", "importSlides", "embedFont", "removeEmbeddedFont", "compressEmbeddedFonts", "fitText", "setPassword", "removePassword", "setWriteProtection", "removeWriteProtection", "signPresentation", "removeSignatures", "getMacroSource", "setMacroSource", "removeModule", "removeVbaProject", "setMacroReference", "removeMacroReference" };

    private static readonly Lazy<byte[]> s_package = new(Package);

    public static IEnumerable<object[]> Operations => OperationRegistry.Core.Operations.Select(static descriptor => new object[] { descriptor.Name });

    [TestMethod]
    [DynamicData(nameof(Operations))]
    [Timeout(60_000, CooperativeCancellation = true)] // The first row pays the start-up of the whole library.
    public void DryRun_LeavesTheSavedBytesAsTheyWere(string name)
    {
        Assert.IsTrue(Batches.TryGetValue(name, out string? batch), "Add a row for the operation " + name + " to DryRunSaveTests.");
        byte[] untouched = Saved(Load());

        Presentation dry = Load();
        long version = dry.Version;
        ApplyResult result = Apply(dry, batch!, dryRun: true);

        ApplyStatus expected = Refused.Contains(name) ? ApplyStatus.Rejected : ApplyStatus.Applied;
        Assert.AreEqual(expected, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(version, dry.Version);
        AssertSameParts(untouched, Saved(dry));
        if (expected == ApplyStatus.Rejected)
        {
            return;
        }

        Presentation real = Load();
        ApplyResult applied = Apply(real, batch!, dryRun: false);
        Assert.AreEqual(ApplyStatus.Applied, applied.Status, string.Join("; ", applied.Errors));
        if (OperationRegistry.Core.Operations.Single(descriptor => descriptor.Name == name).IsReadOnly)
        {
            AssertSameParts(untouched, Saved(real));
        }
        else if (name != "normalizeTiming") // Timing that is canonical stays as it is; CustomBehaviorOperationTests covers the operation.
        {
            CollectionAssert.AreNotEqual(untouched, Saved(real), "The row changes nothing, so it proves nothing.");
        }
    }

    [TestMethod]
    public void RejectedBatch_LeavesTheSavedBytesAsTheyWere()
    {
        byte[] untouched = Saved(Load());
        Presentation deck = Load();

        ApplyResult result = Apply(deck, Batches["setAltText"] + """, { "op": "setRotation", "target": "slide:999/shape:1", "degrees": 1 }""", dryRun: false);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        AssertSameParts(untouched, Saved(deck));
    }

    [TestMethod]
    public void FailedOperationOfANonAtomicBatch_LeavesItsPartsAsTheyWere()
    {
        Presentation expected = Load();
        _ = Apply(expected, Batches["setAltText"], dryRun: false);
        Presentation deck = Load();

        // The second operation edits the master and then fails, so only the slide may be written anew.
        ApplyResult result = Apply(deck, Batches["setAltText"] + """, { "op": "setTextStyle", "target": "@M", "style": "body", "level": 1, "run": { "size": 0.5 } }""", dryRun: false, atomic: false);

        Assert.AreEqual(1, result.Errors.Count, string.Join("; ", result.Errors));
        AssertSameParts(Saved(expected), Saved(deck));
    }

    [TestMethod]
    public void DryRunAfterAnEdit_KeepsTheEdit()
    {
        Presentation expected = Load();
        _ = Apply(expected, Batches["setAltText"], dryRun: false);
        Presentation deck = Load();
        _ = Apply(deck, Batches["setAltText"], dryRun: false);

        _ = Apply(deck, Batches["setRotation"], dryRun: true);

        AssertSameParts(Saved(expected), Saved(deck));
    }

    /// <summary>Stands for the table layout of the rendering package: it widens the first column.</summary>
    private sealed class Fitter : ITableFitService, ITableAutoFitter
    {
        public TableFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            return new TableFitReport(0, 0);
        }

        public TableCellBounds Measure(TableCell cell, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public IReadOnlyList<TableRange> FitColumns(Table table, Length? targetWidth, CancellationToken cancellationToken)
        {
            table.Columns[0].Width = Length.FromInches(2);
            return [];
        }

        public bool ShrinkText(Table table, Length targetHeight, Length minimumSize, CancellationToken cancellationToken)
        {
            return true;
        }
    }

    /// <summary>Stands for the measurement of the rendering package: black for the first run of the shape Text.</summary>
    private sealed class Contrast : ITextFitService, IContrastProposer
    {
        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            return new TextFitReport(0, 0);
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            return new TextFitMeasurement(false, Ratio.One, Ratio.Zero, Length.Zero);
        }

        public IReadOnlyList<ContrastProposal>? Propose(Slide slide, RefScopeSet? scope, CancellationToken cancellationToken)
        {
            return slide.Shapes.Shapes.FirstOrDefault(static shape => shape.Name == "Text") is { } text && (scope is null || scope.Contains(ElementRef.Of(text)))
                ? [new ContrastProposal(ElementRef.Parse(ElementRef.Of(text) + "/text/para:0/run:0"), 1.234, 4.5, ColorSpec.FromSrgb(0, 0, 0), 21)]
                : [];
        }
    }

    private static void AssertSameParts(byte[] expected, byte[] actual)
    {
        CollectionAssert.AreEqual(ObjectDecks.PartNames(expected), ObjectDecks.PartNames(actual));
        foreach (string part in ObjectDecks.PartNames(expected))
        {
            CollectionAssert.AreEqual(ObjectDecks.Part(expected, part), ObjectDecks.Part(actual, part), part);
        }

        CollectionAssert.AreEqual(expected, actual);
    }

    internal static ApplyResult Apply(Presentation deck, string batch, bool dryRun, bool atomic = true)
    {
        var options = new ApplyOptions(DryRun: dryRun) { Resources = new MediaOps.Files(new Dictionary<string, byte[]> { ["cat.png"] = PictureDeck.Png(5, 5) }), Atomic = atomic, SourceDecks = new Dictionary<string, Presentation> { ["brand"] = Presentation.Create() }, Layout = new LayoutServices { TableFit = new Fitter(), TextFit = new Contrast(), SmartArt = new SmartArt.FakeLayoutService() } };
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + Resolve(deck, batch) + " ] }", OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, "The request cannot be read: " + string.Join("; ", read.Errors));
        return deck.Apply(read.Request!.Operations, options);
    }

    internal static byte[] Saved(Presentation deck)
    {
        return ObjectDecks.Save(deck);
    }

    internal static Presentation Load()
    {
        Presentation deck = ObjectDecks.Load(s_package.Value);
        deck.CaptionGenerator = new FakeCaptionGenerator(static _ => "WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n");
        return deck;
    }

    internal static string Resolve(Presentation deck, string batch)
    {
        // Refs are resolved against the deck as loaded; asking for them must not be what makes a part dirty, which the untouched save proves.
        var refs = new List<(string Name, string Ref)>();
        foreach (Slide slide in deck.Slides)
        {
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                string? name = shape switch
                {
                    OleObjectFrame => "Object",
                    InkShape => "Ink",
                    SlideZoomFrame => "Zoom",
                    SummaryZoomFrame => "Summary",
                    _ => shape.Name,
                };
                if (batch.Contains("@" + name, StringComparison.Ordinal))
                {
                    refs.Add(("@" + name, ElementRef.Of(shape).ToString()));
                }

                if (shape is SmartArtFrame frame && batch.Contains("@n:", StringComparison.Ordinal))
                {
                    refs.AddRange(frame.Diagram.GetAllNodes().Select(static node => ("@n:" + SmartArtTextScope.TextOf(node), ElementRef.Of(node).ToString())));
                }
            }
        }

        refs.Add(("@S1", ElementRef.Of(deck.Slides[0]).ToString()));
        refs.Add(("@S2", ElementRef.Of(deck.Slides[1]).ToString()));
        refs.Add(("@M", ElementRef.Of(deck.Masters[0]).ToString()));
        if (batch.Contains("@M2", StringComparison.Ordinal))
        {
            refs.Add(("@M2", ElementRef.Of(deck.Masters[1]).ToString()));
        }

        if (batch.Contains("@L\"", StringComparison.Ordinal))
        {
            refs.Add(("@L\"", ElementRef.Of(deck.Slides[0].Layout!) + "\""));
        }

        if (batch.Contains("@show", StringComparison.Ordinal))
        {
            refs.Add(("@show", deck.CustomShows[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        foreach ((string name, string reference) in refs.OrderByDescending(static entry => entry.Name.Length))
        {
            batch = batch.Replace(name, reference, StringComparison.Ordinal);
        }

        if (batch.Contains("@xliff", StringComparison.Ordinal))
        {
            // The export with a target for each text: its source after an X.
            string xliff = System.Text.RegularExpressions.Regex.Replace(
                PowerSharp.AgentInterface.Tools.ExportXliffTool.Run(deck, "de").Xliff!,
                "<source([^>]*)>(.*?)</source>",
                static match => match.Value + "<target" + match.Groups[1].Value + ">X " + match.Groups[2].Value + "</target>",
                System.Text.RegularExpressions.RegexOptions.Singleline);
            batch = batch.Replace("@xliff", System.Text.Json.JsonEncodedText.Encode(xliff).ToString(), StringComparison.Ordinal);
        }

        if (batch.Contains("@log", StringComparison.Ordinal))
        {
            var entry = new PowerSharp.AgentInterface.History.OperationLogEntry(1, default, null, deck.Version, deck.Version + 1, "[" + Resolve(deck, Batches["setAltText"]) + "]");
            string log = PowerSharp.AgentInterface.History.OperationLogJsonl.ToText([entry]);
            batch = batch.Replace("@log", System.Text.Json.JsonEncodedText.Encode(log).ToString(), StringComparison.Ordinal);
        }

        batch = batch.Replace("@theme", PowerSharp.Themes.BuiltInThemes.Names[^1], StringComparison.Ordinal);
        batch = batch.Replace("@wave", Convert.ToBase64String(MediaOps.Wave()), StringComparison.Ordinal);
        if (batch.Contains("@book", StringComparison.Ordinal))
        {
            batch = batch.Replace("@book", Convert.ToBase64String(Spreadsheets.DrawingPackages.OneChart(Spreadsheets.DrawingPackages.BarChart())), StringComparison.Ordinal);
        }


        return batch;
    }

    // One loaded package with something for every operation.
    internal static byte[] Package()
    {
        using Presentation deck = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        Slide slide = deck.Slides[0];
        slide.Shapes.Shapes.Clear();
        static Rect2D At(double x, double y)
        {
            return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(1.5), Length.FromInches(1));
        }

        PictureFrame photo = slide.Shapes.Shapes.AddPicture(deck.Images.Add(PictureDeck.Png(400, 200)).Reference);
        photo.Name = "Photo";
        slide.Shapes.Shapes.AddAudio(MediaOps.Wave(), At(1, 3), "audio/wav").Name = "Sound";
        slide.Shapes.Shapes.AddVideo(new byte[] { 1, 2, 3 }, At(3, 3), "video/mp4").Name = "Film";
        _ = slide.Shapes.Shapes.AddSmartArt(At(5, 3), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new("Plan", [new("Scope")]), new("Build")] });
        slide.Shapes.Shapes[slide.Shapes.Shapes.Count - 1].Name = "Diagram";
        TableEditFixtures.Add(deck, 3, 3).Name = "Table";
        var graph = new ChartFrame("http://schemas.openxmlformats.org/drawingml/2006/chart", new Chart(ChartKind.Classic)) { Name = "Graph" };
        slide.Shapes.Shapes.Add(graph);
        graph.Chart.MarkLoaded();
        ChartPresets.FillNew(graph.Chart, ChartType.ClusteredColumn, new NewChartData([new("North", [1, 2]), new("South", [3, 4])]) { Levels = [["a", "b"]] });

        foreach (string name in new[] { "Linked", "Stale" })
        {
            var other = new ChartFrame("http://schemas.openxmlformats.org/drawingml/2006/chart", new Chart(ChartKind.Classic)) { Name = name };
            slide.Shapes.Shapes.Add(other);
            other.Chart.MarkLoaded();
            ChartPresets.FillNew(other.Chart, ChartType.ClusteredColumn, new NewChartData([new("North", [1, 2])]) { Levels = [["a", "b"]] });
        }

        Charts.ChartOps.Link(((ChartFrame)slide.Shapes.Shapes[slide.Shapes.Shapes.Count - 2]).Chart);
        Charts.ChartOps.MakeStale(((ChartFrame)slide.Shapes.Shapes[slide.Shapes.Shapes.Count - 1]).Chart);
        slide.Shapes.Group([slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, At(6, 5)), slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, At(8, 5))]).Name = "Pair";

        var wide = new ChartFrame("http://schemas.microsoft.com/office/drawing/2014/chartex", new Chart(ChartKind.Extended)) { Name = "Wide" };
        slide.Shapes.Shapes.Add(wide);
        _ = wide.Chart.AddAxis(0, AxisKind.Category, 1);
        _ = wide.Chart.AddGroup(new ExtendedChartGroup(ExtendedChartLayout.Waterfall), 0).AddSeries(0, points: 2);
        wide.Chart.MarkLoaded();

        ApplyResult made = Apply(
            deck,
            """
            { "op": "addShape", "parent": "@S1", "kind": "textBox", "name": "Text", "bounds": { "x": 0, "y": 0, "width": 3000000, "height": 900000 }, "text": "Revenue grew\nCosts fell" },
            { "op": "addShape", "parent": "@S1", "kind": "autoShape", "preset": "rect", "name": "A", "bounds": { "x": 0, "y": 1000000, "width": 900000, "height": 500000 } },
            { "op": "addShape", "parent": "@S1", "kind": "autoShape", "preset": "rect", "name": "B", "bounds": { "x": 1500000, "y": 1300000, "width": 900000, "height": 500000 } },
            { "op": "addShape", "parent": "@S1", "kind": "autoShape", "preset": "rect", "name": "C", "bounds": { "x": 4000000, "y": 1600000, "width": 900000, "height": 500000 } }
            """,
            dryRun: false);
        Assert.AreEqual(ApplyStatus.Applied, made.Status, string.Join("; ", made.Errors));
        made = Apply(
            deck,
            """
            { "op": "addShape", "parent": "@S1", "kind": "connector", "name": "Link", "start": { "shape": "@A", "site": 3 }, "end": { "shape": "@B", "site": 1 } },
            { "op": "addCaptions", "target": "@Film", "source": { "dataUri": "data:text/vtt;base64,V0VCVlRUCgowMDowMC4wMDAgLS0+IDAwOjAxLjAwMApIaQo=" }, "format": "vtt", "label": "One" },
            """ + string.Join(", ", Batches["addOleObject"], Batches["addInk"], Batches["addZoom"], """{ "op": "addZoom", "parent": "@S1", "kind": "summary", "target": [ "section:1", "section:2" ], "bounds": { "x": 0, "y": 0, "width": 4000000, "height": 2000000 } }"""),
            dryRun: false);
        Assert.AreEqual(ApplyStatus.Applied, made.Status, string.Join("; ", made.Errors));

        // A second master that no slide uses, a custom show and a custom XML part, for the operations on them.
        _ = deck.Masters.AddClone(deck.Masters[0]);
        _ = deck.CustomShows.Add("Kept", [deck.Slides[0]]);
        _ = deck.CustomXmlParts.Add(new Guid("6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31"), "<kept/>");

        // An unknown attribute, an extension and a part behind an unknown relationship, for removePreservedContent.
        byte[] package = ObjectDecks.Edit(
            Saved(deck),
            static xml => xml.Replace("</p:sld>", "<p:extLst><p:ext uri=\"" + Extension + "\"><x:data xmlns:x=\"urn:test:unknown\" value=\"7\"/></p:ext></p:extLst></p:sld>", StringComparison.Ordinal),
            ObjectDecks.Relationship("rId81", "urn:test:relationship", "../custom/blob1.bin"),
            ("ppt/custom/blob1.bin", "application/x-test", [1, 2, 3]));
        return WithoutDeclarations(package);
    }

    // Without XML declarations a part that is written anew differs from the one that is copied, so that a test sees every rewrite.
    private static byte[] WithoutDeclarations(byte[] package)
    {
        var buffer = new MemoryStream();
        buffer.Write(package);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (string name in zip.Entries.Select(static entry => entry.FullName).Where(static name => name.EndsWith(".xml", StringComparison.Ordinal) || name.EndsWith(".rels", StringComparison.Ordinal)).ToList())
            {
                string text;
                using (var reader = new StreamReader(zip.GetEntry(name)!.Open()))
                {
                    text = reader.ReadToEnd();
                }

                zip.GetEntry(name)!.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(text.StartsWith("<?xml", StringComparison.Ordinal) ? text[(text.IndexOf("?>", StringComparison.Ordinal) + 2)..].TrimStart() : text);
            }
        }

        return buffer.ToArray();
    }
}
