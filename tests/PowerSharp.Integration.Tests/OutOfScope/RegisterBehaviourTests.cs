// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.OutOfScope;

/// <summary>
/// The register behaviour suite (T37.01.05, TR-CMP-003, FR-CMP-002, FR-CMP-003, FR-CMP-011, FR-CMP-090, FR-CMP-091): every item of the out-of-scope register
/// that has runtime behaviour is driven through the public entry points, and the exceptions, codes, messages and alternatives are asserted against what
/// <c>docs/out-of-scope/register.json</c> says.
/// </summary>
/// <remarks>
/// <para>
/// <b>Data-driven.</b> The expectations are computed from the register file itself (read with <see cref="JsonDocument"/> from the repository root), never from the
/// generated table of the library, which this project cannot see (no assembly grants it internals). Every item that names request keys is run through every
/// route that applies to its kind, so a new item or a new key of the register file is covered by the next run without a change here. An item whose behaviour
/// is not reachable yet ends as inconclusive with the chapter that delivers the route, and a register value the suite does not know (an exception type,
/// an operation code) fails it, so a change of the register cannot pass unnoticed.
/// </para>
/// <para>
/// <b>Routes.</b> API callers: <see cref="Presentation.Save(string, SaveOptions?)"/>, <see cref="Presentation.Save(Stream, DocumentFormat, SaveOptions?)"/>,
/// <see cref="Presentation.SaveAsync"/>, <see cref="Presentation.Load(Stream, LoadOptions?)"/> and <see cref="Presentation.LoadAsync"/>. Operations: the
/// <see cref="OperationEngine"/> with a typed and a JSON request, a dry run, an atomic and a partial batch. Tools: the factory
/// <see cref="OutOfScopeErrors.TryCreate"/>, which is what a tool of the AI services returns its error from.
/// </para>
/// <para>
/// <b>Stand-in operations.</b> The export and map-chart operations of the spec (<c>export_presentation</c>, the map-chart operations of chapter 16) do not exist
/// yet, so this suite registers two operations of its own, <c>exportPresentation</c> (member <c>format</c>) and <c>changeMapChart</c> (member <c>feature</c>), whose
/// validators call <see cref="OutOfScopeErrors.TryReport"/> exactly as the real ones will. They prove the path from the register through the engine to
/// the <see cref="OpError"/> of a result (pointer, index, <c>expected</c>, <c>hint</c>) and the rollback behaviour; the real operations add their own routes here
/// when they land (spec 37 open question 12).
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-CMP-003")]
[Requirement("FR-CMP-002")]
[Requirement("FR-CMP-003")]
[Requirement("FR-CMP-011")]
[Requirement("FR-CMP-090")]
[Requirement("FR-CMP-091")]
public sealed class RegisterBehaviourTests
{
    private const string FormatKind = "format";

    private const string FeatureKind = "feature";

    // The code of an out-of-scope request that the register gives no code (FR-CMP-090 asks for PSA3701 for every out-of-scope format).
    private const string DefaultOperationCode = "PSA3701";

    // The codes the format layer keeps for a refused save and a refused load when the register names none (spec 37 open question 11).
    private const string SaveFallbackCode = "PSA2102";

    private const string LoadFallbackCode = "PSA3102";

    private static readonly string[] s_knownOperationCodes = ["PSA3701", "PSA3702"];

    // Values that no item of the register has as a request key: two supported formats and a name nobody asks for.
    private static readonly string[] s_valuesOutsideTheRegister = ["pdf", "pptx", "not-in-the-register"];

    private static readonly Lazy<RegisterItem[]> s_items = new(ReadRegister, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly OperationEngine s_engine = new(new OperationRegistryBuilder().Add(new StandInModule()).Build());

    // The routes through the public API for items of kind "feature", by item id. A feature item that is not listed has no public API that reaches it yet.
    private static readonly Dictionary<string, Action> s_featureApiRoutes = new(StringComparer.Ordinal);

    // The reason a feature item has no API route yet, by item id: the chapter that delivers it.
    private static readonly Dictionary<string, string> s_pendingFeatureRoutes = new(StringComparer.Ordinal)
    {
        ["map-chart-geodata"] = "Map-chart creation and re-gridding (chapter 16, FR-CMP-008) has no public API yet, so nothing can throw FeatureNotSupportedException for live map geodata.",
    };

    // ---- the data ----

    public static IEnumerable<object[]> KeyedItems()
    {
        foreach (RegisterItem item in s_items.Value)
        {
            foreach (string key in item.RequestKeys)
            {
                yield return [item.Id, key];
            }
        }
    }

    public static IEnumerable<object[]> FormatKeys()
    {
        foreach (RegisterItem item in s_items.Value.Where(static i => i.Kind == FormatKind))
        {
            foreach (string key in item.RequestKeys)
            {
                yield return [item.Id, key];
            }
        }
    }

    public static IEnumerable<object[]> FeatureItems()
    {
        foreach (RegisterItem item in s_items.Value.Where(static i => i.Kind == FeatureKind && i.RequestKeys.Count > 0))
        {
            yield return [item.Id];
        }
    }

    public static IEnumerable<object[]> ItemsWithoutKeys()
    {
        foreach (RegisterItem item in s_items.Value.Where(static i => i.RequestKeys.Count == 0))
        {
            yield return [item.Id];
        }
    }

    public static string CaseName(MethodInfo method, object?[]? data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return string.Join("/", data.Select(static d => Convert.ToString(d, CultureInfo.InvariantCulture))).Insert(0, method.Name + " ");
    }

    // ---- the register file itself ----

    [TestMethod]
    public void Register_ItemsWithRuntimeBehaviourUseOnlyWhatTheSuiteKnows()
    {
        Assert.IsNotEmpty(s_items.Value);
        foreach (RegisterItem item in s_items.Value)
        {
            if (item.RequestKeys.Count == 0)
            {
                continue;
            }

            Assert.IsNotNull(item.ExceptionName, item.Id + ": an item with request keys names its exception");
            Assert.IsTrue(
                item.ExceptionName is "UnsupportedFormatException" or "FeatureNotSupportedException",
                item.Id + ": the suite knows no exception named " + item.ExceptionName);
            Assert.IsTrue(item.Kind is FormatKind or FeatureKind, item.Id + ": the suite has no route for the kind " + item.Kind);
            Assert.AreEqual(
                item.Kind == FormatKind ? "UnsupportedFormatException" : "FeatureNotSupportedException",
                item.ExceptionName,
                item.Id + ": a format raises UnsupportedFormatException and a feature FeatureNotSupportedException");
            if (item.OperationCode is not null)
            {
                CollectionAssert.Contains(s_knownOperationCodes, item.OperationCode, item.Id + ": the suite knows no operation code " + item.OperationCode);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(ItemsWithoutKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Register_ItemWithoutRequestKeys_HasNoExceptionAndNoCodeAndRefusesNothing(string itemId)
    {
        RegisterItem item = Item(itemId);

        Assert.IsNull(item.ExceptionName, itemId);
        Assert.IsNull(item.OperationCode, itemId);
        Assert.IsFalse(OutOfScopeErrors.IsOutOfScope(item.Id), itemId);
        Assert.IsFalse(OutOfScopeErrors.IsOutOfScope(item.Name), itemId);
    }

    [TestMethod]
    public void Register_RequestKeysAreUniqueAndLowercase()
    {
        string[] keys = [.. s_items.Value.SelectMany(static i => i.RequestKeys)];

        Assert.HasCount(keys.Distinct(StringComparer.Ordinal).Count(), keys);
        Assert.IsTrue(keys.All(static key => key.All(static c => !char.IsUpper(c))));
    }

    // ---- API callers: formats ----

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Save_PathWithTheExtensionOfTheKey_ThrowsUnsupportedFormatWithTheRegisterTextsAndWritesNothing(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("deck." + key);
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(path));

        Assert.AreEqual(item.OperationCode ?? SaveFallbackCode, thrown.Code.ToString());
        Assert.AreEqual(
            "Cannot save 'deck." + key + "': " + item.Name + " is out of scope (" + item.Reason + ")" + item.AlternativesAfterPeriod,
            thrown.Message);
        Assert.IsFalse(File.Exists(path));
        Assert.AreEqual(0, Directory.GetFileSystemEntries(directory.Path).Length, "no temporary file is left behind");
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Save_PathWithTheExtensionInUpperCase_IsRefusedTheSameWay(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var directory = new TestTempDirectory();
        string path = directory.GetPath("DECK." + key.ToUpperInvariant());
        using var presentation = Presentation.Create();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(path));

        Assert.AreEqual(item.OperationCode ?? SaveFallbackCode, thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, item.Name + " is out of scope");
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
        Assert.AreEqual(0, Directory.GetFileSystemEntries(directory.Path).Length);
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Save_PathWithTheExtensionOverAnExistingFile_LeavesTheFileUnchanged(string itemId, string key)
    {
        _ = Item(itemId);
        using var directory = new TestTempDirectory();
        string existing = directory.WriteAllText("deck." + key, "old");
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(existing));

        Assert.AreEqual("old", File.ReadAllText(existing));
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Save_FormatOfTheKey_ThrowsUnsupportedFormatWithTheAlternativesAndWritesNothing(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        if (!Enum.TryParse(key, ignoreCase: true, out DocumentFormat format))
        {
            // No DocumentFormat member at all (FR-CMP-002: there is no SWF format): only a path can ask for it, which the tests above cover.
            Assert.IsFalse(Enum.GetNames<DocumentFormat>().Any(name => name.Contains(key, StringComparison.OrdinalIgnoreCase)), itemId);
            return;
        }

        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(() => presentation.Save(stream, format));

        Assert.AreEqual(SaveFallbackCode, thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, item.Name + " is out of scope");
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public async Task SaveAsync_FormatOfTheKey_ThrowsUnsupportedFormatWithTheAlternatives(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        if (!Enum.TryParse(key, ignoreCase: true, out DocumentFormat format))
        {
            return;
        }

        using var presentation = Presentation.Create();
        using var stream = new MemoryStream();

        UnsupportedFormatException thrown = await Assert.ThrowsExactlyAsync<UnsupportedFormatException>(
            async () => await presentation.SaveAsync(stream, format));

        Assert.AreEqual(SaveFallbackCode, thrown.Code.ToString());
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Load_FormatOfTheKey_ThrowsUnsupportedFormatWithTheAlternatives(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        if (!Enum.TryParse(key, ignoreCase: true, out DocumentFormat format))
        {
            return;
        }

        // FR-CMP-003: loading a PowerPoint 95 file raises UnsupportedFormatException unless the P3 reader of chapter 22 is present; the test changes with that reader.
        using var stream = new MemoryStream([1, 2, 3]);

        UnsupportedFormatException thrown = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Presentation.Load(stream, new LoadOptions { Format = format }));

        Assert.AreEqual(LoadFallbackCode, thrown.Code.ToString());
        StringAssert.Contains(thrown.Message, "out of scope");
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public async Task LoadAsync_FormatOfTheKey_ThrowsUnsupportedFormatWithTheAlternatives(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        if (!Enum.TryParse(key, ignoreCase: true, out DocumentFormat format))
        {
            return;
        }

        using var stream = new MemoryStream([1, 2, 3]);

        UnsupportedFormatException thrown = await Assert.ThrowsExactlyAsync<UnsupportedFormatException>(
            async () => await Presentation.LoadAsync(stream, new LoadOptions { Format = format }));

        Assert.AreEqual(LoadFallbackCode, thrown.Code.ToString());
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
    }

    [TestMethod]
    [DynamicData(nameof(FormatKeys), DynamicDataDisplayName = nameof(CaseName))]
    public void Load_PathWithTheExtensionOfTheKey_ThrowsUnsupportedFormat(string itemId, string key)
    {
        // FR-CMP-002 covers saving only; loading such a path keeps the generic refusal of the format layer (spec 37 open question 11), which is still an UnsupportedFormatException.
        _ = Item(itemId);
        using var directory = new TestTempDirectory();
        string path = directory.WriteAllBytes("deck." + key, [1, 2, 3]);

        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => Presentation.Load(path));
    }

    // ---- API callers: features ----

    [TestMethod]
    [DynamicData(nameof(FeatureItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Api_FeatureItem_ThrowsFeatureNotSupportedWithTheAlternatives(string itemId)
    {
        RegisterItem item = Item(itemId);
        if (!s_featureApiRoutes.TryGetValue(itemId, out Action? route))
        {
            Assert.Inconclusive(s_pendingFeatureRoutes.TryGetValue(itemId, out string? pending)
                ? pending
                : "The feature item '" + itemId + "' has no route in this suite: add its public entry point to s_featureApiRoutes.");
            return;
        }

        FeatureNotSupportedException thrown = Assert.ThrowsExactly<FeatureNotSupportedException>(route);

        Assert.AreEqual(item.OperationCode ?? DefaultOperationCode, thrown.Code.ToString());
        StringAssert.EndsWith(thrown.Message, item.AlternativesAfterPeriod);
    }

    // ---- operations: the engine ----

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_TypedRequest_RejectsWithTheRegisterCodeMessageHintAndExpected(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();
        long before = deck.Version;

        ApplyResult result = s_engine.Apply(deck, [StandIn(item, key, "ask")]);

        AssertRejected(item, key, result, 0, "ask", deck, before);
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_JsonRequest_RejectsWithTheSameError(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();
        long before = deck.Version;
        string json = "{\"ops\":[{\"op\":\"" + item.StandInOperation + "\",\"id\":\"ask\",\"" + item.StandInMember + "\":" + JsonSerializer.Serialize(key) + "}]}";

        ApplyResult result = s_engine.ApplyJson(deck, json);

        AssertRejected(item, key, result, 0, "ask", deck, before);
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_KeyInUpperCase_IsRefusedAndFoundKeepsTheRequestText(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        string upper = key.ToUpperInvariant();
        using var deck = Presentation.Create();

        ApplyResult result = s_engine.Apply(deck, [StandIn(item, upper, null)]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual(item.ExpectedOperationCode, error.Code);
        Assert.AreEqual(upper, error.Found);
        CollectionAssert.AreEqual(item.AlternativeIds, error.Expected.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_DryRun_ReportsTheSameErrorAndChangesNothing(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();
        long before = deck.Version;

        ApplyResult result = s_engine.Apply(deck, [StandIn(item, key, "ask")], new ApplyOptions(DryRun: true));

        Assert.IsTrue(result.IsDryRun);
        AssertRejected(item, key, result, 0, "ask", deck, before);
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_AtomicBatch_RejectsAtTheOperationThatAsksAndSkipsTheRest(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();
        long before = deck.Version;

        ApplyResult result = s_engine.Apply(deck, [StandInSupported(item), StandIn(item, key, "ask"), StandInSupported(item)]);

        AssertRejected(item, key, result, 1, "ask", deck, before);
        Assert.AreEqual(OperationStatus.Failed, result.Operations[1].Status);
        Assert.AreEqual(OperationStatus.Skipped, result.Operations[2].Status);
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_NonAtomicBatch_IsPartialAndTheRefusalKeepsItsPointer(string itemId, string key)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();

        ApplyResult result = s_engine.Apply(deck, [StandInSupported(item), StandIn(item, key, "ask")], new ApplyOptions(Atomic: false));

        Assert.AreEqual(ApplyStatus.Partial, result.Status);
        Assert.AreEqual(OperationStatus.Applied, result.Operations[0].Status);
        Assert.AreEqual(OperationStatus.Failed, result.Operations[1].Status);
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual(item.ExpectedOperationCode, error.Code);
        Assert.AreEqual(1, error.OperationIndex);
        Assert.AreEqual("/ops/1" + item.StandInPointer, error.JsonPointer);
    }

    [TestMethod]
    [DynamicData(nameof(ItemsWithStandInValues), DynamicDataDisplayName = nameof(CaseName))]
    public void Operations_ValueOutsideTheRegister_IsNotRefusedByTheRegister(string itemId, string value)
    {
        RegisterItem item = Item(itemId);
        using var deck = Presentation.Create();

        ApplyResult result = s_engine.Apply(deck, [StandIn(item, value, "ask")]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, value);
        Assert.IsEmpty(result.Errors, value);
    }

    public static IEnumerable<object[]> ItemsWithStandInValues()
    {
        // pdf and pptx are supported formats; a feature key with a different name is not the item's key.
        foreach (RegisterItem item in s_items.Value.Where(static i => i.RequestKeys.Count > 0))
        {
            foreach (string value in s_valuesOutsideTheRegister.Where(value => !item.RequestKeys.Contains(value)))
            {
                yield return [item.Id, value];
            }
        }
    }

    // ---- tools: the error factory ----

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Tools_Factory_MakesTheOpErrorWithTheRegisterCodeMessageHintAndExpected(string itemId, string key)
    {
        RegisterItem item = Item(itemId);

        Assert.IsTrue(OutOfScopeErrors.TryCreate(key, item.StandInPointer, out OpError? error, target: "slide:257"));

        AssertError(item, key, error, null, null, item.StandInPointer);
        Assert.AreEqual("slide:257", error.Target);
        Assert.AreEqual(item.ExpectedOperationCode + " at " + item.StandInPointer + ": " + item.ExpectedMessage, error.ToString());
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Tools_Factory_OperationOfABatch_CarriesItsIndexAndId(string itemId, string key)
    {
        RegisterItem item = Item(itemId);

        Assert.IsTrue(OutOfScopeErrors.TryCreate(key.ToUpperInvariant(), "/ops/2" + item.StandInPointer, out OpError? error, 2, "ask"));

        Assert.AreEqual(item.ExpectedOperationCode, error.Code);
        Assert.AreEqual(2, error.OperationIndex);
        Assert.AreEqual("ask", error.OperationId);
        Assert.AreEqual(key.ToUpperInvariant(), error.Found);
        CollectionAssert.AreEqual(item.AlternativeIds, error.Expected.ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(KeyedItems), DynamicDataDisplayName = nameof(CaseName))]
    public void Tools_Lookups_AnswerFromTheRegister(string itemId, string key)
    {
        RegisterItem item = Item(itemId);

        Assert.IsTrue(OutOfScopeErrors.IsOutOfScope(key));
        Assert.IsTrue(OutOfScopeErrors.IsOutOfScope(key.ToUpperInvariant()));
        CollectionAssert.AreEqual(item.AlternativeIds, OutOfScopeErrors.AlternativeIds(key).ToArray());
    }

    [TestMethod]
    public void Tools_ValueOutsideTheRegister_MakesNoError()
    {
        foreach (string value in new[] { "pdf", "pptx", "html5", string.Empty, ".swf" })
        {
            Assert.IsFalse(OutOfScopeErrors.TryCreate(value, "/format", out OpError? error), value);
            Assert.IsNull(error, value);
        }

        Assert.IsFalse(OutOfScopeErrors.TryCreate(null, "/format", out OpError? none));
        Assert.IsNull(none);
    }

    [TestMethod]
    public void Tools_AiServices_HavePublicToolsToDrive()
    {
        // The tools of the AI services (chapter 39) and the agent hosts (chapter 40) have no public types yet, so no tool can be called and the factory above is
        // the contract they will use. When a tool that takes a format or a feature arrives, drive it here with every key of KeyedItems and assert the same
        // OpError as Tools_Factory_MakesTheOpErrorWithTheRegisterCodeMessageHintAndExpected.
        string[] assemblies = ["PowerSharp.Ai", "PowerSharp.Agents"];
        int exported = assemblies.Sum(static name => Assembly.Load(name).GetExportedTypes().Length);

        Assert.Inconclusive(exported == 0
            ? "No AI tool exists yet: the AI services arrive with chapter 39 (E39) and the agent hosts with chapter 40. The OutOfScopeErrors factory is the route they call."
            : "The AI assemblies now export types (" + exported.ToString(CultureInfo.InvariantCulture) + "): if one is a tool that takes a format or a feature, add its route to this suite (TR-CMP-003).");
    }

    // ---- assertions ----

    private static void AssertRejected(RegisterItem item, string key, ApplyResult result, int index, string operationId, Presentation deck, long versionBefore)
    {
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.IsFalse(result.Succeeded);
        OpError error = Assert.ContainsSingle(result.Errors);
        AssertError(item, key, error, index, operationId, "/ops/" + index.ToString(CultureInfo.InvariantCulture) + item.StandInPointer);
        Assert.AreEqual(OperationStatus.Failed, result.Operations[index].Status);
        Assert.AreEqual(versionBefore, deck.Version, "a refused request leaves the deck and its version as they were");
        Assert.AreEqual(versionBefore, result.VersionAfter);
    }

    private static void AssertError(RegisterItem item, string key, OpError error, int? index, string? operationId, string pointer)
    {
        Assert.AreEqual(item.ExpectedOperationCode, error.Code);
        Assert.AreEqual(index, error.OperationIndex);
        Assert.AreEqual(operationId, error.OperationId);
        Assert.AreEqual(pointer, error.JsonPointer);
        Assert.AreEqual(item.ExpectedMessage, error.Message);
        CollectionAssert.AreEqual(item.AlternativeIds, error.Expected.ToArray(), "expected lists the identifiers of the register's alternatives");
        Assert.AreEqual(key, error.Found);
        if (item.Alternatives.Count > 0)
        {
            Assert.AreEqual(item.AlternativesSentence, error.Hint, "hint names the register's alternatives");
        }
    }

    // ---- the stand-in operations ----

    private static DeckOperation StandIn(RegisterItem item, string value, string? id)
    {
        return item.Kind == FormatKind
            ? new ExportPresentationOperation { Format = value, Id = id }
            : new ChangeMapChartOperation { Feature = value, Id = id };
    }

    // A request of the same operation that the register does not refuse.
    private static DeckOperation StandInSupported(RegisterItem item)
    {
        return StandIn(item, "pdf", null);
    }

    // ---- reading the register ----

    private static RegisterItem Item(string id)
    {
        return s_items.Value.Single(i => i.Id == id);
    }

    private static RegisterItem[] ReadRegister()
    {
        string path = Path.Combine(FindRepositoryRoot(), "docs", "out-of-scope", "register.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var items = new List<RegisterItem>();
        foreach (JsonElement json in document.RootElement.GetProperty("items").EnumerateArray())
        {
            JsonElement behaviour = json.GetProperty("behaviour");
            items.Add(new RegisterItem(
                json.GetProperty("id").GetString()!,
                json.GetProperty("item").GetString()!,
                json.GetProperty("kind").GetString()!,
                json.GetProperty("reason").GetString()!,
                Optional(behaviour, "exception"),
                Optional(behaviour, "operationErrorCode"),
                [.. json.GetProperty("alternatives").EnumerateArray().Select(static a => new Alternative(a.GetProperty("id").GetString()!, a.GetProperty("text").GetString()!))],
                [.. json.GetProperty("requestKeys").EnumerateArray().Select(static k => k.GetString()!)]));
        }

        return [.. items];
    }

    private static string? Optional(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("No directory above '" + AppContext.BaseDirectory + "' holds PowerSharp.slnx: run the tests from a checkout of the repository.");
    }

    private sealed record Alternative(string Id, string Text);

    private sealed record RegisterItem(
        string Id,
        string Name,
        string Kind,
        string Reason,
        string? ExceptionName,
        string? OperationCode,
        IReadOnlyList<Alternative> Alternatives,
        IReadOnlyList<string> RequestKeys)
    {
        public string ExpectedOperationCode => OperationCode ?? DefaultOperationCode;

        public string[] AlternativeIds => [.. Alternatives.Select(static a => a.Id)];

        // "Alternatives: HTML5 export with animations and transitions; animated GIF and frame sequences; PDF." (the texts joined with "; ", no final period of their own).
        public string AlternativesSentence => Alternatives.Count == 0
            ? string.Empty
            : "Alternatives: " + string.Join("; ", Alternatives.Select(static a => a.Text)).TrimEnd('.', ' ') + ".";

        // The end of the message of an exception: ". " and the sentence, or just "." when the item has no alternatives.
        public string AlternativesAfterPeriod => Alternatives.Count == 0 ? "." : ". " + AlternativesSentence;

        // The message of an operation error: the catalog text of the code, then the item and its reason.
        public string ExpectedMessage => PsaCodes.Get(ExpectedOperationCode).MessageTemplate + " " + Name + " is out of scope: " + Reason.TrimEnd('.', ' ') + ".";

        public string StandInOperation => Kind == FormatKind ? "exportPresentation" : "changeMapChart";

        public string StandInMember => Kind == FormatKind ? "format" : "feature";

        public string StandInPointer => "/" + StandInMember;
    }
}

// ---- the stand-in module ----

// Stand-ins for export_presentation and the map-chart operations, which the library does not have yet: the validators do what theirs will.
internal sealed record ExportPresentationOperation() : DeckOperation("exportPresentation")
{
    public string Format { get; init; } = string.Empty;
}

internal sealed record ChangeMapChartOperation() : DeckOperation("changeMapChart")
{
    public string Feature { get; init; } = string.Empty;
}

internal sealed class StandInModule : IOperationModule
{
    private const string Common = "\"op\": { \"type\": \"string\" }, \"id\": { \"type\": \"string\" }, \"as\": { \"type\": \"string\" }";

    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<ExportPresentationOperation>(
            "exportPresentation",
            "Export",
            OperationFlags.ReadOnly,
            StandInJsonContext.Default.ExportPresentationOperation,
            static () => Schema("format"),
            static (operation, context) => OutOfScopeErrors.TryReport(context, operation.Format, "/format"),
            static (_, _) => { }),
        new OperationDescriptor<ChangeMapChartOperation>(
            "changeMapChart",
            "Charts",
            OperationFlags.ReadOnly,
            StandInJsonContext.Default.ChangeMapChartOperation,
            static () => Schema("feature"),
            static (operation, context) => OutOfScopeErrors.TryReport(context, operation.Feature, "/feature"),
            static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Integration.Tests.OutOfScope";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema(string member)
    {
        return JsonElement.Parse(
            "{ \"type\": \"object\", \"additionalProperties\": false, \"required\": [\"op\", \"" + member + "\"], \"properties\": { " + Common + ", \"" + member + "\": { \"type\": \"string\" } } }");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ExportPresentationOperation))]
[JsonSerializable(typeof(ChangeMapChartOperation))]
internal sealed partial class StandInJsonContext : JsonSerializerContext;
