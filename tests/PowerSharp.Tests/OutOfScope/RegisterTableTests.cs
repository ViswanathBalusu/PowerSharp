// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.OutOfScope;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Equations;

namespace PowerSharp.Tests.OutOfScope;

/// <summary>
/// Tests of the runtime alternatives table (T37.01.02, FR-CMP-001, FR-CMP-011): the generated table holds what <c>docs/out-of-scope/register.json</c>
/// holds, and the exceptions that refuse a request for a format of the register take their texts from it. The expectations are read from the JSON
/// file with <see cref="JsonDocument"/> and from the register's own wording, not from the generator.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CMP-001")]
[Requirement("FR-CMP-011")]
public sealed class RegisterTableTests
{
    private static readonly string[] s_swfAlternativeIds = ["html5", "gif", "pdf"];

    private const string SwfRefusal = "SWF export is out of scope. Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF.";

    // ---- the table is the JSON ----

    [TestMethod]
    public void Table_HasTheItemsOfTheRegisterFileInOrder()
    {
        using JsonDocument register = ReadRegister();
        JsonElement[] items = [.. register.RootElement.GetProperty("items").EnumerateArray()];

        Assert.AreEqual(items.Length, OutOfScopeRegister.Items.Count);
        for (int i = 0; i < items.Length; i++)
        {
            Assert.AreEqual(items[i].GetProperty("id").GetString(), OutOfScopeRegister.Items[i].Id, "item " + i);
        }
    }

    [TestMethod]
    public void Table_EveryField_EqualsTheRegisterFile()
    {
        using JsonDocument register = ReadRegister();
        JsonElement[] items = [.. register.RootElement.GetProperty("items").EnumerateArray()];

        for (int i = 0; i < items.Length; i++)
        {
            JsonElement json = items[i];
            OutOfScopeItem item = OutOfScopeRegister.Items[i];
            string id = item.Id;
            JsonElement behaviour = json.GetProperty("behaviour");

            Assert.AreEqual(json.GetProperty("item").GetString(), item.Name, id);
            Assert.AreEqual(json.GetProperty("kind").GetString(), KindName(item.Kind), id);
            Assert.AreEqual(json.GetProperty("reason").GetString(), item.Reason, id);
            Assert.AreEqual(behaviour.GetProperty("exception").GetString(), FailureName(item.Failure), id);
            Assert.AreEqual(behaviour.GetProperty("operationErrorCode").GetString(), item.OperationErrorCode, id);
            Assert.AreEqual(json.TryGetProperty("alternativeNote", out JsonElement note) ? note.GetString() : null, item.AlternativeNote, id);
            CollectionAssert.AreEqual(Strings(json.GetProperty("requestKeys")), item.RequestKeys.ToArray(), id);
            CollectionAssert.AreEqual(Strings(json.GetProperty("requirements")), item.Requirements.ToArray(), id);

            JsonElement[] alternatives = [.. json.GetProperty("alternatives").EnumerateArray()];
            Assert.AreEqual(alternatives.Length, item.Alternatives.Count, id);
            for (int a = 0; a < alternatives.Length; a++)
            {
                Assert.AreEqual(alternatives[a].GetProperty("id").GetString(), item.Alternatives[a].Id, id);
                Assert.AreEqual(alternatives[a].GetProperty("text").GetString(), item.Alternatives[a].Text, id);
                Assert.AreEqual(alternatives[a].TryGetProperty("chapter", out JsonElement chapter) ? chapter.GetString() : null, item.Alternatives[a].Chapter, id);
            }

            CollectionAssert.AreEqual(alternatives.Select(static e => e.GetProperty("id").GetString()!).ToArray(), item.AlternativeIds.ToArray(), id);
        }
    }

    [TestMethod]
    public void Table_RequestKeysAreUniqueAndLowercase()
    {
        string[] keys = [.. OutOfScopeRegister.Items.SelectMany(static item => item.RequestKeys)];

        Assert.AreEqual(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.IsTrue(keys.All(static key => key.All(static c => !char.IsUpper(c))));
    }

    [TestMethod]
    [DataRow(OutOfScopeKeys.Swf, "swf-export")]
    [DataRow(OutOfScopeKeys.PowerPoint95, "powerpoint-95-write")]
    [DataRow(OutOfScopeKeys.MapChartGeodata, "map-chart-geodata")]
    public void Keys_ResolveToTheItemsTheCodeDependsOn(string key, string expectedId)
    {
        Assert.AreEqual(expectedId, OutOfScopeRegister.Get(key).Id);
    }

    // ---- lookup ----

    [TestMethod]
    [DataRow("swf")]
    [DataRow("SWF")]
    [DataRow("Swf")]
    public void TryFind_IgnoresCase(string key)
    {
        Assert.IsTrue(OutOfScopeRegister.TryFind(key, out OutOfScopeItem? item));
        Assert.AreEqual("swf-export", item.Id);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("pptx")]
    [DataRow("swf ")]
    [DataRow(".swf")]
    public void TryFind_UnknownKey_ReturnsFalse(string? key)
    {
        Assert.IsFalse(OutOfScopeRegister.TryFind(key, out OutOfScopeItem? item));
        Assert.IsNull(item);
    }

    [TestMethod]
    public void TryFindById_FindsAnItemWithoutRequestKeys()
    {
        Assert.IsTrue(OutOfScopeRegister.TryFindById("licensing-apis", out OutOfScopeItem? item));
        Assert.AreEqual(0, item.RequestKeys.Count);
        Assert.IsFalse(OutOfScopeRegister.TryFindById("nothing", out _));
    }

    [TestMethod]
    public void Get_UnknownKey_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => OutOfScopeRegister.Get("nothing"));
    }

    // ---- texts ----

    [TestMethod]
    public void Swf_NamesHtml5GifAndPdfAsAlternatives()
    {
        OutOfScopeItem swf = OutOfScopeRegister.Get(OutOfScopeKeys.Swf);

        CollectionAssert.AreEqual(s_swfAlternativeIds, swf.AlternativeIds.ToArray());
        Assert.AreEqual("HTML5 export with animations and transitions; animated GIF and frame sequences; PDF", swf.AlternativesText);
        Assert.AreEqual("Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF.", swf.AlternativesSentence);
        Assert.AreEqual(SwfRefusal, swf.RefusalMessage("SWF export is out of scope"));
    }

    [TestMethod]
    public void RefusalMessage_ReplacesAFinalPeriodOfTheHead()
    {
        OutOfScopeItem swf = OutOfScopeRegister.Get(OutOfScopeKeys.Swf);

        Assert.AreEqual(SwfRefusal, swf.RefusalMessage("SWF export is out of scope. "));
    }

    [TestMethod]
    public void ItemWithoutAlternatives_HasNoAlternativesSentenceAndTheHeadIsTheMessage()
    {
        OutOfScopeRegister.TryFindById("licensing-apis", out OutOfScopeItem? item);

        Assert.AreEqual(string.Empty, item!.AlternativesText);
        Assert.AreEqual(string.Empty, item.AlternativesSentence);
        Assert.AreEqual("No licensing.", item.RefusalMessage("No licensing"));
        Assert.AreEqual(0, item.AlternativeIds.Count);
    }

    [TestMethod]
    public void RefusalMessage_NullHead_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => OutOfScopeRegister.Get(OutOfScopeKeys.Swf).RefusalMessage(null!));
    }

    [TestMethod]
    public void ExceptionCode_IsTheOperationErrorCodeOfTheItemOrTheFallback()
    {
        var fallback = DiagnosticCode.Parse("PSA2102");

        Assert.AreEqual("PSA3701", OutOfScopeRegister.Get(OutOfScopeKeys.Swf).ExceptionCode(fallback).ToString());
        Assert.AreEqual("PSA3702", OutOfScopeRegister.Get(OutOfScopeKeys.MapChartGeodata).ExceptionCode(fallback).ToString());
        Assert.AreEqual("PSA2102", OutOfScopeRegister.Get(OutOfScopeKeys.PowerPoint95).ExceptionCode(fallback).ToString());
    }

    [TestMethod]
    public void MapChartGeodata_FailsWithFeatureNotSupportedAndNamesCallerSuppliedGeometry()
    {
        OutOfScopeItem map = OutOfScopeRegister.Get(OutOfScopeKeys.MapChartGeodata);

        Assert.AreEqual(OutOfScopeFailure.FeatureNotSupported, map.Failure);
        StringAssert.Contains(map.RefusalMessage("The map chart needs new geodata"), "New regions need caller-supplied geometry");
    }

    // ---- the entry points use the table ----

    [TestMethod]
    public void Save_SwfPath_ThrowsUnsupportedFormatWithTheRegisterAlternatives()
    {
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("deck.swf");
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(path));

        Assert.AreEqual("PSA3701", thrown.Code.ToString());
        StringAssert.StartsWith(thrown.Message, "Cannot save 'deck.swf': SWF export is out of scope (Flash Player reached end of life on 31 December 2020");
        StringAssert.EndsWith(thrown.Message, " Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF.");
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    [DataRow("deck.SWF")]
    [DataRow("a.b.swf")]
    public void Save_SwfPathInAnyCase_IsRefused(string name)
    {
        using var directory = new TestTempDirectory();
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(directory.GetPath(name)));

        Assert.AreEqual("PSA3701", thrown.Code.ToString());
    }

    [TestMethod]
    public void Save_UnknownExtensionOutsideTheRegister_KeepsTheGenericMessage()
    {
        using var directory = new TestTempDirectory();
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(directory.GetPath("deck.flv")));

        Assert.AreEqual("PSA2102", thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, "its extension names no presentation format PowerSharp knows");
        Assert.DoesNotContain("Alternatives", thrown.Message);
    }

    [TestMethod]
    public void Load_SwfPath_KeepsTheGenericMessage()
    {
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllText("deck.swf", "x");

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(path));

        Assert.AreEqual("PSA3102", thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, "its extension names no presentation format PowerSharp knows");
    }

    [TestMethod]
    public void GetWriter_PowerPoint95_NamesPpt97AndPptxAsAlternatives()
    {
        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetWriter(DocumentFormat.Ppt95));

        Assert.AreEqual("PSA2102", thrown.Code.ToString());
        Assert.AreEqual("PowerSharp cannot write the format Ppt95: PowerPoint 95 write is out of scope. Alternatives: PPT 97\u20132003; PPTX.", thrown.Message);
    }

    [TestMethod]
    public void GetReader_PowerPoint95_NamesPpt97AndPptxAsAlternatives()
    {
        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt95));

        Assert.AreEqual("PSA3102", thrown.Code.ToString());
        Assert.AreEqual("PowerSharp cannot read the format Ppt95: PowerPoint 95 files are out of scope. Alternatives: PPT 97\u20132003; PPTX.", thrown.Message);
    }

    [TestMethod]
    public void GetReader_FormatOutsideTheRegister_KeepsTheGenericMessage()
    {
        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetReader(DocumentFormat.Unknown));

        Assert.AreEqual("PowerSharp cannot read the format Unknown: no reader is registered for it.", thrown.Message);
    }

    [TestMethod]
    public void GetWriter_FormatOutsideTheRegister_KeepsTheGenericMessage()
    {
        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => FormatTable.BuiltIn.GetWriter(DocumentFormat.Unknown));

        Assert.AreEqual("PowerSharp cannot write the format Unknown: no writer is registered for it.", thrown.Message);
    }

    // ---- helpers ----

    private static JsonDocument ReadRegister()
    {
        return JsonDocument.Parse(File.ReadAllBytes(Path.Combine(EquationTestData.RepositoryRoot(), "docs", "out-of-scope", "register.json")));
    }

    private static string[] Strings(JsonElement array)
    {
        return [.. array.EnumerateArray().Select(static e => e.ValueKind == JsonValueKind.String ? e.GetString()! : string.Empty)];
    }

    private static string KindName(OutOfScopeKind kind)
    {
        return kind switch
        {
            OutOfScopeKind.Format => "format",
            OutOfScopeKind.Feature => "feature",
            OutOfScopeKind.Api => "api",
            OutOfScopeKind.Resource => "resource",
            OutOfScopeKind.NonGoal => "nonGoal",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static string? FailureName(OutOfScopeFailure failure)
    {
        return failure switch
        {
            OutOfScopeFailure.None => null,
            OutOfScopeFailure.UnsupportedFormat => "UnsupportedFormatException",
            OutOfScopeFailure.FeatureNotSupported => "FeatureNotSupportedException",
            _ => throw new ArgumentOutOfRangeException(nameof(failure)),
        };
    }
}
