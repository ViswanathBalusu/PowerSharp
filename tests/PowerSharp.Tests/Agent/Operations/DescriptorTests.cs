// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// Operation contracts and descriptors (T38.03.01, FR-AIX-030, FR-AIX-130): the <see cref="DeckOperation"/> base record and its JSON
/// members, descriptor checks and typed dispatch, the schema accessor, the contexts and explicit module registration.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-030")]
[Requirement("FR-AIX-130")]
public sealed class DescriptorTests
{
    private const string SetTitleSchema = """{"type":"object","properties":{"op":{"const":"setTitle"},"title":{"type":"string"}},"required":["op","title"]}""";

    [TestMethod]
    public void DeckOperation_OpIdAndAs_HaveTheirValues()
    {
        var operation = new SetTitleOperation { Title = "Q3", Id = "op-1", As = "t" };

        Assert.AreEqual("setTitle", operation.Op);
        Assert.AreEqual("op-1", operation.Id);
        Assert.AreEqual("t", operation.As);
        Assert.IsNull(new ReadDeckOperation().Id);
        Assert.IsNull(new ReadDeckOperation().As);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("SetText")]
    [DataRow("set-text")]
    [DataRow("$alias")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklm")]
    public void DeckOperation_InvalidOp_IsRejected(string op)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => new AnyOperation(op));

        Assert.AreEqual("op", exception.ParamName);
    }

    [TestMethod]
    public void DeckOperation_NullOp_IsRejected()
    {
        Assert.AreEqual("op", Assert.Throws<ArgumentNullException>(() => new AnyOperation(null!)).ParamName);
    }

    [TestMethod]
    public void DeckOperation_With_KeepsTheOp()
    {
        var operation = new SetTitleOperation { Title = "Q3" };

        Assert.AreEqual("setTitle", (operation with { Title = "Q4" }).Op);
        Assert.AreEqual("anyName", new AnyOperation("anyName").Op);
    }

    [TestMethod]
    public void DeckOperation_IsAValueRecord()
    {
        var a = new SetTitleOperation { Title = "Q3", Id = "1" };

        Assert.AreEqual(a, new SetTitleOperation { Title = "Q3", Id = "1" });
        Assert.AreNotEqual(a, a with { As = "x" });
        Assert.AreNotEqual(a, a with { Id = null });
    }

    [TestMethod]
    public void DeckOperation_Json_WritesIdAndAsButNotOp()
    {
        string json = JsonSerializer.Serialize(new SetTitleOperation { Title = "Q3", Id = "op-1", As = "t" }, OperationTestJsonContext.Default.SetTitleOperation);

        Assert.AreEqual("""{"title":"Q3","id":"op-1","as":"t"}""", json);
    }

    [TestMethod]
    public void DeckOperation_Json_OmitsNullIdAndAs()
    {
        Assert.AreEqual("""{"title":"Q3"}""", JsonSerializer.Serialize(new SetTitleOperation { Title = "Q3" }, OperationTestJsonContext.Default.SetTitleOperation));
        Assert.AreEqual("{}", JsonSerializer.Serialize(new ReadDeckOperation(), OperationTestJsonContext.Default.ReadDeckOperation));
    }

    [TestMethod]
    public void DeckOperation_Json_ReadsIdAndAs()
    {
        SetTitleOperation? operation = JsonSerializer.Deserialize("""{"title":"Q3","id":"op-1","as":"t"}""", OperationTestJsonContext.Default.SetTitleOperation);

        Assert.AreEqual(new SetTitleOperation { Title = "Q3", Id = "op-1", As = "t" }, operation);
    }

    [TestMethod]
    public void DeckOperation_OpAsDiscriminatorOfASourceGeneratedContract_RoundTrips()
    {
        // The FR-AIX-131 configuration in miniature: a resolver modifier over the source-generated context declares the derived types
        // of DeckOperation by op name. The ignored Op property must not conflict with the "op" discriminator.
        JsonSerializerOptions options = CreatePolymorphicOptions(new FakeTextModule().Operations);

        DeckOperation? operation = JsonSerializer.Deserialize<DeckOperation>("""{"op":"setTitle","title":"Plan","id":"7"}""", options);
        string json = JsonSerializer.Serialize<DeckOperation>(new ReadDeckOperation { As = "r" }, options);

        Assert.AreEqual(new SetTitleOperation { Title = "Plan", Id = "7" }, operation);
        Assert.AreEqual("""{"op":"readDeck","as":"r"}""", json);
        Assert.AreEqual(new ReadDeckOperation { As = "r" }, JsonSerializer.Deserialize<DeckOperation>(json, options));
    }
    [TestMethod]
    public void Constructor_KeepsEveryMember()
    {
        OperationDescriptor<SetTitleOperation> descriptor = CreateSetTitle(OperationFlags.Idempotent);

        Assert.AreEqual("setTitle", descriptor.Name);
        Assert.AreEqual("Text", descriptor.Group);
        Assert.AreEqual(OperationFlags.Idempotent, descriptor.Flags);
        Assert.AreEqual(typeof(SetTitleOperation), descriptor.OperationType);
        Assert.AreSame(OperationTestJsonContext.Default.SetTitleOperation, descriptor.TypedJsonTypeInfo);
        Assert.AreSame(descriptor.TypedJsonTypeInfo, descriptor.JsonTypeInfo);
        Assert.AreEqual("setTitle", descriptor.ToString());
    }

    [TestMethod]
    [DataRow(OperationFlags.None, false, false, false)]
    [DataRow(OperationFlags.ReadOnly, true, false, false)]
    [DataRow(OperationFlags.Destructive, false, true, false)]
    [DataRow(OperationFlags.Idempotent, false, false, true)]
    [DataRow(OperationFlags.ReadOnly | OperationFlags.Idempotent, true, false, true)]
    [DataRow(OperationFlags.Destructive | OperationFlags.Idempotent, false, true, true)]
    public void Flags_AreReportedOneByOne(OperationFlags flags, bool readOnly, bool destructive, bool idempotent)
    {
        OperationDescriptor descriptor = CreateSetTitle(flags);

        Assert.AreEqual(flags, descriptor.Flags);
        Assert.AreEqual(readOnly, descriptor.IsReadOnly);
        Assert.AreEqual(destructive, descriptor.IsDestructive);
        Assert.AreEqual(idempotent, descriptor.IsIdempotent);
    }

    [TestMethod]
    public void Flags_ReadOnlyAndDestructive_AreRejected()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => CreateSetTitle(OperationFlags.ReadOnly | OperationFlags.Destructive));

        Assert.AreEqual("flags", exception.ParamName);
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(16)]
    [DataRow(-1)]
    public void Flags_UndefinedBits_AreRejected(int value)
    {
        ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => CreateSetTitle((OperationFlags)value));

        Assert.AreEqual("flags", exception.ParamName);
    }

    [TestMethod]
    [DataRow("a")]
    [DataRow("setText")]
    [DataRow("applyChartSummary")]
    [DataRow("setH1Style2")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijkl")]
    public void Name_Valid_IsAccepted(string name)
    {
        Assert.AreEqual(64, "abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijkl".Length);

        Assert.AreEqual(name, CreateSetTitle(name: name).Name);
        Assert.IsTrue(OperationDescriptor.IsValidName(name));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("SetText")]
    [DataRow("1setText")]
    [DataRow("set-text")]
    [DataRow("set_text")]
    [DataRow("set text")]
    [DataRow("setText ")]
    [DataRow("s\u00e9tText")]
    [DataRow("$alias")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklm")]
    public void Name_Invalid_IsRejected(string name)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => CreateSetTitle(name: name));

        Assert.AreEqual("name", exception.ParamName);
        Assert.IsFalse(OperationDescriptor.IsValidName(name));
    }

    [TestMethod]
    [DataRow("Text")]
    [DataRow("SmartArt")]
    [DataRow("media")]
    [DataRow("Import2")]
    public void Group_Valid_IsAccepted(string group)
    {
        Assert.AreEqual(group, CreateSetTitle(group: group).Group);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Media and other")]
    [DataRow("2D")]
    [DataRow("Smart-Art")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyzabcdefghijklm")]
    public void Group_Invalid_IsRejected(string group)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(() => CreateSetTitle(group: group));

        Assert.AreEqual("group", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullArguments_AreRejected()
    {
        JsonTypeInfo<SetTitleOperation> info = OperationTestJsonContext.Default.SetTitleOperation;
        Func<JsonElement> schema = static () => default;
        OperationValidator<SetTitleOperation> validator = static (_, _) => { };
        OperationApplier<SetTitleOperation> applier = static (_, _) => { };

        Assert.AreEqual("name", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>(null!, "Text", OperationFlags.None, info, schema, validator, applier)).ParamName);
        Assert.AreEqual("group", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>("setTitle", null!, OperationFlags.None, info, schema, validator, applier)).ParamName);
        Assert.AreEqual("jsonTypeInfo", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>("setTitle", "Text", OperationFlags.None, null!, schema, validator, applier)).ParamName);
        Assert.AreEqual("schema", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>("setTitle", "Text", OperationFlags.None, info, null!, validator, applier)).ParamName);
        Assert.AreEqual("validator", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>("setTitle", "Text", OperationFlags.None, info, schema, null!, applier)).ParamName);
        Assert.AreEqual("applier", Assert.Throws<ArgumentNullException>(() => new OperationDescriptor<SetTitleOperation>("setTitle", "Text", OperationFlags.None, info, schema, validator, null!)).ParamName);
    }

    [TestMethod]
    public void Constructor_TypeInfoThatIsNotAnObject_IsRejected()
    {
        JsonTypeInfo<ConvertedOperation> info = OperationTestJsonContext.Default.ConvertedOperation;
        Assert.AreEqual(JsonTypeInfoKind.None, info.Kind);

        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new OperationDescriptor<ConvertedOperation>("converted", "Text", OperationFlags.None, info, static () => default, static (_, _) => { }, static (_, _) => { }));

        Assert.AreEqual("jsonTypeInfo", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_AbstractOperationType_IsRejected()
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(
            () => new OperationDescriptor<DeckOperation>(
                "anything", "Text", OperationFlags.None, OperationTestJsonContext.Default.DeckOperation, static () => default, static (_, _) => { }, static (_, _) => { }));

        Assert.AreEqual("jsonTypeInfo", exception.ParamName);
    }

    [TestMethod]
    public void GetSchema_RunsTheAccessorOnceAndKeepsTheElement()
    {
        int calls = 0;
        var document = JsonDocument.Parse(SetTitleSchema);
        OperationDescriptor descriptor = CreateSetTitle(schema: () =>
        {
            calls++;
            return document.RootElement;
        });
        Assert.AreEqual(0, calls);

        JsonElement first = descriptor.GetSchema();
        document.Dispose();
        JsonElement second = descriptor.GetSchema();

        Assert.AreEqual(1, calls);
        Assert.AreEqual(JsonValueKind.Object, second.ValueKind);
        Assert.AreEqual("setTitle", second.GetProperty("properties").GetProperty("op").GetProperty("const").GetString());
        Assert.AreEqual(SetTitleSchema, first.GetRawText());
        Assert.AreEqual(SetTitleSchema, second.GetRawText());
    }

    [TestMethod]
    public void GetSchema_FromSeveralThreads_ReturnsOneSchema()
    {
        OperationDescriptor descriptor = CreateSetTitle(schema: static () => JsonElement.Parse(SetTitleSchema));

        string[] texts = new string[16];
        Parallel.For(0, texts.Length, i => texts[i] = descriptor.GetSchema().GetRawText());

        Assert.IsTrue(texts.All(static t => t == SetTitleSchema));
    }

    [TestMethod]
    [DataRow("[]", "Array")]
    [DataRow("true", "True")]
    [DataRow("\"schema\"", "String")]
    public void GetSchema_AccessorReturnsNoObject_Throws(string json, string kind)
    {
        OperationDescriptor descriptor = CreateSetTitle(schema: () => JsonElement.Parse(json));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => { _ = descriptor.GetSchema(); });

        Assert.Contains("'setTitle'", exception.Message);
        Assert.Contains("JSON " + kind, exception.Message);
    }

    [TestMethod]
    public void GetSchema_DefaultElement_Throws()
    {
        OperationDescriptor descriptor = CreateSetTitle(schema: static () => default);

        Assert.Throws<InvalidOperationException>(() => { _ = descriptor.GetSchema(); });
    }

    [TestMethod]
    public void ValidateAndApply_CallTheTypedDelegatesWithTheContext()
    {
        using var presentation = Presentation.Create();
        var calls = new List<string>();
        OperationDescriptor descriptor = new OperationDescriptor<SetTitleOperation>(
            "setTitle",
            "Text",
            OperationFlags.Idempotent,
            OperationTestJsonContext.Default.SetTitleOperation,
            static () => JsonElement.Parse(SetTitleSchema),
            (operation, context) => calls.Add("validate " + operation.Title + " #" + context.OperationIndex + " " + ReferenceEquals(context.Presentation, presentation)),
            (operation, context) =>
            {
                calls.Add("apply " + operation.Title + " #" + context.OperationIndex + " " + ReferenceEquals(context.Presentation, presentation));
                context.ReportChanged(ElementRef.Deck);
            });
        var applyContext = new ApplyContext(presentation, 2);

        descriptor.Validate(new SetTitleOperation { Title = "Q3" }, new ValidationContext(presentation, 2));
        descriptor.Apply(new SetTitleOperation { Title = "Q3" }, applyContext);

        Assert.AreEqual("validate Q3 #2 True|apply Q3 #2 True", string.Join("|", calls));
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, applyContext.Changed.ToArray());
    }

    [TestMethod]
    public void ValidateAndApply_OperationOfAnotherType_IsRejected()
    {
        using var presentation = Presentation.Create();
        OperationDescriptor descriptor = CreateSetTitle();

        ArgumentException validate = Assert.Throws<ArgumentException>(() => descriptor.Validate(new ReadDeckOperation(), new ValidationContext(presentation, 0)));
        ArgumentException apply = Assert.Throws<ArgumentException>(() => descriptor.Apply(new ReadDeckOperation(), new ApplyContext(presentation, 0)));

        Assert.AreEqual("operation", validate.ParamName);
        Assert.AreEqual("operation", apply.ParamName);
        Assert.Contains("SetTitleOperation", validate.Message);
        Assert.Contains("ReadDeckOperation", validate.Message);
    }

    [TestMethod]
    public void ValidateAndApply_NullArguments_AreRejected()
    {
        using var presentation = Presentation.Create();
        OperationDescriptor descriptor = CreateSetTitle();
        var operation = new SetTitleOperation();

        Assert.AreEqual("operation", Assert.Throws<ArgumentNullException>(() => descriptor.Validate(null!, new ValidationContext(presentation, 0))).ParamName);
        Assert.AreEqual("context", Assert.Throws<ArgumentNullException>(() => descriptor.Validate(operation, null!)).ParamName);
        Assert.AreEqual("operation", Assert.Throws<ArgumentNullException>(() => descriptor.Apply(null!, new ApplyContext(presentation, 0))).ParamName);
        Assert.AreEqual("context", Assert.Throws<ArgumentNullException>(() => descriptor.Apply(operation, null!)).ParamName);
    }

    [TestMethod]
    public void ApplyContext_KeepsFirstReportOrderWithoutDuplicates()
    {
        using var presentation = Presentation.Create();
        var context = new ApplyContext(presentation, 0);
        var a = ElementRef.Parse("slide:257/shape:4");
        var b = ElementRef.Parse("slide:257/shape:9");

        context.ReportCreated(b);
        context.ReportCreated(a);
        context.ReportCreated(ElementRef.Parse("slide:257/shape:9"));
        context.ReportChanged(ElementRef.Deck);
        context.ReportDeleted(a);

        CollectionAssert.AreEqual(new[] { b, a }, context.Created.ToArray());
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, context.Changed.ToArray());
        CollectionAssert.AreEqual(new[] { a }, context.Deleted.ToArray());
        Assert.AreSame(presentation, context.Presentation);
        Assert.AreEqual(0, context.OperationIndex);
    }

    [TestMethod]
    public void ApplyContext_ListsAreReadOnly()
    {
        using var presentation = Presentation.Create();
        var context = new ApplyContext(presentation, 0);

        Assert.IsNotInstanceOfType<List<ElementRef>>(context.Created);
        Assert.IsTrue(((ICollection<ElementRef>)context.Changed).IsReadOnly);
        Assert.IsTrue(((ICollection<ElementRef>)context.Deleted).IsReadOnly);
    }

    [TestMethod]
    public void ApplyContext_NullRef_IsRejected()
    {
        using var presentation = Presentation.Create();
        var context = new ApplyContext(presentation, 0);

        Assert.AreEqual("reference", Assert.Throws<ArgumentNullException>(() => context.ReportCreated(null!)).ParamName);
        Assert.AreEqual("reference", Assert.Throws<ArgumentNullException>(() => context.ReportChanged(null!)).ParamName);
        Assert.AreEqual("reference", Assert.Throws<ArgumentNullException>(() => context.ReportDeleted(null!)).ParamName);
    }

    [TestMethod]
    public void Contexts_CheckTheirArguments()
    {
        using var presentation = Presentation.Create();

        Assert.Throws<ArgumentNullException>(() => new ValidationContext(null!, 0));
        Assert.Throws<ArgumentNullException>(() => new ApplyContext(null!, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ValidationContext(presentation, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ApplyContext(presentation, -1));
        Assert.AreEqual(7, new ValidationContext(presentation, 7).OperationIndex);
        Assert.AreSame(presentation, new ValidationContext(presentation, 7).Presentation);
    }

    [TestMethod]
    public void Module_RegistersItsDescriptorsAndTheEngineDispatchesWithoutReflection()
    {
        var module = new FakeTextModule();
        using var presentation = Presentation.Create();

        // What the registry and engine do: map op names to descriptors, read the operation with the descriptor's type info and dispatch.
        var byName = module.Operations.ToDictionary(static d => d.Name, StringComparer.Ordinal);
        OperationDescriptor descriptor = byName["setTitle"];
        var operation = (DeckOperation?)JsonSerializer.Deserialize("""{"title":"Plan","as":"t"}""", descriptor.JsonTypeInfo);
        Assert.IsNotNull(operation);
        Assert.AreEqual(descriptor.Name, operation.Op);
        descriptor.Validate(operation, new ValidationContext(presentation, 0));
        var context = new ApplyContext(presentation, 0);
        descriptor.Apply(operation, context);

        Assert.IsInstanceOfType<IOperationModule>(module);
        Assert.AreEqual("PowerSharp.Tests.FakeText", module.Name);
        Assert.AreEqual("setTitle,readDeck", string.Join(",", module.Operations.Select(static d => d.Name)));
        CollectionAssert.AreEqual(new[] { typeof(SetTitleOperation), typeof(ReadDeckOperation) }, module.Operations.Select(static d => d.OperationType).ToArray());
        Assert.IsTrue(byName["readDeck"].IsReadOnly);
        Assert.AreEqual("Plan", FakeTextModule.LastTitle);
        CollectionAssert.AreEqual(new[] { ElementRef.Deck }, context.Changed.ToArray());
    }

    [TestMethod]
    public void Module_EveryDescriptorNameMatchesTheOpOfItsType()
    {
        foreach (OperationDescriptor descriptor in new FakeTextModule().Operations)
        {
            var operation = (DeckOperation?)JsonSerializer.Deserialize(descriptor.Name == "setTitle" ? """{"title":""}""" : "{}", descriptor.JsonTypeInfo);

            Assert.IsNotNull(operation);
            Assert.AreEqual(descriptor.Name, operation.Op);
        }
    }

    private static JsonSerializerOptions CreatePolymorphicOptions(IReadOnlyList<OperationDescriptor> descriptors)
    {
        // The options must use the naming policy of the context: a source-generated context bound to other options names properties
        // by those options.
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = OperationTestJsonContext.Default.WithAddedModifier(typeInfo =>
            {
                if (typeInfo.Type != typeof(DeckOperation))
                {
                    return;
                }

                var polymorphism = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = "op" };
                foreach (OperationDescriptor descriptor in descriptors)
                {
                    polymorphism.DerivedTypes.Add(new JsonDerivedType(descriptor.OperationType, descriptor.Name));
                }

                typeInfo.PolymorphismOptions = polymorphism;
            }),
        };
    }

    private static OperationDescriptor<SetTitleOperation> CreateSetTitle(
        OperationFlags flags = OperationFlags.None,
        string name = "setTitle",
        string group = "Text",
        Func<JsonElement>? schema = null)
    {
        return new OperationDescriptor<SetTitleOperation>(
            name,
            group,
            flags,
            OperationTestJsonContext.Default.SetTitleOperation,
            schema ?? (static () => JsonElement.Parse(SetTitleSchema)),
            static (_, _) => { },
            static (_, _) => { });
    }
}

/// <summary>A fake area operation with one parameter.</summary>
internal sealed record SetTitleOperation() : DeckOperation("setTitle")
{
    /// <summary>Gets the new title.</summary>
    public string Title { get; init; } = string.Empty;
}

/// <summary>A fake read-only operation without parameters.</summary>
internal sealed record ReadDeckOperation() : DeckOperation("readDeck");

/// <summary>An operation whose JSON contract is a custom converter, so it is not a JSON object contract.</summary>
[JsonConverter(typeof(ConvertedOperationConverter))]
internal sealed record ConvertedOperation() : DeckOperation("converted");

/// <summary>An operation that passes any name to the base constructor.</summary>
/// <param name="Name">The name.</param>
internal sealed record AnyOperation(string Name) : DeckOperation(Name);

/// <summary>The converter of <see cref="ConvertedOperation"/>.</summary>
internal sealed class ConvertedOperationConverter : JsonConverter<ConvertedOperation>
{
    public override ConvertedOperation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Skip();
        return new ConvertedOperation();
    }

    public override void Write(Utf8JsonWriter writer, ConvertedOperation value, JsonSerializerOptions options)
    {
        writer.WriteStringValue("converted");
    }
}

/// <summary>A fake area module that registers its two operations explicitly.</summary>
internal sealed class FakeTextModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<SetTitleOperation>(
            "setTitle",
            "Text",
            OperationFlags.Idempotent,
            OperationTestJsonContext.Default.SetTitleOperation,
            static () => JsonElement.Parse("""{"type":"object"}"""),
            static (operation, _) => Assert.IsNotNull(operation.Title),
            static (operation, context) =>
            {
                LastTitle = operation.Title;
                context.ReportChanged(ElementRef.Deck);
            }),
        new OperationDescriptor<ReadDeckOperation>(
            "readDeck",
            "Deck",
            OperationFlags.ReadOnly | OperationFlags.Idempotent,
            OperationTestJsonContext.Default.ReadDeckOperation,
            static () => JsonElement.Parse("""{"type":"object"}"""),
            static (_, _) => { },
            static (_, _) => { }),
    ];

    public static string? LastTitle { get; private set; }

    public string Name => "PowerSharp.Tests.FakeText";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;
}

/// <summary>The source-generated context of the fake operations: no reflection-based serialization.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SetTitleOperation))]
[JsonSerializable(typeof(ReadDeckOperation))]
[JsonSerializable(typeof(ConvertedOperation))]
[JsonSerializable(typeof(DeckOperation))]
internal sealed partial class OperationTestJsonContext : JsonSerializerContext;
