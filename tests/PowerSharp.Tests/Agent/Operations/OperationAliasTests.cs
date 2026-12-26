// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// Every ref of every registered operation can start with a batch alias (FR-AIX-035). The batches of <see cref="DryRunSaveTests"/>, which has one for each operation, run with refs
/// and once more with an alias in the place of each ref, and must give the same result and the same file. <see cref="s_more"/> has the ref members that those batches leave out.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-035")]
public sealed partial class OperationAliasTests
{
    private const string Fade = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance" }, { "op": "setAnimation", "target": "@B", "effect": "fade", "class": "entrance" }, """;

    private const string Numbers = """{ "op": "setText", "target": "@Table/cell:r1c1", "text": "2" }, { "op": "setText", "target": "@Table/cell:r1c2", "text": "3" }, { "op": "setText", "target": "@Table/cell:r2c1", "text": "3" }, { "op": "setText", "target": "@Table/cell:r2c2", "text": "4" }, """;

    private static readonly Dictionary<string, string> s_more = new(StringComparer.Ordinal)
    {
        ["addComment/anchor"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "anchor": "@A" }""",
        ["addComment/author"] = """{ "op": "addComment", "slide": "@S1", "text": "Look", "author": { "name": "Ada" }, "as": "c" }, { "op": "addComment", "slide": "@S1", "text": "Again", "author": { "ref": "$c" } }, { "op": "replyToComment", "comment": "$c", "text": "Yes", "author": { "ref": "$c" } }""",
        ["addChart/tableRef"] = """@numbers{ "op": "addChart", "slide": "@S1", "type": "clusteredColumn", "tableRef": "@Table", "bounds": { "x": 0, "y": 0, "width": 4000000, "height": 2000000 } }""",
        ["addCustomXmlPart/attachTo"] = """{ "op": "addCustomXmlPart", "xml": "<a/>", "attachTo": [ "@S1", "@A" ] }""",
        ["addLayout/basedOn"] = """{ "op": "addLayout", "master": "@M", "type": "obj", "name": "Extra", "basedOn": "@L" }""",
        ["addPicture/placeholder"] = """{ "op": "addSlide", "layout": { "hint": "picture" }, "as": "s" }, { "op": "addPicture", "placeholder": "$s/shape:3", "source": { "path": "cat.png" } }""",
        ["addShape/start"] = """{ "op": "addShape", "parent": "@S1", "kind": "connector", "start": { "shape": "@A", "site": 3 }, "end": { "shape": "@B", "site": 1 } }""",
        ["addSlide/master"] = """{ "op": "addSlide", "layout": { "hint": "bullets" }, "master": "@M", "section": "section:1" }""",
        ["addSlide/layout"] = """{ "op": "addSlide", "layout": "@L" }, { "op": "applyLayout", "slides": [ "@S1" ], "layout": "@L" }""",
        ["addZoom/section"] = """{ "op": "addZoom", "parent": "@S1", "kind": "section", "target": "section:1", "bounds": { "x": 0, "y": 0, "width": 4000000, "height": 2000000 } }""",
        ["addZoom/summary"] = """{ "op": "addZoom", "parent": "@S1", "kind": "summary", "target": [ "section:1", "section:2" ], "bounds": { "x": 0, "y": 0, "width": 4000000, "height": 2000000 } }""",
        ["alignShapes/keyShape"] = """{ "op": "alignShapes", "targets": [ "@A", "@B" ], "alignment": "top", "keyShape": "@B" }""",
        ["applyBrandKit/targets"] = """{ "op": "applyBrandKit", "kit": { "gridSpacing": 36 }, "targets": [ "@S1", "@A" ] }""",
        ["fixReadingOrder/targets"] = """{ "op": "setZOrder", "targets": [ "@Text" ], "action": "bringToFront" }, { "op": "fixReadingOrder", "targets": [ "@S1" ] }""",
        ["fixTableHeaders/targets"] = """{ "op": "setCellFormat", "target": "@Table", "range": { "row": 0, "column": 0, "columnSpan": 3 }, "format": { "fill": "accent1" } }, { "op": "fixTableHeaders", "targets": [ "@Table" ] }""",
        ["fixContrast/targets"] = """{ "op": "fixContrast", "targets": [ "@S1", "@A" ], "apply": true }""",
        ["fixAltText/targets"] = """{ "op": "fixAltText", "targets": [ "@A", "@B" ] }""",
        ["applyColorVariant/master"] = """{ "op": "applyColorVariant", "master": "@M2", "variant": 0 }""",
        ["applyTheme/masters"] = """{ "op": "applyTheme", "theme": { "builtIn": "@theme" }, "masters": [ "@M2" ] }""",
        ["applyTypography/targets"] = """{ "op": "setText", "target": "@Text", "text": "Revenue 'grew' in 2025..." }, { "op": "applyTypography", "targets": [ "@Text" ] }""",
        ["deleteMath/targets"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "deleteMath", "targets": [ "$eq" ] }""",
        ["setMathFormat/targets"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "setMathFormat", "targets": [ "$eq" ], "size": 30 }""",
        ["convertLatexText/targets"] = """{ "op": "setText", "target": "@Text", "text": "Energy $E=mc^2$ of mass" }, { "op": "convertLatexText", "targets": [ "@Text" ] }""",
        ["convertMathToText/targets"] = """{ "op": "insertMath", "target": "@Text", "latex": "E=mc^2", "as": "eq" }, { "op": "convertMathToText", "targets": [ "$eq" ] }""",
        ["compressImages/scope"] = """{ "op": "cropImage", "target": "@Photo", "crop": { "left": 0.1 } }, { "op": "compressImages", "targetPpi": 150, "deleteCroppedAreas": true, "scope": [ "@Photo" ] }""",
        ["deleteLayout/reassignTo"] = """{ "op": "addLayout", "master": "@M", "type": "blank", "name": "Extra", "as": "l" }, { "op": "deleteLayout", "layout": "@L", "reassignTo": "$l" }""",
        ["deleteMaster/reassignTo"] = """{ "op": "deleteMaster", "master": "@M", "reassignTo": "@M2" }""",
        ["deleteParagraph/targets"] = """{ "op": "deleteParagraph", "targets": [ "@Text/text/para:0" ] }""",
        ["duplicateShape/toParent"] = """{ "op": "duplicateShape", "target": "@A", "toParent": "@S2" }""",
        ["embedLinkedImages/scope"] = """{ "op": "setImageLink", "target": "@Photo", "link": "cat.png" }, { "op": "embedLinkedImages", "scope": [ "@Photo" ] }""",
        ["fitText/targets"] = """{ "op": "fitText", "targets": [ "@Text" ] }""",
        ["formatText/targets"] = """{ "op": "formatText", "targets": [ "@Text/text", "@Table/cell:r0c0/text" ], "format": { "bold": true } }""",
        ["highlightText/target"] = """{ "op": "highlightText", "find": "a", "color": "#FFFF00", "target": "@Text" }""",
        ["highlightText/targets"] = """{ "op": "highlightText", "find": "a", "color": "#FFFF00", "targets": [ "@Text" ] }""",
        ["importSlides/section"] = """{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "slide:256" ], "targetMaster": "@M", "section": "section:1" }""",
        ["materializeFormatting/targets"] = """{ "op": "materializeFormatting", "targets": [ "@Text" ] }""",
        ["mergeCells/from"] = """{ "op": "mergeCells", "target": "@Table", "from": "@Table/cell:r0c0", "to": "@Table/cell:r1c1" }""",
        ["mirrorForRtl/slides"] = """{ "op": "mirrorForRtl", "targetLanguage": "ar", "slides": [ "@S1" ], "keepUnmirrored": [ "@A" ] }""",
        ["moveAnimation/after"] = """@fade{ "op": "moveAnimation", "effect": "@S1/timing/main/effect:0", "after": "@S1/timing/main/effect:1" }""",
        ["moveAnimation/before"] = """@fade{ "op": "moveAnimation", "effect": "@S1/timing/main/effect:1", "before": "@S1/timing/main/effect:0" }""",
        ["normalizeRuns/target"] = """{ "op": "formatText", "target": "@Text/text@0..1", "normalize": false, "format": { "language": "fr-FR" } }, { "op": "normalizeRuns", "ignore": [ "language" ], "target": "@Text" }""",
        ["normalizeRuns/targets"] = """{ "op": "formatText", "target": "@Text/text@0..1", "normalize": false, "format": { "language": "fr-FR" } }, { "op": "normalizeRuns", "ignore": [ "language" ], "targets": [ "@Text" ] }""",
        ["pseudoLocalize/targets"] = """{ "op": "pseudoLocalize", "asNewDeck": false, "targets": [ "@S2", "@Text" ] }""",
        ["refreshSvgFallbacks/scope"] = """{ "op": "refreshSvgFallbacks", "scope": [ "@Photo" ] }""",
        ["removeAnimation/expectTarget"] = """@fade{ "op": "removeAnimation", "target": "@S1/timing/main/effect:0", "expectTarget": "@A" }""",
        ["removeRedundantFormatting/target"] = """{ "op": "removeRedundantFormatting", "target": "@Text" }""",
        ["removeRedundantFormatting/targets"] = """{ "op": "removeRedundantFormatting", "targets": [ "@Text" ] }""",
        ["removeTransition/slides"] = """{ "op": "setTransition", "slides": [ "@S1" ], "kind": "fade" }, { "op": "removeTransition", "slides": [ "@S1" ] }""",
        ["replaceFont/target"] = """{ "op": "formatText", "target": "@Text/text", "format": { "font": "Old One" } }, { "op": "replaceFont", "from": "Old One", "to": "New One", "target": "@Text" }""",
        ["replaceFont/targets"] = """{ "op": "formatText", "target": "@Text/text", "format": { "font": "Old One" } }, { "op": "replaceFont", "from": "Old One", "to": "New One", "targets": [ "@Text" ] }""",
        ["replaceText/target"] = """{ "op": "replaceText", "find": "a", "replace": "b", "target": "@Text" }""",
        ["replaceText/targets"] = """{ "op": "replaceText", "find": "a", "replace": "b", "targets": [ "@Text" ] }""",
        ["setAnimation/bookmark"] = """{ "op": "setMediaBookmarks", "target": "@Film", "bookmarks": [ { "name": "Start", "time": 0 } ] }, { "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance", "trigger": { "onBookmark": { "media": "@Film", "name": "Start" } } }""",
        ["setAnimation/trigger"] = """{ "op": "setAnimation", "target": "@A", "effect": "fade", "class": "entrance", "trigger": { "onShapeClick": "@B" } }""",
        ["setBullets/targets"] = """{ "op": "setBullets", "targets": [ "@Text" ], "bullet": { "kind": "number" } }""",
        ["setChartData/tableRef"] = """@numbers{ "op": "setChartData", "target": "@Graph", "tableRef": "@Table", "removeExtraSeries": true }""",
        ["setCellFormat/targets"] = """{ "op": "setCellFormat", "targets": [ "@Table/cell:r0c0" ], "format": { "fill": "accent1" } }""",
        ["setHeaderFooter/slides"] = """{ "op": "setHeaderFooter", "scope": "slides", "slides": [ "@S1" ], "footer": { "text": "Contoso" } }""",
        ["setHyperlink/slide"] = """{ "op": "setHyperlink", "target": "@A", "event": "click", "link": { "action": "slide", "slide": "@S2" } }""",
        ["setLanguage/targets"] = """{ "op": "setLanguage", "targets": [ "@Text" ], "language": "de-DE" }""",
        ["setMotionPath/effect"] = """{ "op": "setMotionPath", "target": "@A", "path": { "preset": "line", "direction": "down" }, "trigger": { "onShapeClick": "@B" } }, { "op": "setMotionPath", "target": "@A", "path": { "preset": "line", "direction": "down" } }, { "op": "setMotionPath", "effect": "@S1/timing/main/effect:0", "path": { "preset": "line", "direction": "up" } }""",
        ["setParagraphFormat/targets"] = """{ "op": "setParagraphFormat", "targets": [ "@Text" ], "format": { "alignment": "right" } }""",
        ["setText/link"] = """{ "op": "setText", "target": "@Text", "paragraphs": [ { "runs": [ { "text": "Next", "link": { "slide": "@S2" } } ] } ] }""",
        ["setThemeColors/master"] = """{ "op": "setThemeColors", "master": "@M2", "colors": { "accent1": "#123456" } }""",
        ["setThemeFonts/master"] = """{ "op": "setThemeFonts", "master": "@M2", "minor": { "latin": "Verdana" } }""",
        ["setThemeFormatStyle/master"] = """{ "op": "setThemeFormatStyle", "master": "@M2", "list": "fill", "index": 1, "value": "#123456" }""",
        ["setZoomTarget/section"] = """{ "op": "setZoomTarget", "target": "@Summary", "item": 0, "section": "section:1" }""",
        ["tagLanguages/targets"] = """{ "op": "setText", "target": "@Text", "text": "Der Umsatz ist in diesem Jahr gestiegen, und die Kosten sind nicht gewachsen." }, { "op": "tagLanguages", "targets": [ "@Text" ] }""",
        ["updateCustomShow/slides"] = """{ "op": "updateCustomShow", "showId": @show, "slides": [ "@S2" ] }""",
    };

    // The names of members that hold refs, or can.
    private static readonly HashSet<string> s_refMembers = new(StringComparer.Ordinal)
    {
        "after", "anchor", "attachTo", "basedOn", "before", "comment", "connector", "effect", "expectTarget", "firstSlide", "from", "keepUnmirrored", "keyShape", "layout", "master", "masters", "parent", "placeholder", "reassignTo", "ref", "scope",
        "scopes", "section", "sections", "shape", "slide", "slides", "source", "tableRef", "target", "targetMaster", "targets", "to", "toParent", "trigger",
    };

    // Members with one of those names that hold something else.
    private static readonly HashSet<string> s_noRefs = new(StringComparer.Ordinal)
    {
        "addSmartArt/layout", "clearAnimations/scope", "convertTextToSmartArt/layout", "cropImage/shape", "highlightText/scopes", "moveAnimation/trigger", "replaceFont/from", "replaceFont/to", "replaceText/scopes", "setAnimationTiming/trigger", "setChartLayout/layout", "setEffectBehaviors/behaviors/from", "setEffectBehaviors/behaviors/to", "setMacroSource/source",
        "setSmartArtLayout/layout", "setSmartArtNodeFormat/shape", "setWorkbookCells/anchor",
    };

    public static IEnumerable<object[]> Rows =>
        OperationRegistry.Core.Operations.Select(static descriptor => new object[] { descriptor.Name }).Concat(s_more.Keys.Select(static key => new object[] { key }));

    [TestMethod]
    [DynamicData(nameof(Rows))]
    [Timeout(TestTimeouts.Slow)] // The first row pays the start-up of the whole library.
    public void Alias_InThePlaceOfARef_GivesTheSame(string name)
    {
        Presentation plain = Load();
        JsonArray operations = Parse(DryRunSaveTests.Resolve(plain, BatchOf(name)));
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        JsonNode aliased = WithAliases(operations, aliases)!;
        string declarations = string.Concat(aliases.Select(static pair => Declaration(pair.Key, pair.Value) + ", "));

        ApplyResult expected = DryRunSaveTests.Apply(plain, declarations + Join(operations), dryRun: false);
        Presentation deck = Load();
        ApplyResult actual = DryRunSaveTests.Apply(deck, declarations + Join(aliased.AsArray()), dryRun: false);

        CollectionAssert.AreEqual(Outcome(expected), Outcome(actual), string.Join("; ", actual.Errors));
        Assert.AreEqual(DryRunSaveTests.Refused.Contains(name.Split('/')[0]) ? ApplyStatus.Rejected : ApplyStatus.Applied, actual.Status, string.Join("; ", actual.Errors));
        foreach ((string expectedPart, string actualPart) in Parts(plain).Zip(Parts(deck)))
        {
            Assert.AreEqual(expectedPart, actualPart);
        }
    }

    // An operation that reads its refs without the aliases of the batch reports that there is no such element instead.
    [TestMethod]
    [DynamicData(nameof(Rows))]
    [Timeout(TestTimeouts.Slow)]
    public void UnknownAlias_IsReportedAsOne(string name)
    {
        Presentation deck = Load();
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        JsonNode aliased = WithAliases(Parse(DryRunSaveTests.Resolve(deck, BatchOf(name))), aliases)!;
        if (aliases.Count == 0 || name == "importSlides")
        {
            // The slides of importSlides are refs of the source deck, which no alias stands for; importSlides/section has its other refs.
            return;
        }

        ApplyResult result = DryRunSaveTests.Apply(deck, Join(aliased.AsArray()), dryRun: true);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.Contains(PsaCodes.InvalidAlias, result.Errors.Select(static error => error.Code), string.Join("; ", result.Errors));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SectionNamedByItsRefAndByAnAlias_IsNamedTwice()
    {
        Presentation deck = Load();
        ApplyResult result = DryRunSaveTests.Apply(
            deck, Declaration("section:1", "s") + """, { "op": "setSummaryZoomSections", "target": "@Summary", "sections": [ "section:1", "$s" ] }""", dryRun: false);
        OpError error = result.Errors.Single();
        Assert.AreEqual((PsaCodes.ValueOutOfRange, "/ops/1/sections/1"), (error.Code, error.JsonPointer));
    }

    // Fails for a new member with the name of a ref member until a batch uses it.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryRefMember_IsInABatch()
    {
        Presentation deck = DryRunSaveTests.Load();
        var all = new SortedSet<string>(StringComparer.Ordinal);
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (OperationDescriptor descriptor in OperationRegistry.Core.Operations)
        {
            JsonElement schema = descriptor.GetSchema();
            Visit(schema, schema, null, false, descriptor.Name, [], all);
        }

        foreach (object[] row in Rows)
        {
            foreach (JsonNode? operation in Parse(DryRunSaveTests.Resolve(deck, BatchOf((string)row[0]))))
            {
                string name = operation!["op"]!.GetValue<string>();
                Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor(name, out OperationDescriptor? descriptor));
                JsonElement schema = descriptor.GetSchema();
                Visit(schema, schema, operation, true, name, [], covered);
            }
        }

        Assert.IsEmpty(all.Except(covered).Except(s_noRefs), "Add a batch with the member to s_more: " + string.Join(", ", all.Except(covered).Except(s_noRefs)));
        Assert.IsEmpty(s_noRefs.Except(all), "These members do not exist.");
    }

    // A fixed clock, because the times of comments are saved.
    private static Presentation Load()
    {
        Presentation deck = DryRunSaveTests.Load();
        deck.TimeProvider = new TestClock();
        return deck;
    }

    private static string BatchOf(string name)
    {
        return s_more.TryGetValue(name, out string? more) ? more.Replace("@fade", Fade, StringComparison.Ordinal).Replace("@numbers", Numbers, StringComparison.Ordinal) : DryRunSaveTests.Batches[name];
    }

    private static JsonArray Parse(string batch)
    {
        return JsonNode.Parse("[ " + batch + " ]")!.AsArray();
    }

    private static string Join(JsonArray operations)
    {
        return string.Join(", ", operations.Select(static operation => operation!.ToJsonString()));
    }

    private static string[] Outcome(ApplyResult result)
    {
        return
        [
            result.Status.ToString(),
            .. result.Errors.Select(static error => error.Code + " " + error.JsonPointer),
            .. result.Operations.Select(static operation => string.Join(" ", operation.Created) + "|" + string.Join(" ", operation.Changed) + "|" + string.Join(" ", operation.Deleted)),
        ];
    }

    // The parts as text. The IDs of comments, which are new in each run, are numbered.
    private static string[] Parts(Presentation deck)
    {
        byte[] package = DryRunSaveTests.Saved(deck);
        var numbers = new Dictionary<string, string>(StringComparer.Ordinal);
        return
        [
            .. ObjectDecks.PartNames(package).Select(part => part + "\n" + NewInEachRunPattern().Replace(
                Encoding.Latin1.GetString(ObjectDecks.Part(package, part)),
                match => numbers.TryGetValue(match.Value, out string? number) ? number : numbers[match.Value] = "#" + numbers.Count.ToString(CultureInfo.InvariantCulture))),
        ];
    }

    // An operation that changes nothing but a name, so that its alias stands for the element.
    private static string Declaration(string reference, string alias)
    {
        (string operation, string member) = reference.Contains("/shape:", StringComparison.Ordinal) ? ("setShapeName", "target")
            : reference[..reference.IndexOf(':', StringComparison.Ordinal)] switch
            {
                "slide" => ("setSlideName", "slides"),
                "layout" => ("renameLayout", "layout"),
                "master" => ("renameTheme", "master"),
                _ => ("renameSection", "section"),
            };
        string value = member == "slides" ? "[ \"" + reference + "\" ]" : "\"" + reference + "\"";
        return "{ \"op\": \"" + operation + "\", \"" + member + "\": " + value + ", \"name\": \"" + alias + "\", \"as\": \"" + alias + "\" }";
    }

    private static JsonNode? WithAliases(JsonNode? node, Dictionary<string, string> aliases)
    {
        switch (node)
        {
            case JsonObject members:
                return new JsonObject(members.Select(member => KeyValuePair.Create(member.Key, WithAliases(member.Value, aliases))));
            case JsonArray items:
                return new JsonArray([.. items.Select(item => WithAliases(item, aliases))]);
            case JsonValue value when value.TryGetValue(out string? text) && ElementPattern().Match(text) is { Success: true } match:
                if (!aliases.TryGetValue(match.Value, out string? alias))
                {
                    alias = "r" + aliases.Count.ToString(CultureInfo.InvariantCulture);
                    aliases.Add(match.Value, alias);
                }

                return "$" + alias + text[match.Length..];
            default:
                return node?.DeepClone();
        }
    }

    // Collects the ref members of a schema, or those that an instance has with a ref in them. A shared definition counts once, however many operations use it.
    private static void Visit(JsonElement root, JsonElement schema, JsonNode? instance, bool hasInstance, string path, HashSet<string> open, ISet<string> found)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (schema.TryGetProperty("$ref", out JsonElement reference))
        {
            string name = reference.GetString()![(reference.GetString()!.LastIndexOf('/') + 1)..];
            if (open.Contains(name) || !root.TryGetProperty("$defs", out JsonElement definitions) || !definitions.TryGetProperty(name, out JsonElement definition))
            {
                return;
            }

            if (IsRefMember(path, definition))
            {
                Add(path);
            }

            Visit(root, definition, instance, hasInstance, name, [.. open, name], found);
            return;
        }

        if (IsRefMember(path, schema))
        {
            Add(path);
        }

        foreach (string group in new[] { "anyOf", "oneOf" })
        {
            if (schema.TryGetProperty(group, out JsonElement choices))
            {
                foreach (JsonElement choice in choices.EnumerateArray())
                {
                    Visit(root, choice, instance, hasInstance, path, open, found);
                }
            }
        }

        if (schema.TryGetProperty("items", out JsonElement item))
        {
            foreach (JsonNode? one in hasInstance ? instance as JsonArray ?? [] : [null])
            {
                Visit(root, item, one, hasInstance, path, open, found);
            }
        }

        if (schema.TryGetProperty("properties", out JsonElement properties))
        {
            foreach (JsonProperty property in properties.EnumerateObject())
            {
                JsonNode? value = (instance as JsonObject)?[property.Name];
                if (!hasInstance || value is not null)
                {
                    Visit(root, property.Value, value, hasInstance, path + "/" + property.Name, open, found);
                }
            }
        }

        void Add(string member)
        {
            if (!hasInstance || (instance is not null && RefPattern().IsMatch(instance.ToJsonString())))
            {
                _ = found.Add(member);
            }
        }
    }

    // A member that takes any text, or anything.
    private static bool IsRefMember(string path, JsonElement schema)
    {
        return path.Contains('/', StringComparison.Ordinal)
            && s_refMembers.Contains(path[(path.LastIndexOf('/') + 1)..])
            && !schema.TryGetProperty("enum", out _)
            && (schema.TryGetProperty("type", out JsonElement type)
                ? type.ValueKind == JsonValueKind.String ? type.ValueEquals("string") : type.EnumerateArray().Any(static one => one.ValueEquals("string"))
                : !schema.TryGetProperty("anyOf", out _) && !schema.TryGetProperty("oneOf", out _) && !schema.TryGetProperty("$ref", out _));
    }

    [GeneratedRegex("^((slide|layout|master):[0-9]+(/shape:[0-9]+)?|section:[0-9]+)(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex ElementPattern();

    [GeneratedRegex("[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}", RegexOptions.CultureInvariant)]
    private static partial Regex NewInEachRunPattern();

    [GeneratedRegex("\"(\\$|slide:|layout:|master:|section:)", RegexOptions.CultureInvariant)]
    private static partial Regex RefPattern();
}
