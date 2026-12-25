// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Tests.OperationLog;

/// <summary>
/// The operation log over whole sessions (T40.30.06, TR-ENH-013): 50 operations at random, recorded, written as JSON Lines, read again and replayed on the deck that the session began with, which then is
/// the same file byte for byte.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-013")]
public sealed class OperationLogSuiteTests
{
    private const int OperationsOfASession = 50;

    private static readonly string[] s_words = ["Revenue", "costs", "grew", "in", "the", "north", "über", "数据", "10%", "\"quoted\"", "<tag>", "&"];

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [Timeout(TestTimeouts.Slow)]
    public void ASession_ReplayedFromItsFile_GivesTheSameDeck(int seed)
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        int operations = Play(recorded, seed);
        string log = OperationLogJsonl.ToText(recorded.OperationLog);

        IReadOnlyList<OperationLogEntry> read = OperationLogJsonl.Parse(log);
        using Presentation deck = Load(start);
        ReplayResult result = deck.Replay(read);

        Assert.AreEqual(OperationsOfASession, operations);
        CollectionAssert.AreEqual(recorded.OperationLog.ToArray(), read.ToArray());
        Assert.IsTrue(result.Succeeded, string.Join(" | ", result.Conflicts.SelectMany(static conflict => conflict.Errors)));
        Assert.HasCount(recorded.OperationLog.Count, result.Applied);
        Assert.AreEqual(recorded.Version, deck.Version);
        CollectionAssert.AreEqual(Save(recorded), Save(deck));
    }

    [TestMethod]
    [DataRow(7)]
    [DataRow(8)]
    [Requirement("FR-ENH-261")]
    public void EveryLine_FollowsThePublishedSchema(int seed)
    {
        using Presentation deck = Load(Start());
        _ = Play(deck, seed);
        Assert.IsTrue(AgentSchemas.TryGetText("operation-log-entry", out string? schema));
        var validator = JsonSchemaValidator.Create(JsonElement.Parse(schema));

        string[] lines = OperationLogJsonl.ToText(deck.OperationLog).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.HasCount(deck.OperationLog.Count, lines);
        foreach (string line in lines)
        {
            JsonSchemaValidationResult result = validator.Validate(JsonElement.Parse(line));
            Assert.IsTrue(result.IsValid, line + "\n" + string.Join('\n', result.Violations));
        }
    }

    [TestMethod]
    [DataRow(9)]
    [Requirement("FR-ENH-262")]
    public void AnotherVersion_IsRefused_AndRebaseTellsWhatStillFits(int seed)
    {
        byte[] start = Start();
        using Presentation recorded = Load(start);
        _ = Play(recorded, seed);
        IReadOnlyList<OperationLogEntry> log = OperationLogJsonl.Parse(OperationLogJsonl.ToText(recorded.OperationLog));

        // Somebody removed the table before.
        using Presentation deck = Load(start);
        string table = ElementRef.Of(deck.Slides[0].Shapes.Shapes.OfType<Table>().Single()).ToString();
        Apply(deck, new JsonObject { ["op"] = "deleteElement", ["targets"] = new JsonArray(table) });
        long version = deck.Version;
        byte[] before = Save(deck);

        ReplayResult strict = deck.Replay(log);

        Assert.AreEqual("PSA4001", strict.Conflicts.Single().Errors.Single().Code);
        Assert.AreEqual(version, deck.Version);
        CollectionAssert.AreEqual(before, Save(deck));

        ReplayResult rebased = deck.Replay(log, new ReplayOptions { AllowRebase = true });

        // Exactly the entries with an operation on the table do not fit, and those that need what they made.
        long[] conflicts = [.. rebased.Conflicts.Select(static conflict => conflict.Entry.Sequence)];
        long[] onTable = [.. log.Where(entry => entry.OperationsJson.Contains(table + "\"", StringComparison.Ordinal)).Select(static entry => entry.Sequence)];
        Assert.IsNotEmpty(onTable, "Use another seed: the session did nothing with the table.");
        Assert.IsEmpty(onTable.Except(conflicts));
        Assert.AreEqual(log.Count, rebased.Applied.Count + rebased.Conflicts.Count);
        Assert.IsNotEmpty(rebased.Applied);
        using Presentation again = Load(Save(deck));
        Assert.HasCount(deck.Slides.Count, again.Slides);
    }

    /// <summary>Applies operations at random, each valid for the deck as it is then, in batches of one to four.</summary>
    private static int Play(Presentation deck, int seed)
    {
        var random = new Random(seed);
        int count = 0;
        while (count < OperationsOfASession)
        {
            // The operations of a batch work on different things, because each is made for the deck before the batch.
            int size = Math.Min(random.Next(1, 5), OperationsOfASession - count);
            var used = new HashSet<string>(StringComparer.Ordinal);
            var batch = new List<JsonObject>();
            while (batch.Count < size)
            {
                (string key, JsonObject operation) = Next(deck, random, count + batch.Count);
                if (used.Add(key))
                {
                    batch.Add(operation);
                }
            }

            Apply(deck, [.. batch]);
            count += size;
        }

        return count;
    }

    private static (string Key, JsonObject Operation) Next(Presentation deck, Random random, int index)
    {
        Slide slide = deck.Slides[random.Next(deck.Slides.Count)];
        string slideRef = ElementRef.Of(slide).ToString();
        AutoShape[] shapes = [.. slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is null)];
        int kind = random.Next(shapes.Length == 0 ? 4 : 13);
        switch (kind)
        {
            case 0:
                return (slideRef, new JsonObject { ["op"] = "addShape", ["parent"] = slideRef, ["kind"] = "autoShape", ["preset"] = Pick("rect", "ellipse", "roundRect"), ["bounds"] = Bounds(), ["text"] = Text(), ["name"] = "Shape " + index.ToString(CultureInfo.InvariantCulture) });
            case 1:
                return ("slides", new JsonObject { ["op"] = "addSlide", ["layout"] = new JsonObject { ["type"] = "titleOnly" }, ["placeholders"] = new JsonObject { ["title"] = Text() } });
            case 2:
                return (slideRef + "/notes", new JsonObject { ["op"] = "setNotes", ["slide"] = slideRef, ["text"] = Text() });
            case 3 when deck.Slides[0].Shapes.Shapes.OfType<Table>().FirstOrDefault() is { } table:
                return ("table", new JsonObject { ["op"] = "setCells", ["target"] = ElementRef.Of(table).ToString(), ["start"] = new JsonObject { ["row"] = random.Next(3), ["column"] = random.Next(2) }, ["values"] = new JsonArray(new JsonArray(Text())) });
            case 3:
                return Next(deck, random, index);
        }

        AutoShape shape = shapes[random.Next(shapes.Length)];
        string target = ElementRef.Of(shape).ToString();
        JsonObject operation = kind switch
        {
            4 => new JsonObject { ["op"] = "setText", ["target"] = target, ["text"] = Text() },
            5 => SetBounds(),
            6 => new JsonObject { ["op"] = "setFill", ["targets"] = new JsonArray(target), ["fill"] = Pick("accent1", "#336699", "#FFCC00") },
            7 => new JsonObject { ["op"] = "setRotation", ["target"] = target, ["degrees"] = random.Next(1, 360) },
            8 => new JsonObject { ["op"] = "setAltText", ["target"] = target, ["altText"] = Text() },
            9 => new JsonObject { ["op"] = "setZOrder", ["targets"] = new JsonArray(target), ["action"] = Pick("bringToFront", "sendToBack") },
            10 => new JsonObject { ["op"] = "formatText", ["target"] = target + "/text", ["format"] = new JsonObject { ["bold"] = random.Next(2) == 0, ["size"] = random.Next(8, 40) } },
            11 => new JsonObject { ["op"] = "setAnimation", ["target"] = target, ["effect"] = "fade", ["class"] = "entrance" },
            _ => new JsonObject { ["op"] = "deleteElement", ["targets"] = new JsonArray(target) },
        };
        return (slideRef, operation);

        string Text()
        {
            return string.Join(' ', Enumerable.Range(0, random.Next(1, 6)).Select(_ => s_words[random.Next(s_words.Length)])) + " " + index.ToString(CultureInfo.InvariantCulture);
        }

        string Pick(params string[] values)
        {
            return values[random.Next(values.Length)];
        }

        JsonObject SetBounds()
        {
            JsonObject operation = Bounds();
            operation["op"] = "setBounds";
            operation["target"] = target;
            return operation;
        }

        JsonObject Bounds()
        {
            return new JsonObject { ["x"] = random.Next(0, 8_000_000), ["y"] = random.Next(0, 4_000_000), ["width"] = random.Next(300_000, 3_000_000), ["height"] = random.Next(300_000, 2_000_000) };
        }
    }

    private static void Apply(Presentation deck, params JsonObject[] operations)
    {
        string request = new JsonObject { ["ops"] = new JsonArray([.. operations]) }.ToJsonString();
        RequestReadResult read = RequestReader.Read(request, OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, request + "\n" + string.Join(" | ", read.Errors));
        ApplyResult result = deck.Apply(read.Request.Operations, new ApplyOptions { Lint = false });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, request + "\n" + string.Join(" | ", result.Errors));
    }

    private static byte[] Start()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        _ = slide.Shapes.Shapes.AddTableFromData([["Region", "Sales"], ["North", "1"], ["South", "2"]]);
        return Save(presentation);
    }

    private static Presentation Load(byte[] file)
    {
        return Presentation.Load(new MemoryStream(file), new LoadOptions { EnableOperationLog = true });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }
}
