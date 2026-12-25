// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Import;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>What the tests of the slide, section and deck operations share: one deck, and the comparison of an operation with its typed calls.</summary>
internal static class DocumentOps
{
    // Slides A, B and C of ImportDecks; the section "One" holds A, the section "Two" the others.
    private static readonly byte[] s_package = Package();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> s_canonical = new();
    private static readonly Lazy<string> s_untouched = new(static () =>
    {
        using Presentation deck = Deck();
        return Describe(ImportDecks.Save(deck));
    });

    public static OperationEngine Engine { get; } = new(OperationRegistry.Core);

    /// <summary>Gets the kit; it compares saved files, because undone slide changes leave filled caches and dirty marks in the model.</summary>
    public static OperationTestKit Kit { get; } = new OperationTestKit(Engine).WithSnapshot(static deck => Describe(ImportDecks.Save(deck)));

    public static Presentation Deck()
    {
        return Presentation.Load(s_package);
    }

    /// <summary>Writes the refs of the deck for @A, @B, @C (slides), @1, @2 (sections) and @M (the master).</summary>
    public static string Json(string json)
    {
        using Presentation deck = Deck();
        return json.Replace("@A", RefOf(deck, 0), StringComparison.Ordinal).Replace("@B", RefOf(deck, 1), StringComparison.Ordinal).Replace("@C", RefOf(deck, 2), StringComparison.Ordinal)
            .Replace("@1", "section:1", StringComparison.Ordinal).Replace("@2", "section:2", StringComparison.Ordinal).Replace("@M", ElementRef.Of(deck.Masters[0]).ToString(), StringComparison.Ordinal);
    }

    public static IReadOnlyList<DeckOperation> Read(string json)
    {
        return RequestReader.Read("{ \"ops\": [ " + Json(json) + " ] }", OperationRegistry.Core, null).Request?.Operations ?? throw new AssertFailedException("The request cannot be read.");
    }

    /// <summary>Applies operations as JSON and as a dry run, compares the saved file with that of the typed calls, and undoes and redoes the batch.</summary>
    public static ApplyResult Same(string json, Action<Presentation> typed, ApplyOptions? options = null)
    {
        options ??= ApplyOptions.Default;
        IReadOnlyList<DeckOperation> operations = Read(json);
        _ = Kit.DryRunEqualsRealRun(Deck, options, [.. operations]);

        using Presentation deck = Deck();
        ApplyResult result = options == ApplyOptions.Default ? Engine.ApplyJson(deck, "{ \"ops\": [ " + Json(json) + " ] }") : Engine.Apply(deck, operations, options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        using Presentation other = Deck();
        typed(other);
        byte[] expected = ImportDecks.Save(other);
        byte[] actual = ImportDecks.Save(deck);
        CollectionAssert.AreEqual(expected, actual, "The operation and the typed calls save different bytes: " + Difference(expected, actual));

        // Saving can fill caches of the model, so undo runs on a deck that was not saved.
        using Presentation undone = Deck();
        _ = undone.EnableHistory(HistoryOptions.Default);
        _ = Engine.Apply(undone, operations, options);
        Assert.IsNotNull(undone.History!.Undo());
        Assert.AreEqual(s_untouched.Value, Describe(ImportDecks.Save(undone)), "Undo does not give the old file back.");
        Assert.IsNotNull(undone.History.Redo());
        Assert.AreEqual(Describe(expected), Describe(ImportDecks.Save(undone)), "Redo does not give the new file back.");
        return result;
    }

    /// <summary>Applies operations that must be refused with one error, and checks that the deck stays as it is.</summary>
    public static OpError Error(string json, string code, string path, ApplyOptions? options = null)
    {
        using Presentation deck = Deck();
        ApplyResult result = Kit.RollsBack(deck, options ?? ApplyOptions.Default, [.. Read(json)]);
        Assert.HasCount(1, result.Errors, ErrorText(result));
        OpError error = result.Errors[0];
        Assert.AreEqual(code, error.Code, ErrorText(result));
        StringAssert.EndsWith(error.JsonPointer, path, StringComparison.Ordinal);
        Assert.IsFalse(string.IsNullOrEmpty(error.Hint), "The error has no hint.");
        return error;
    }

    public static string ErrorText(ApplyResult result)
    {
        return string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message + " " + error.Hint));
    }

    public static string[] Codes(ApplyResult result)
    {
        return [.. result.Operations.SelectMany(static operation => operation.Diagnostics).Select(static diagnostic => diagnostic.Code)];
    }

    // Rolls back with options, which the kit takes only for the other checks.
    private static ApplyResult RollsBack(this OperationTestKit kit, Presentation deck, ApplyOptions options, DeckOperation[] operations)
    {
        long version = deck.Version;
        ApplyResult result = kit.Engine.Apply(deck, operations, options);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(s_untouched.Value, Describe(ImportDecks.Save(deck)), "A rejected batch changed the deck.");
        return result;
    }

    private static string Difference(byte[] expected, byte[] actual)
    {
        string[] names = [.. ObjectDecks.PartNames(expected).Union(ObjectDecks.PartNames(actual))];
        string[] both = [.. ObjectDecks.PartNames(expected).Intersect(ObjectDecks.PartNames(actual))];
        return string.Join(", ", names.Where(name => !both.Contains(name) || !ObjectDecks.Part(expected, name).AsSpan().SequenceEqual(ObjectDecks.Part(actual, name))));
    }

    // One line for each part, so that a failure names what differs. XML is compared without namespace declarations: a save copies the bytes of a part that did not change and
    // writes a part anew when it did, also when the change was taken back.
    internal static string Describe(byte[] package)
    {
        return string.Join('\n', ObjectDecks.PartNames(package).Select(name => name + " " + HashOf(package, name)));
    }

    // Most parts are the same in every save of the deck, so the hash of the canonical form is kept for the bytes of a part.
    private static string HashOf(byte[] package, string name)
    {
        byte[] part = ObjectDecks.Part(package, name);
        string raw = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(part));
        return name.EndsWith(".xml", StringComparison.Ordinal)
            ? s_canonical.GetOrAdd(raw, _ => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ObjectDecks.Canonical(package, name)))))
            : raw;
    }

    private static string RefOf(Presentation deck, int index)
    {
        return ElementRef.Of(deck.Slides[index]).ToString();
    }

    private static byte[] Package()
    {
        using Presentation deck = ImportDecks.Create();
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = deck.Sections.Add("Two", deck.Slides[1]);
        return ImportDecks.Save(deck);
    }
}
