// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The operation registry and its polymorphic JSON (T38.03.02, FR-AIX-130 to FR-AIX-132, FR-AIX-211): modules combine into an immutable
/// registry, the resolver modifier maps <c>op</c> to the registered types over source-generated contracts, every registration problem fails
/// the build of the registry, and an unknown name gives <c>PSA3807</c> with the three closest names.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-130")]
[Requirement("FR-AIX-131")]
[Requirement("FR-AIX-132")]
[Requirement("FR-AIX-211")]
public sealed class RegistryTests
{
    private static readonly string[] s_closestToAbcx = ["abcd", "abce", "abff"];

    // ------------------------------------------------------------------ building

    [TestMethod]
    public void Build_CombinesModulesInOrdinalNameOrder()
    {
        var text = new FakeTextModule();
        var letters = new LetterModule("Letters", LetterModule.All);

        OperationRegistry registry = new OperationRegistryBuilder().Add(text).Add(letters).Build();

        Assert.AreEqual("abcd,abce,abff,aggg,hhhh,readDeck,setTitle", string.Join(",", registry.Operations.Select(static d => d.Name)));
        Assert.AreEqual(7, registry.Count);
        CollectionAssert.AreEqual(new IOperationModule[] { text, letters }, registry.Modules.ToArray());
    }

    [TestMethod]
    public void Build_TheOrderDoesNotDependOnTheOrderOfModules()
    {
        OperationRegistry forward = new OperationRegistryBuilder().Add(new FakeTextModule()).Add(new LetterModule("Letters", LetterModule.All)).Build();
        OperationRegistry backward = new OperationRegistryBuilder().Add(new LetterModule("Letters", LetterModule.All)).Add(new FakeTextModule()).Build();

        CollectionAssert.AreEqual(forward.Operations.Select(static d => d.Name).ToArray(), backward.Operations.Select(static d => d.Name).ToArray());
        CollectionAssert.AreEqual(forward.GetClosestNames("abxx").ToArray(), backward.GetClosestNames("abxx").ToArray());
    }

    [TestMethod]
    public void Registry_IsImmutable()
    {
        OperationRegistryBuilder builder = new OperationRegistryBuilder().Add(new FakeTextModule());
        OperationRegistry first = builder.Build();

        OperationRegistry second = builder.Add(new LetterModule("Letters", LetterModule.All)).Build();

        Assert.AreEqual(2, first.Count);
        Assert.AreEqual(7, second.Count);
        Assert.IsFalse(first.TryGetDescriptor("abcd", out _));
        Assert.IsTrue(((ICollection<OperationDescriptor>)first.Operations).IsReadOnly);
        Assert.IsTrue(((ICollection<IOperationModule>)first.Modules).IsReadOnly);
        Assert.IsTrue(first.SerializerOptions.IsReadOnly);
        Assert.Throws<InvalidOperationException>(() => first.SerializerOptions.PropertyNamingPolicy = null);
    }

    [TestMethod]
    public void Build_NoOperation_Fails()
    {
        // The op discriminator needs at least one derived type.
        InvalidOperationException empty = Assert.Throws<InvalidOperationException>(() => new OperationRegistryBuilder().Build());
        InvalidOperationException emptyModule = Assert.Throws<InvalidOperationException>(() => new OperationRegistryBuilder().Add(new ListModule("Empty")).Build());

        Assert.AreEqual("The operation modules do not combine into a registry:\nNo module contributes an operation; a registry needs at least one.", empty.Message);
        Assert.AreEqual(empty.Message, emptyModule.Message);
    }

    [TestMethod]
    public void Add_NullModule_IsRejected()
    {
        Assert.AreEqual("module", Assert.Throws<ArgumentNullException>(() => new OperationRegistryBuilder().Add(null!)).ParamName);
    }

    [TestMethod]
    public void Build_DuplicateNameAcrossModules_Fails()
    {
        OperationRegistryBuilder builder = new OperationRegistryBuilder()
            .Add(new FakeTextModule())
            .Add(new ListModule("Other", OtherSetTitle()));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.AreEqual(
            "The operation modules do not combine into a registry:\n"
                + "The operation name 'setTitle' is registered twice: by the module 'PowerSharp.Tests.FakeText' (#0) for SetTitleOperation and by the "
                + "module 'Other' (#1) for OtherTitleOperation. Operation names are unique across all modules.",
            exception.Message);
    }

    [TestMethod]
    public void Build_DuplicateNameInOneModule_Fails()
    {
        OperationRegistryBuilder builder = new OperationRegistryBuilder().Add(new ListModule("Twice", LetterModule.Create("abcd"), LetterModule.Create("abcd")));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains("The operation name 'abcd' is registered twice: by the module 'Twice' (#0) for AbcdOperation and by the module 'Twice' (#0) for AbcdOperation.", exception.Message);
    }

    [TestMethod]
    public void Build_SameTypeUnderTwoNames_Fails()
    {
        // The second descriptor's name does not match the record's Op either, but that check runs only on modules that combine.
        OperationDescriptor alias = new OperationDescriptor<AbcdOperation>(
            "abcz", "Letters", OperationFlags.None, RegistryTestJsonContext.Default.AbcdOperation, LetterModule.Schema, static (_, _) => { }, static (_, _) => { });
        OperationRegistryBuilder builder = new OperationRegistryBuilder().Add(new ListModule("A", LetterModule.Create("abcd"))).Add(new ListModule("B", alias));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.Contains("The operation type AbcdOperation is registered as 'abcd' by the module 'A' (#0) and as 'abcz' by the module 'B' (#1); a type has one op name.", exception.Message);
    }

    [TestMethod]
    public void Build_ModuleProblems_AreAllListedInOrder()
    {
        var letters = new LetterModule("Letters", ["abcd"]);
        OperationRegistryBuilder builder = new OperationRegistryBuilder()
            .Add(letters)
            .Add(letters)
            .Add(new ListModule("Letters"))
            .Add(new ListModule(string.Empty))
            .Add(new NullListModule())
            .Add(new ListModule("Holes", LetterModule.Create("hhhh"), null!));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => builder.Build());

        Assert.AreEqual(
            "The operation modules do not combine into a registry:\n"
                + "The module 'Letters' (#1) is added twice.\n"
                + "Two modules are named 'Letters'.\n"
                + "The module #3 has no name.\n"
                + "The module 'NullList' (#4) has no operation list.\n"
                + "Operation 1 of the module 'Holes' (#5) is null.",
            exception.Message);
    }

    [TestMethod]
    public void Build_ModuleContextWithAnotherNamingPolicy_Fails()
    {
        // The context of this module names properties as declared (PascalCase); under the registry's camelCase options "Title" becomes
        // "title", so a request written for the module's contract would not read.
        OperationDescriptor descriptor = new OperationDescriptor<PascalTitleOperation>(
            "pascalTitle", "Text", OperationFlags.None, PascalCaseJsonContext.Default.PascalTitleOperation, LetterModule.Schema, static (_, _) => { }, static (_, _) => { });

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new OperationRegistryBuilder().Add(new ListModule("Pascal", descriptor)).Build());

        Assert.Contains(
            "The JSON properties of operation 'pascalTitle' (PascalTitleOperation, module 'Pascal' (#0)) are [Title, id, as] in the module's context but [title, id, as] under the registry's camelCase options",
            exception.Message);
    }

    [TestMethod]
    public void Build_DescriptorNameThatIsNotTheOpOfItsType_Fails()
    {
        OperationDescriptor descriptor = new OperationDescriptor<AbcdOperation>(
            "wrongName", "Letters", OperationFlags.None, RegistryTestJsonContext.Default.AbcdOperation, LetterModule.Schema, static (_, _) => { }, static (_, _) => { });

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new OperationRegistryBuilder().Add(new ListModule("Wrong", descriptor)).Build());

        Assert.Contains(
            "The operation type AbcdOperation is registered as 'wrongName' but passes 'abcd' to the DeckOperation constructor; the descriptor name and the record's Op must be the same. (module 'Wrong' (#0))",
            exception.Message);
    }

    [TestMethod]
    public void Read_PositionalRecordWhoseOpIsNotItsName_FailsWhenReadAndWritten()
    {
        // A positional record has no parameterless constructor, so the builder cannot create one to compare; the contract checks each
        // operation that is read or written.
        Assert.IsNull(RegistryTestJsonContext.Default.MisnamedOperation.CreateObject);
        OperationDescriptor descriptor = new OperationDescriptor<MisnamedOperation>(
            "misnamed", "Text", OperationFlags.None, RegistryTestJsonContext.Default.MisnamedOperation, LetterModule.Schema, static (_, _) => { }, static (_, _) => { });
        OperationRegistry registry = new OperationRegistryBuilder().Add(new ListModule("Misnamed", descriptor)).Build();

        InvalidOperationException read = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize("""{"op":"misnamed","text":"x"}""", registry.OperationTypeInfo));
        InvalidOperationException write = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(new MisnamedOperation("x"), registry.OperationTypeInfo));

        Assert.Contains("registered as 'misnamed' but passes 'other'", read.Message);
        Assert.Contains("registered as 'misnamed' but passes 'other'", write.Message);
    }

    // ------------------------------------------------------------------ lookup

    [TestMethod]
    public void TryGetDescriptor_FindsRegisteredNamesOnly()
    {
        var module = new FakeTextModule();
        OperationRegistry registry = new OperationRegistryBuilder().Add(module).Build();

        Assert.IsTrue(registry.TryGetDescriptor("setTitle", out OperationDescriptor? descriptor));
        Assert.AreSame(module.Operations[0], descriptor);
        Assert.IsFalse(registry.TryGetDescriptor("SetTitle", out descriptor));
        Assert.IsNull(descriptor);
        Assert.IsFalse(registry.TryGetDescriptor(string.Empty, out _));
        Assert.AreEqual("name", Assert.Throws<ArgumentNullException>(() => registry.TryGetDescriptor(null!, out _)).ParamName);
    }

    [TestMethod]
    public void GetDescriptor_ByOperation_DispatchesByType()
    {
        var module = new FakeTextModule();
        OperationRegistry registry = new OperationRegistryBuilder().Add(module).Build();

        Assert.AreSame(module.Operations[0], registry.GetDescriptor(new SetTitleOperation { Title = "x" }));
        Assert.AreSame(module.Operations[1], registry.GetDescriptor(new ReadDeckOperation()));
        ArgumentException exception = Assert.Throws<ArgumentException>(() => registry.GetDescriptor(new AbcdOperation()));
        Assert.AreEqual("operation", exception.ParamName);
        Assert.Contains("AbcdOperation ('abcd') is not registered", exception.Message);
        Assert.Throws<ArgumentNullException>(() => registry.GetDescriptor(null!));
    }

    // ------------------------------------------------------------------ closest names and PSA3807

    // The letter names and their distances to the queries below (insertion, deletion, substitution 2; case-only substitution 1):
    //   "abcx": abcd 2, abce 2, abff 4, aggg 6, hhhh 8           -> abcd, abce (tie, ordinal), abff
    //   "aBcd": abcd 1, abce 3, abff 5, aggg 6, hhhh 8           -> abcd, abce, abff
    //   "abc":  abcd 2, abce 2, abff 4, aggg 6, hhhh 8           -> abcd, abce, abff
    //   "hhh":  hhhh 2, aggg 8, abcd 8, abce 8, abff 8           -> hhhh, then the ties in ordinal order: abcd, abce
    //   "ggg":  aggg 2, hhhh 8, abcd 8, abce 8, abff 8           -> aggg, abcd, abce
    [TestMethod]
    [DataRow("abcx", "abcd,abce,abff")]
    [DataRow("aBcd", "abcd,abce,abff")]
    [DataRow("abc", "abcd,abce,abff")]
    [DataRow("hhh", "hhhh,abcd,abce")]
    [DataRow("ggg", "aggg,abcd,abce")]
    [DataRow("abcd", "abcd,abce,abff")]
    public void GetClosestNames_IsTheWeightedEditDistanceWithOrdinalTies(string query, string expected)
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new LetterModule("Letters", LetterModule.All)).Build();

        Assert.AreEqual(expected, string.Join(",", registry.GetClosestNames(query)));
    }

    [TestMethod]
    public void GetClosestNames_TiesDoNotDependOnRegistrationOrder()
    {
        // The same names registered in reverse order, split over two modules: ties still go to the ordinally smaller name.
        OperationRegistry registry = new OperationRegistryBuilder()
            .Add(new LetterModule("Late", ["hhhh", "aggg", "abff"]))
            .Add(new LetterModule("Early", ["abce", "abcd"]))
            .Build();

        Assert.AreEqual("abcd,abce,abff", string.Join(",", registry.GetClosestNames("abcx")));
        Assert.AreEqual("hhhh,abcd,abce", string.Join(",", registry.GetClosestNames("hhh")));
    }

    [TestMethod]
    public void GetClosestNames_FewerThanThreeOperations_ListsThemAll()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new LetterModule("Letters", ["hhhh", "abcd"])).Build();

        Assert.AreEqual("abcd,hhhh", string.Join(",", registry.GetClosestNames("abcx")));
        Assert.AreEqual("name", Assert.Throws<ArgumentNullException>(() => registry.GetClosestNames(null!)).ParamName);
    }

    [TestMethod]
    public void GetClosestNames_LongQuery_ComparesTheFirst64CodeUnits()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new LetterModule("Letters", LetterModule.All)).Build();

        // "hhhh" followed by 10,000 'h': only 64 code units take part, hhhh is 120 away and every other name 128.
        Assert.AreEqual("hhhh,abcd,abce", string.Join(",", registry.GetClosestNames(new string('h', 10_004))));
    }

    [TestMethod]
    public void GetUnknownOperationError_IsPsa3807WithTheClosestNames()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new LetterModule("Letters", LetterModule.All)).Add(new FakeTextModule()).Build();

        UnknownOperationError error = registry.GetUnknownOperationError("abcx");

        Assert.AreEqual("PSA3807", error.Code);
        Assert.AreEqual("PSA3807", UnknownOperationError.ErrorCode);
        Assert.AreEqual("abcx", error.Name);
        CollectionAssert.AreEqual(s_closestToAbcx, error.Expected.ToArray());
        Assert.AreEqual("The operation 'abcx' is unknown. The closest known operations are 'abcd', 'abce' and 'abff'.", error.Message);
        Assert.AreEqual(error.Message, error.ToString());
    }

    [TestMethod]
    public void GetUnknownOperationError_MessageListsOneOrTwoNames()
    {
        Assert.AreEqual(
            "The operation 'abcx' is unknown. The closest known operation is 'abcd'.",
            new OperationRegistryBuilder().Add(new LetterModule("L", ["abcd"])).Build().GetUnknownOperationError("abcx").Message);
        Assert.AreEqual(
            "The operation 'abcx' is unknown. The closest known operations are 'abcd' and 'hhhh'.",
            new OperationRegistryBuilder().Add(new LetterModule("L", ["hhhh", "abcd"])).Build().GetUnknownOperationError("abcx").Message);
    }

    [TestMethod]
    public void GetUnknownOperationError_SanitizesTheNameInTheMessage()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new FakeTextModule()).Build();
        string name = "set\nTitle\u202E" + new string('x', 100);

        UnknownOperationError error = registry.GetUnknownOperationError(name);

        Assert.AreEqual(name, error.Name);
        Assert.StartsWith("The operation 'set\\u000ATitle\\u202E" + new string('x', 54) + "\u2026' is unknown.", error.Message);
        Assert.DoesNotContain("\n", error.Message);
    }

    [TestMethod]
    public void GetUnknownOperationError_RegisteredOrNullName_IsRejected()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new FakeTextModule()).Build();

        Assert.AreEqual("name", Assert.Throws<ArgumentException>(() => registry.GetUnknownOperationError("setTitle")).ParamName);
        Assert.AreEqual("name", Assert.Throws<ArgumentNullException>(() => registry.GetUnknownOperationError(null!)).ParamName);
    }

    // ------------------------------------------------------------------ polymorphic JSON

    [TestMethod]
    public void Json_ReadsEveryRegisteredOperationByOp()
    {
        OperationRegistry registry = CreateMixedRegistry();

        DeckOperation? title = JsonSerializer.Deserialize("""{"op":"setTitle","title":"Plan","id":"7"}""", registry.OperationTypeInfo);
        DeckOperation? read = JsonSerializer.Deserialize("""{"op":"readDeck","as":"r"}""", registry.OperationTypeInfo);
        DeckOperation? letter = JsonSerializer.Deserialize("""{"op":"abcd","value":3}""", registry.OperationTypeInfo);

        Assert.AreEqual(new SetTitleOperation { Title = "Plan", Id = "7" }, title);
        Assert.AreEqual(new ReadDeckOperation { As = "r" }, read);
        Assert.AreEqual(new AbcdOperation { Value = 3 }, letter);
        Assert.AreSame(registry.TryGetDescriptor("abcd", out OperationDescriptor? descriptor) ? descriptor : null, registry.GetDescriptor(letter!));
    }

    [TestMethod]
    public void Json_OpNeedNotBeFirst()
    {
        OperationRegistry registry = CreateMixedRegistry();

        DeckOperation? operation = JsonSerializer.Deserialize("""{"title":"Plan","id":"7","op":"setTitle"}""", registry.OperationTypeInfo);

        Assert.AreEqual(new SetTitleOperation { Title = "Plan", Id = "7" }, operation);
    }

    [TestMethod]
    public void Json_WritesOpFirstAndRoundTrips()
    {
        OperationRegistry registry = CreateMixedRegistry();
        DeckOperation[] operations = [new SetTitleOperation { Title = "Q3", Id = "1", As = "t" }, new ReadDeckOperation(), new AbcdOperation { Value = -2 }];

        string json = JsonSerializer.Serialize<IReadOnlyList<DeckOperation>>(operations, registry.OperationListTypeInfo);
        IReadOnlyList<DeckOperation>? back = JsonSerializer.Deserialize(json, registry.OperationListTypeInfo);

        Assert.AreEqual("""[{"op":"setTitle","title":"Q3","id":"1","as":"t"},{"op":"readDeck"},{"op":"abcd","value":-2}]""", json);
        CollectionAssert.AreEqual(operations, back!.ToArray());
        Assert.AreEqual("""{"op":"abcd","value":5}""", JsonSerializer.Serialize<DeckOperation>(new AbcdOperation { Value = 5 }, registry.SerializerOptions));
    }

    [TestMethod]
    public void Json_UnknownOp_DoesNotRead()
    {
        OperationRegistry registry = CreateMixedRegistry();

        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"op":"setTitel","title":"Plan"}""", registry.OperationTypeInfo));
        Assert.IsFalse(registry.TryGetDescriptor("setTitel", out _));
        Assert.AreEqual("setTitle", registry.GetUnknownOperationError("setTitel").Expected[0]);
    }

    [TestMethod]
    public void Json_UnregisteredTypeAndUnknownMember_AreRejected()
    {
        OperationRegistry registry = new OperationRegistryBuilder().Add(new FakeTextModule()).Build();

        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize<DeckOperation>(new AbcdOperation(), registry.OperationTypeInfo));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"op":"setTitle","title":"Plan","colour":"red"}""", registry.OperationTypeInfo));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("""{"op":"setTitle","title":null}""", registry.OperationTypeInfo));
    }

    [TestMethod]
    public void Json_RegistryResolverWins_OverAnEnvelopeContextThatAlsoKnowsDeckOperation()
    {
        // A host that reads an envelope puts the registry's resolver first; the test context below also has a (non-polymorphic) contract
        // of DeckOperation, which must not win.
        OperationRegistry registry = new OperationRegistryBuilder().Add(new FakeTextModule()).Build();
#pragma warning disable CA1869 // The test builds the options of one host once; nothing is serialized repeatedly.
        var options = new JsonSerializerOptions(registry.SerializerOptions)
        {
            TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(registry.SerializerOptions.TypeInfoResolver, OperationTestJsonContext.Default),
        };

#pragma warning restore CA1869

        DeckOperation? operation = JsonSerializer.Deserialize<DeckOperation>("""{"op":"readDeck"}""", options);

        Assert.AreEqual(new ReadDeckOperation(), operation);
    }

    [TestMethod]
    public void Json_ConcurrentReads_GiveTheSameOperations()
    {
        OperationRegistry registry = CreateMixedRegistry();
        var results = new DeckOperation?[32];

        Parallel.For(0, results.Length, i => results[i] = JsonSerializer.Deserialize("""{"op":"abcd","value":1}""", registry.OperationTypeInfo));

        Assert.IsTrue(results.All(static r => Equals(r, new AbcdOperation { Value = 1 })));
    }

    private static OperationRegistry CreateMixedRegistry()
    {
        return new OperationRegistryBuilder().Add(new FakeTextModule()).Add(new LetterModule("Letters", LetterModule.All)).Build();
    }

    private static OperationDescriptor<OtherTitleOperation> OtherSetTitle()
    {
        return new OperationDescriptor<OtherTitleOperation>(
            "setTitle", "Text", OperationFlags.None, RegistryTestJsonContext.Default.OtherTitleOperation, LetterModule.Schema, static (_, _) => { }, static (_, _) => { });
    }
}

/// <summary>Operations with short names whose edit distances are easy to count.</summary>
internal sealed record AbcdOperation() : DeckOperation("abcd")
{
    /// <summary>Gets a value.</summary>
    public int Value { get; init; }
}

/// <summary>A letter operation.</summary>
internal sealed record AbceOperation() : DeckOperation("abce");

/// <summary>A letter operation.</summary>
internal sealed record AbffOperation() : DeckOperation("abff");

/// <summary>A letter operation.</summary>
internal sealed record AgggOperation() : DeckOperation("aggg");

/// <summary>A letter operation.</summary>
internal sealed record HhhhOperation() : DeckOperation("hhhh");

/// <summary>A second operation named setTitle, for the duplicate check.</summary>
internal sealed record OtherTitleOperation() : DeckOperation("setTitle");

/// <summary>A positional record that passes a name other than its registered one.</summary>
/// <param name="Text">A parameter.</param>
internal sealed record MisnamedOperation(string Text) : DeckOperation("other");

/// <summary>An operation whose context does not use camelCase.</summary>
internal sealed record PascalTitleOperation() : DeckOperation("pascalTitle")
{
    /// <summary>Gets the title.</summary>
    public string Title { get; init; } = string.Empty;
}

/// <summary>A module of letter operations, chosen by name.</summary>
internal sealed class LetterModule : IOperationModule
{
    internal static readonly string[] All = ["abcd", "abce", "abff", "aggg", "hhhh"];

    private readonly OperationDescriptor[] _operations;

    public LetterModule(string name, string[] names)
    {
        Name = name;
        _operations = [.. names.Select(Create)];
    }

    public string Name { get; }

    public IReadOnlyList<OperationDescriptor> Operations => _operations;

    internal static JsonElement Schema()
    {
        return JsonElement.Parse("""{"type":"object"}""");
    }

    internal static OperationDescriptor Create(string name)
    {
        return name switch
        {
            "abcd" => Describe(name, RegistryTestJsonContext.Default.AbcdOperation),
            "abce" => Describe(name, RegistryTestJsonContext.Default.AbceOperation),
            "abff" => Describe(name, RegistryTestJsonContext.Default.AbffOperation),
            "aggg" => Describe(name, RegistryTestJsonContext.Default.AgggOperation),
            "hhhh" => Describe(name, RegistryTestJsonContext.Default.HhhhOperation),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    private static OperationDescriptor<T> Describe<T>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
        where T : DeckOperation
    {
        return new OperationDescriptor<T>(name, "Letters", OperationFlags.None, info, Schema, static (_, _) => { }, static (_, _) => { });
    }
}

/// <summary>A module with a fixed list of descriptors, which may hold null.</summary>
internal sealed class ListModule(string name, params OperationDescriptor[] operations) : IOperationModule
{
    public string Name => name;

    public IReadOnlyList<OperationDescriptor> Operations => operations;
}

/// <summary>A broken module without an operation list.</summary>
internal sealed class NullListModule : IOperationModule
{
    public string Name => "NullList";

    public IReadOnlyList<OperationDescriptor> Operations => null!;
}

/// <summary>The source-generated context of the registry test operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AbcdOperation))]
[JsonSerializable(typeof(AbceOperation))]
[JsonSerializable(typeof(AbffOperation))]
[JsonSerializable(typeof(AgggOperation))]
[JsonSerializable(typeof(HhhhOperation))]
[JsonSerializable(typeof(OtherTitleOperation))]
[JsonSerializable(typeof(MisnamedOperation))]
internal sealed partial class RegistryTestJsonContext : JsonSerializerContext;

/// <summary>A context that keeps the declared property names.</summary>
[JsonSerializable(typeof(PascalTitleOperation))]
internal sealed partial class PascalCaseJsonContext : JsonSerializerContext;
