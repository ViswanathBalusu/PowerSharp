// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// The operation test kit (T38.03.08, FR-AIX-142, TR-AIX-002): area test projects use it to assert, in a few lines per case, the four
/// things every operation must have tests for: a valid apply, each validation error, dry-run equality and rollback.
/// </summary>
/// <remarks>
/// <para>
/// A kit wraps an <see cref="OperationEngine"/> over the operations of the area's <see cref="IOperationModule"/>. Each method applies a
/// batch the way a host does and returns what to assert on:
/// </para>
/// <code>
/// var kit = OperationTestKit.For(new TextModule());
///
/// // valid apply
/// kit.Apply(deck, new SetTextOperation { Target = shapeRef, Text = "Hello" }).Applied().Changed(0, shapeRef);
///
/// // each validation error: code, pointer, target, expected, found (validation runs as a dry run, so the deck stays as it is)
/// kit.Validate(deck, new SetTextOperation { Target = missingRef, Text = "x" })
///     .Rejected().Error("PSA3803").At("/ops/0/target").Target(missingRef).Expected("a ref such as slide:257/shape:4");
///
/// // dry-run equality
/// kit.DryRunEqualsRealRun(CreateDeck, new AddNoteOperation { Slide = slideRef, Text = "n" });
///
/// // rollback: the second operation fails, so the first is undone and the model and version are as they were
/// kit.RollsBack(deck, firstValidOperation, secondInvalidOperation).Error("PSA3803");
/// </code>
/// <para>
/// The checks that compare the model use <see cref="DeckStateDump"/>, which reads every field of the model, so a rollback that misses a
/// property, a node, a preserved payload or a collection order fails the test; <see cref="WithSnapshot"/> replaces it.
/// </para>
/// <para>
/// <b>Known gap.</b> ID allocators are not journaled (spec 38 open question 9), so a dry run followed by a real run on the same deck can
/// hand out different IDs to created elements. <see cref="DryRunEqualsRealRun(Func{Presentation}, DeckOperation[])"/> therefore runs the
/// two on two identical decks, which is exact for every operation; <see cref="DryRunThenRealRun(Presentation, DeckOperation[])"/> uses
/// one deck and only suits operations that create nothing.
/// </para>
/// </remarks>
public sealed class OperationTestKit
{
    private readonly Func<Presentation, string>? _snapshot;

    /// <summary>Creates a kit over an engine, for example one with the step resolvers of an area module.</summary>
    /// <param name="engine">The engine.</param>
    /// <exception cref="ArgumentNullException"><paramref name="engine"/> is <see langword="null"/>.</exception>
    public OperationTestKit(OperationEngine engine)
        : this(engine, null)
    {
    }

    private OperationTestKit(OperationEngine engine, Func<Presentation, string>? snapshot)
    {
        ArgumentNullException.ThrowIfNull(engine);
        Engine = engine;
        _snapshot = snapshot;
    }

    /// <summary>Gets the engine the kit applies batches with.</summary>
    public OperationEngine Engine { get; }

    /// <summary>Creates a kit over a registry of the given modules and the core ref resolver.</summary>
    /// <param name="modules">The modules whose operations the test applies.</param>
    /// <returns>The kit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="modules"/> or a module is <see langword="null"/>.</exception>
    public static OperationTestKit For(params IOperationModule[] modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        var builder = new OperationRegistryBuilder();
        foreach (IOperationModule module in modules)
        {
            _ = builder.Add(module);
        }

        return new OperationTestKit(new OperationEngine(builder.Build()));
    }

    /// <summary>Returns a kit that compares the model with another description of its state, such as the bytes of the saved file.</summary>
    /// <param name="snapshot">Describes the state of a presentation as text; equal states give equal text, and the function is called before and after a batch.</param>
    /// <returns>A new kit with the same engine.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    public OperationTestKit WithSnapshot(Func<Presentation, string> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new OperationTestKit(Engine, snapshot);
    }

    // ------------------------------------------------------------------ valid apply and validation errors

    /// <summary>Applies typed operations with <see cref="ApplyOptions.Default"/> (atomic, real run).</summary>
    /// <param name="deck">The presentation to change.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The outcome to assert on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    public OperationOutcome Apply(Presentation deck, params DeckOperation[] operations)
    {
        return Apply(deck, ApplyOptions.Default, operations);
    }

    /// <summary>Applies typed operations with the given options.</summary>
    /// <param name="deck">The presentation to change.</param>
    /// <param name="options">The options.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The outcome to assert on.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OperationOutcome Apply(Presentation deck, ApplyOptions options, params DeckOperation[] operations)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operations);
        return Run(deck, () => Engine.Apply(deck, operations, options));
    }

    /// <summary>Applies a JSON request, the route of an agent: it is read strictly and its operations are checked as they were sent.</summary>
    /// <param name="deck">The presentation to change.</param>
    /// <param name="json">The request envelope (spec 38 section 6.2).</param>
    /// <returns>The outcome to assert on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> or <paramref name="json"/> is <see langword="null"/>.</exception>
    public OperationOutcome ApplyJson(Presentation deck, string json)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(json);
        return Run(deck, () => Engine.ApplyJson(deck, json));
    }

    /// <summary>
    /// Validates typed operations as a dry run: everything the real run would find is reported, and the deck must stay as it is, which the
    /// method asserts. Use it for the error cases, so that a case cannot disturb the next one.
    /// </summary>
    /// <param name="deck">The presentation the operations are meant for.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The outcome to assert on.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    public OperationOutcome Validate(Presentation deck, params DeckOperation[] operations)
    {
        return Validate(deck, ApplyOptions.Default, operations);
    }

    /// <summary>Validates typed operations as a dry run with the given options (the dry-run flag is set by the kit).</summary>
    /// <param name="deck">The presentation the operations are meant for.</param>
    /// <param name="options">The options, such as a non-atomic batch or a version guard.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The outcome to assert on.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OperationOutcome Validate(Presentation deck, ApplyOptions options, params DeckOperation[] operations)
    {
        ArgumentNullException.ThrowIfNull(options);
        OperationOutcome outcome = Apply(deck, options with { DryRun = true }, operations);
        _ = outcome.DryRun().ModelUnchanged();
        return outcome;
    }

    // ------------------------------------------------------------------ dry-run equality

    /// <summary>
    /// Asserts that a dry run leaves a deck as it is and reports exactly what the real run reports, by running the batch as a dry run on
    /// one deck and for real on another, both made by <paramref name="createDeck"/>. Both decks are disposed afterwards.
    /// </summary>
    /// <param name="createDeck">Creates a deck; every call must return the same content with the same ID seed, so that created elements get the same refs.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The two results, for further expectations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="createDeck"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    public DryRunReport DryRunEqualsRealRun(Func<Presentation> createDeck, params DeckOperation[] operations)
    {
        return DryRunEqualsRealRun(createDeck, ApplyOptions.Default, operations);
    }

    /// <summary>Asserts dry-run equality with the given options (the dry-run flag is set by the kit).</summary>
    /// <param name="createDeck">Creates a deck; every call must return the same content with the same ID seed.</param>
    /// <param name="options">The options, such as a non-atomic batch.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The two results, for further expectations.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public DryRunReport DryRunEqualsRealRun(Func<Presentation> createDeck, ApplyOptions options, params DeckOperation[] operations)
    {
        ArgumentNullException.ThrowIfNull(createDeck);
        using Presentation dryDeck = createDeck();
        using Presentation realDeck = createDeck();
        return DryRunEqualsRealRun(dryDeck, realDeck, options, operations);
    }

    /// <summary>
    /// Asserts dry-run equality on two decks that the caller made alike and keeps, for example to look at the real run's deck afterwards. The
    /// dry run must leave <paramref name="dryDeck"/> and its version as they were and report what the real run on
    /// <paramref name="realDeck"/> reports: status, version before, per-operation status and refs, and every field of every error.
    /// </summary>
    /// <param name="dryDeck">The deck the dry run runs on.</param>
    /// <param name="realDeck">The deck the real run runs on, a copy of <paramref name="dryDeck"/>.</param>
    /// <param name="options">The options (the dry-run flag is set by the kit).</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The two results, for further expectations.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public DryRunReport DryRunEqualsRealRun(Presentation dryDeck, Presentation realDeck, ApplyOptions options, params DeckOperation[] operations)
    {
        ArgumentNullException.ThrowIfNull(dryDeck);
        ArgumentNullException.ThrowIfNull(realDeck);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operations);
        if (ReferenceEquals(dryDeck, realDeck))
        {
            throw new ArgumentException("Pass two decks; for one deck use DryRunThenRealRun.", nameof(realDeck));
        }

        OperationOutcome dry = Apply(dryDeck, options with { DryRun = true }, operations).DryRun().ModelUnchanged();
        OperationOutcome real = Apply(realDeck, options with { DryRun = false }, operations);
        if (real.Result.IsDryRun)
        {
            Assert.Fail("The real run reported itself as a dry run.");
        }

        AssertSameResult(dry.Result, real.Result, includeVersionAfter: false);
        return new DryRunReport(dry.Result, real.Result);
    }

    /// <summary>
    /// Asserts dry-run equality on one deck: a dry run leaves it as it is, and the real run that follows reports the same. It suits
    /// operations that create nothing; because ID allocators are not journaled (spec 38 open question 9), the refs of created elements can differ.
    /// </summary>
    /// <param name="deck">The presentation.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The two results, for further expectations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    public DryRunReport DryRunThenRealRun(Presentation deck, params DeckOperation[] operations)
    {
        return DryRunThenRealRun(deck, ApplyOptions.Default, operations);
    }

    /// <summary>Asserts dry-run equality on one deck with the given options (the dry-run flag is set by the kit).</summary>
    /// <param name="deck">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <param name="operations">The operations, in batch order.</param>
    /// <returns>The two results, for further expectations.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public DryRunReport DryRunThenRealRun(Presentation deck, ApplyOptions options, params DeckOperation[] operations)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operations);
        OperationOutcome dry = Apply(deck, options with { DryRun = true }, operations).DryRun().ModelUnchanged();
        OperationOutcome real = Apply(deck, options with { DryRun = false }, operations);
        AssertSameResult(dry.Result, real.Result, includeVersionAfter: false);
        return new DryRunReport(dry.Result, real.Result);
    }

    // ------------------------------------------------------------------ rollback

    /// <summary>
    /// Applies an atomic batch that must fail and asserts that it is rolled back (FR-AIX-031, FR-AIX-139, FR-AIX-140): the status is
    /// <see cref="ApplyStatus.Rejected"/>, no operation stays applied, the model is exactly as it was, the version is the one before. Put a valid operation before the failing one, so that something has to be undone.
    /// </summary>
    /// <param name="deck">The presentation to change.</param>
    /// <param name="operations">The operations; at least one of them fails validation or its applier throws.</param>
    /// <returns>The outcome, to assert which error caused the rollback.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="deck"/> or <paramref name="operations"/> is <see langword="null"/>.</exception>
    public OperationOutcome RollsBack(Presentation deck, params DeckOperation[] operations)
    {
        OperationOutcome outcome = Apply(deck, ApplyOptions.Default with { Atomic = true, DryRun = false }, operations);
        _ = outcome.Rejected();
        if (outcome.Result.Operations.Any(static operation => operation.Status == OperationStatus.Applied))
        {
            Assert.Fail("A rejected batch must leave no operation applied." + Environment.NewLine + outcome.Describe());
        }

        return outcome.ModelUnchanged();
    }

    // ------------------------------------------------------------------ internals

    private static void AssertSameResult(ApplyResult dry, ApplyResult real, bool includeVersionAfter)
    {
        string expected = ApplyResultText.Fingerprint(real, includeVersionAfter);
        string actual = ApplyResultText.Fingerprint(dry, includeVersionAfter);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            Assert.Fail(
                "The dry run did not report what the real run reports." + Environment.NewLine + "Real run:" + Environment.NewLine + expected
                    + Environment.NewLine + "Dry run:" + Environment.NewLine + actual);
        }
    }

    private OperationOutcome Run(Presentation deck, Func<ApplyResult> apply)
    {
        Func<Presentation, string> snapshot = _snapshot ?? new DeckStateDump().Dump;
        string before = snapshot(deck);
        long version = deck.Version;
        ApplyResult result = apply();
        return new OperationOutcome(deck, result, snapshot, before, version);
    }
}
