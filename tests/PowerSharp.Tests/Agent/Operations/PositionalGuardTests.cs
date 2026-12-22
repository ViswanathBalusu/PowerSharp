// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.ProbeEngine;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The <c>expectText</c> and <c>expectValue</c> guards (T38.11.02, FR-AIX-033, spec 38 section 6.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-033")]
public sealed class PositionalGuardTests
{
    [TestMethod]
    [DataRow(null, "Revenue 2025", true)]
    [DataRow("Revenue 2025", "Revenue 2025", true)]
    [DataRow("Reven", "Revenue 2025", true)]
    [DataRow("revenue", "Revenue 2025", false)]
    [DataRow("Revenue 2025!", "Revenue 2025", false)]
    [DataRow("2025", "Revenue 2025", false)]
    [DataRow("", "", true)]
    [DataRow("", "Revenue", false)]
    [DataRow("e\u0301", "\u00e9", false)]
    public void CheckExpectText_PassesForTheWholeTextOrItsBeginning(string? guard, string actual, bool passes)
    {
        using Presentation deck = Deck();
        var context = new ValidationContext(deck, 2);

        Assert.AreEqual(passes, context.CheckExpectText(guard, actual, "/expectText", "slide:1"));
        Assert.HasCount(passes ? 0 : 1, context.Errors);
        if (!passes)
        {
            ValidationError error = context.Errors[0];
            Assert.AreEqual("PSA3802", error.Code);
            Assert.AreEqual("/ops/2/expectText", error.JsonPointer);
            Assert.AreEqual("slide:1", error.Target);
            Assert.AreEqual(error.Found, actual);
            Assert.AreEqual(guard, error.Expected![0]);
        }
    }

    [TestMethod]
    public void CheckExpectText_LongText_IsCutWithoutSplittingACharacter()
    {
        using Presentation deck = Deck();
        var context = new ValidationContext(deck, 0);

        _ = context.CheckExpectText("x", new string('a', 999) + "\U0001F600" + new string('b', 500), "/expectText", null);

        Assert.AreEqual(new string('a', 999) + "\u2026", context.Errors[0].Found);
        Assert.DoesNotContain("aaa", context.Errors[0].Message, "The message does not quote document text.");
    }

    [TestMethod]
    public void CheckExpectText_OfATextRef_UsesTheTextTheRefAddresses()
    {
        using Presentation deck = Deck();
        PowerSharp.RichText.TextBody body = ShapeOf(deck).EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("First words");
        _ = body.AddParagraph().AppendRun("Second");
        OperationEngine engine = Create(
            static (_, _) => { },
            static (operation, context) =>
            {
                if (context.TryResolveText(operation.Target!, "/target", out TextRefTarget? text))
                {
                    _ = context.CheckExpectText(operation.ExpectText, text, "/expectText", operation.Target);
                }
            });
        string second = ShapeRef(deck) + "/text/para:1";

        ApplyResult good = engine.Apply(deck, [new ProbeOperation { Target = second, ExpectText = "Sec" }]);
        ApplyResult bad = engine.Apply(deck, [new ProbeOperation { Target = second, ExpectText = "First" }]);

        Assert.AreEqual(ApplyStatus.Applied, good.Status, string.Join("|", good.Errors));
        OpError error = Assert.ContainsSingle(bad.Errors);
        Assert.AreEqual("PSA3802", error.Code);
        Assert.AreEqual("Second", error.Found);
    }

    [TestMethod]
    [DataRow("null", "null", true)]
    [DataRow("0", "null", false)]
    [DataRow("null", "0", false)]
    [DataRow("12.5", "12.5", true)]
    [DataRow("0.3333333333", "0.33333333333333331", true)]
    [DataRow("12.5", "12.6", false)]
    [DataRow("\"a\"", "\"a\"", true)]
    [DataRow("\"a\"", "\"ab\"", false)]
    [DataRow("\"1\"", "1", false)]
    [DataRow("true", "true", true)]
    [DataRow("true", "false", false)]
    public void ApplyJson_ExpectValue_ComparesKindAndValue(string guard, string actual, bool passes)
    {
        using Presentation deck = Deck();
        using var document = JsonDocument.Parse(actual);
        JsonElement value = document.RootElement;
        GuardValue held = value.ValueKind switch
        {
            JsonValueKind.Number => GuardValue.FromNumber(value.GetDouble()),
            JsonValueKind.String => GuardValue.FromText(value.GetString()),
            JsonValueKind.Null => GuardValue.Null,
            _ => GuardValue.FromBoolean(value.GetBoolean()),
        };
        OperationEngine engine = Create(static (_, _) => { }, (operation, context) => context.CheckExpectValue(operation.ExpectValue, held, "/expectValue", null));

        ApplyResult result = engine.ApplyJson(deck, "{\"ops\":[{\"op\":\"probe\",\"expectValue\":" + guard + "}]}");
        ApplyResult unguarded = engine.ApplyJson(deck, """{"ops":[{"op":"probe"}]}""");

        Assert.AreEqual(passes ? string.Empty : "PSA3802", string.Join(",", result.Errors.Select(static e => e.Code)));
        Assert.AreEqual(ApplyStatus.Applied, unguarded.Status);
        if (!passes)
        {
            Assert.AreEqual(actual.Trim('"'), result.Errors[0].Found);
            Assert.AreEqual("/ops/0/expectValue", result.Errors[0].JsonPointer);
        }
    }

    [TestMethod]
    public void Registry_WritesAnAbsentValueGuardAsAbsentAndANullGuardAsNull()
    {
        OperationRegistry registry = Create(static (_, _) => { }).Registry;

        string absent = JsonSerializer.Serialize(new ProbeOperation(), registry.OperationTypeInfo);
        string expectsNone = JsonSerializer.Serialize(new ProbeOperation { ExpectValue = GuardValue.Null }, registry.OperationTypeInfo);

        Assert.DoesNotContain("expectValue", absent);
        Assert.Contains("\"expectValue\":null", expectsNone);
    }

    [TestMethod]
    public void GuardValue_JsonRoundTripsAndRefusesOtherKinds()
    {
        ProbeOperation operation = new() { ExpectValue = GuardValue.Null };

        string json = JsonSerializer.Serialize(operation, ProbeJsonContext.Default.ProbeOperation);
        ProbeOperation back = JsonSerializer.Deserialize("""{"expectValue":null}""", ProbeJsonContext.Default.ProbeOperation)!;
        ProbeOperation absent = JsonSerializer.Deserialize("{}", ProbeJsonContext.Default.ProbeOperation)!;
        using Presentation deck = Deck();
        ApplyResult wrong = Create(static (_, _) => { }).ApplyJson(deck, """{"ops":[{"op":"probe","expectValue":{"a":1}}]}""");

        Assert.Contains("\"expectValue\":null", json);
        Assert.AreEqual(GuardValue.Null, back.ExpectValue);
        Assert.IsNull(absent.ExpectValue);
        Assert.AreEqual("PSA3805", wrong.Errors[0].Code);
        Assert.AreEqual("/ops/0/expectValue", wrong.Errors[0].JsonPointer);
        Assert.Throws<ArgumentOutOfRangeException>(() => GuardValue.FromNumber(double.NaN));
    }
}
