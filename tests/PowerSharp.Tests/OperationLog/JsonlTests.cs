// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using static PowerSharp.Tests.OperationLog.RecorderTests;

namespace PowerSharp.Tests.OperationLog;

/// <summary>The JSON Lines form of the operation log (T40.30.02, FR-ENH-261).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-261")]
public sealed class JsonlTests
{
    private const string Good = "{\"sequence\":1,\"timestamp\":\"2026-03-04T05:06:07+00:00\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[{\"op\":\"renameShape\"}]}";

    private static readonly OperationLogEntry[] s_entries =
    [
        // Text that a JSON writer could escape in another way must come back character for character.
        new(1, new DateTimeOffset(2026, 3, 4, 5, 6, 7, 89, TimeSpan.Zero), "agent:planner é <b>", 0, 1, "[{\"op\":\"renameShape\",\"target\":\"x\",\"name\":\"\\u003Cé+\\u00E9\\n\\\"\"}]"),
        new(2, new DateTimeOffset(2026, 3, 4, 5, 6, 8, TimeSpan.Zero), null, 1, 4, "[{\"op\":\"a\",\"size\":1.50e1},{\"op\":\"b\",\"items\":[null,true]}]"),
    ];

    [TestMethod]
    public void WriteAndRead_Entries_AreEqualAndTakeOneLineEach()
    {
        string text = OperationLogJsonl.ToText(s_entries);
        using var stream = new MemoryStream();
        OperationLogJsonl.Write(s_entries, stream);

        Assert.AreEqual(text, Encoding.UTF8.GetString(stream.ToArray()));
        Assert.HasCount(3, text.Split('\n'));
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"actor\":null", text, StringComparison.Ordinal);
        stream.Position = 0;
        CollectionAssert.AreEqual(s_entries, OperationLogJsonl.Read(stream).ToArray());
        CollectionAssert.AreEqual(s_entries, OperationLogJsonl.Parse(text.Replace("\n", "\r\n", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(s_entries, OperationLogJsonl.Parse(text.TrimEnd('\n')).ToArray());
        Assert.IsEmpty(OperationLogJsonl.Parse(string.Empty));
        Assert.IsEmpty(OperationLogJsonl.ToText([]));
    }

    [TestMethod]
    public void Read_ALogOfAppliedBatches_GivesTheEntriesOfThePresentation()
    {
        using var deck = Deck.Create(new TestClock());
        Presentation presentation = deck.Presentation;
        OperationEngine engine = new(new OperationRegistryBuilder().Add(new EngineTestModule()).Build());
        _ = engine.Apply(presentation, [new RenameShapeOperation { Target = deck.TitleRef, Name = "Déjà <vu>" }], new ApplyOptions { Actor = "tester" });
        Assert.IsNotEmpty(presentation.OperationLog);

        IReadOnlyList<OperationLogEntry> read = OperationLogJsonl.Parse(OperationLogJsonl.ToText(presentation.OperationLog));

        CollectionAssert.AreEqual(presentation.OperationLog.ToArray(), read.ToArray());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("{\"sequence\":1}")]
    [DataRow("{\"sequence\":0,\"timestamp\":\"2026-03-04T05:06:07Z\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[]}")]
    [DataRow("{\"sequence\":1,\"timestamp\":\"today\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[]}")]
    [DataRow("{\"sequence\":1,\"timestamp\":\"2026-03-04T05:06:07Z\",\"actor\":\"\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[]}")]
    [DataRow("{\"sequence\":1,\"timestamp\":\"2026-03-04T05:06:07Z\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[{}]}")]
    [DataRow("{\"sequence\":1,\"timestamp\":\"2026-03-04T05:06:07Z\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":null}")]
    [DataRow("{\"sequence\":1,\"sequence\":2,\"timestamp\":\"2026-03-04T05:06:07Z\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[]}")]
    [DataRow("{\"sequence\":1,\"timestamp\":\"2026-03-04T05:06:07Z\",\"versionBefore\":0,\"versionAfter\":1,\"operations\":[],\"extra\":1}")]
    public void Read_AMalformedLine_ReportsItsNumber(string line)
    {
        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => OperationLogJsonl.Parse(Good + "\n" + line + "\n" + Good + "\n"));

        Assert.AreEqual("PSA3805", exception.Code.ToString());
        Assert.AreEqual(2, exception.Location?.Line);
        Assert.Contains("Line 2 ", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("[1]")]
    [DataRow("[\n]")]
    [DataRow("nonsense")]
    public void Write_OperationsThatAreNotACompactArray_Throws(string operations)
    {
        OperationLogEntry entry = s_entries[0] with { OperationsJson = operations };

        Assert.ThrowsExactly<ArgumentException>(() => OperationLogJsonl.ToText([entry]));
    }

    [TestMethod]
    public void Schema_AcceptsEveryWrittenLineAndRejectsAWrongOne()
    {
        Assert.IsTrue(AgentSchemas.TryGetText("operation-log-entry", out string? schema));
        var validator = JsonSchemaValidator.Create(JsonElement.Parse(schema));

        foreach (string line in OperationLogJsonl.ToText(s_entries).TrimEnd('\n').Split('\n'))
        {
            Assert.IsTrue(validator.Validate(Encoding.UTF8.GetBytes(line)).IsValid, line);
        }

        Assert.IsFalse(validator.Validate(Encoding.UTF8.GetBytes(Good.Replace("\"sequence\":1", "\"sequence\":0", StringComparison.Ordinal))).IsValid);
    }
}
