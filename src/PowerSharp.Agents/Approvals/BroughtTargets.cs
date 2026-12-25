// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Themes;
using PowerSharp.Ai;
using PowerSharp.Formats;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Agents;

/// <summary>
/// Finds out whether a batch brings a target outside the deck from another presentation (D-166). The arguments of such a batch name slides or a theme and show nothing of what is
/// in them, and a target can be anywhere: in a shape, the notes, a layout, the theme, a chart, a film or a linked object. So the batch is made on a copy of the deck, and the file
/// that the copy would be is compared with the file that the deck is now. What the file has is what an office application finds, whether the model knows it or not.
/// </summary>
/// <param name="session">The settings of the session of the deck.</param>
internal sealed class BroughtTargets(PresentationSessionOptions session)
{
    private const string ActionScheme = "ppaction:";

    // What a link does within the show. Every other action opens or runs something, also one that is not known here.
    private static readonly string[] s_harmlessActions = ["noaction", "hlinkshowjump", "hlinksldjump", "media", "customshow"];

    /// <summary>Tells whether a batch can bring something from another presentation: the operations that take one as their source, and a log, which can have them in it.</summary>
    internal static bool CanBring(IReadOnlyList<DeckOperation> operations)
    {
        return operations.Any(static operation => operation is ImportSlidesOperation or ApplyDesignOperation or ApplyThemeOperation { Theme.BuiltIn: null } or ReplayOperationLogOperation);
    }

    /// <summary>Compares the deck with what the batch makes of it.</summary>
    /// <param name="save">Writes the deck as it is to a stream.</param>
    /// <param name="batch">The batch, which was accepted when it was tried.</param>
    /// <param name="sources">The decks that the batch takes something from.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether it brings such a target. Also <see langword="true"/> when that cannot be found out: nobody can then say that there is none.</returns>
    internal async ValueTask<bool> FindAsync(
        Func<Stream, ValueTask> save, ApplyRequest batch, IReadOnlyDictionary<string, Presentation> sources, CancellationToken cancellationToken)
    {
        try
        {
            if (await AreCleanAsync(batch, sources, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            var before = SpoolFile.Create();
            await using (before.ConfigureAwait(false))
            {
                await save(before.Rewind()).ConfigureAwait(false);
                Dictionary<string, int> known = Read(before.Rewind(), cancellationToken);
                Presentation copy = await LoadAsync(before, cancellationToken).ConfigureAwait(false);
                await using (copy.ConfigureAwait(false))
                {
                    if (!Apply(copy, batch, sources, cancellationToken))
                    {
                        return true;
                    }

                    return (await ReadAsync(copy, cancellationToken).ConfigureAwait(false)).Any(target => target.Value > known.GetValueOrDefault(target.Key));
                }
            }
        }
        catch (Exception exception) when (exception is PowerSharpException or XmlException or InvalidDataException)
        {
            return true;
        }
    }

    // Most presentations have no such target at all, which is quicker to see than what a batch makes of a large deck.
    private async ValueTask<bool> AreCleanAsync(ApplyRequest batch, IReadOnlyDictionary<string, Presentation> sources, CancellationToken cancellationToken)
    {
        foreach (DeckOperation operation in batch.Operations)
        {
            if (CanBring([operation]) && !(AttachedDecks.NameOf(operation) is { } name && sources.ContainsKey(name)))
            {
                // It takes a file that is embedded in the deck, or it is a log.
                return false;
            }
        }

        foreach (Presentation source in sources.Values)
        {
            if ((await ReadAsync(source, cancellationToken).ConfigureAwait(false)).Count > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Loads a presentation of its own from a file that a deck was written to.</summary>
    internal ValueTask<Presentation> LoadAsync(SpoolFile file, CancellationToken cancellationToken)
    {
        return Presentation.LoadAsync(file.Rewind(), new LoadOptions { Limits = session.Limits, SourceAccess = SourceAccess.CopyToTemp }, cancellationToken);
    }

    private bool Apply(Presentation copy, ApplyRequest batch, IReadOnlyDictionary<string, Presentation> sources, CancellationToken cancellationToken)
    {
        ApplyOptions given = batch.Options;
        ApplyResult result = new OperationEngine(session.Operations).Apply(
            copy,
            batch.Operations,
            given with
            {
                DryRun = false,
                IfMatchVersion = null,
                Lint = false,
                ReturnDiff = false,
                Layout = ReferenceEquals(given.Layout, LayoutServices.None) ? session.Layout : given.Layout,
                Resources = given.Resources ?? session.Resources,
                SourceDecks = sources,
                Progress = null,
            },
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result.Status != ApplyStatus.Rejected && !result.Operations.Any(HasSkippedEntries);
    }

    // A log can go on after an entry that fails. One that fails on the copy can work on the deck: the copy does not know an embedded presentation as a blob before somebody reads it.
    private static bool HasSkippedEntries(OperationResult result)
    {
        return result.Data is { ValueKind: JsonValueKind.Object } data && data.TryGetProperty("conflicts", out JsonElement conflicts)
            && conflicts.ValueKind == JsonValueKind.Array && conflicts.GetArrayLength() > 0;
    }

    private async ValueTask<Dictionary<string, int>> ReadAsync(Presentation deck, CancellationToken cancellationToken)
    {
        var file = SpoolFile.Create();
        await using (file.ConfigureAwait(false))
        {
            await deck.SaveAsync(file.Rewind(), DocumentFormat.Pptx, cancellationToken: cancellationToken).ConfigureAwait(false);
            return Read(file.Rewind(), cancellationToken);
        }
    }

    // How often a file has each target.
    private Dictionary<string, int> Read(Stream file, CancellationToken cancellationToken)
    {
        var targets = new Dictionary<string, int>(StringComparer.Ordinal);
        using var scope = new OperationScope(session.Limits, DiagnosticsOptions.Default.CreateReporter(), cancellation: cancellationToken);
        return scope.Run(operation =>
        {
            using var package = OpcPackage.Open(file, PackageReadOptions.Default, operation);
            AddLinks(package.Relationships, targets);
            foreach (OpcPart part in package.Parts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddLinks(part.Relationships, targets);
                if (part.ContentType.Contains("activeX+xml", StringComparison.OrdinalIgnoreCase))
                {
                    // It names a program of the computer that shows the slide.
                    Add(targets, "control");
                }

                if (part.ContentType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase))
                {
                    AddActions(part, operation, targets);
                }
            }

            return targets;
        });
    }

    private static void AddLinks(RelationshipCollection relationships, Dictionary<string, int> targets)
    {
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                Add(targets, "link " + relationship.Type + " " + relationship.Target);
            }
        }
    }

    // Actions that have no relationship, such as a macro, and an effect that activates an embedded object while the slide is shown.
    private static void AddActions(OpcPart part, OperationScope scope, Dictionary<string, int> targets)
    {
        using Stream content = part.OpenRead();
        using XmlReader reader = SafeXml.CreateReader(content, SafeXmlReaderOptions.Default, scope, part.Name.Value);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.GetAttribute("action") is { } action && IsOutside(action.Trim()))
            {
                Add(targets, "action " + action);
            }

            if (reader.LocalName == "cmd" && reader.GetAttribute("type") == "verb")
            {
                Add(targets, "verb " + reader.GetAttribute("cmd"));
            }
        }
    }

    private static bool IsOutside(string action)
    {
        if (!action.StartsWith(ActionScheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string name = action[ActionScheme.Length..].TrimStart('/');
        int end = name.IndexOf('?', StringComparison.Ordinal);
        return !s_harmlessActions.Contains(end < 0 ? name : name[..end], StringComparer.OrdinalIgnoreCase);
    }

    private static void Add(Dictionary<string, int> targets, string target)
    {
        targets[target] = targets.GetValueOrDefault(target) + 1;
    }
}
