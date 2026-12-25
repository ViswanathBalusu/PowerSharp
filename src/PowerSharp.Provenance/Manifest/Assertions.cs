// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Manifest;

/// <summary>
/// IPTC digital source type URIs (the NewsCodes <c>digitalsourcetype</c> vocabulary) for the <c>digitalSourceType</c> of
/// a C2PA action.
/// </summary>
public static class DigitalSourceTypes
{
    private const string Base = "http://cv.iptc.org/newscodes/digitalsourcetype/";

    /// <summary>The asset was captured by a digital device.</summary>
    public const string DigitalCapture = Base + "digitalCapture";

    /// <summary>The asset was created by a human with digital tools.</summary>
    public const string DigitalCreation = Base + "digitalCreation";

    /// <summary>The asset was edited by a human.</summary>
    public const string HumanEdits = Base + "humanEdits";

    /// <summary>The asset is a composite of several sources.</summary>
    public const string Composite = Base + "composite";

    /// <summary>The asset is a composite that includes synthetic elements.</summary>
    public const string CompositeSynthetic = Base + "compositeSynthetic";

    /// <summary>The asset was created by an algorithm that was not trained on sampled content.</summary>
    public const string AlgorithmicMedia = Base + "algorithmicMedia";

    /// <summary>The asset was created by a trained algorithmic model (generative AI).</summary>
    public const string TrainedAlgorithmicMedia = Base + "trainedAlgorithmicMedia";

    /// <summary>The asset is a composite that includes trained algorithmic media.</summary>
    public const string CompositeWithTrainedAlgorithmicMedia = Base + "compositeWithTrainedAlgorithmicMedia";

    /// <summary>The asset was algorithmically enhanced.</summary>
    public const string AlgorithmicallyEnhanced = Base + "algorithmicallyEnhanced";

    /// <summary>The asset was created from data by a non-trained algorithm.</summary>
    public const string DataDrivenMedia = Base + "dataDrivenMedia";

    /// <summary>The asset is a screen capture.</summary>
    public const string ScreenCapture = Base + "screenCapture";
}

/// <summary>
/// An assertion of a C2PA manifest: a labelled statement that the claim covers by hashed URI. The assertion types of this
/// library are <see cref="ActionsAssertion"/>, <see cref="IngredientAssertion"/>, <see cref="CreativeWorkAssertion"/>
/// and the generic <see cref="CborAssertion"/>.
/// </summary>
[ModelHierarchy]
public abstract class ManifestAssertion
{
    private protected ManifestAssertion(string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        if (label.Contains('/', StringComparison.Ordinal) || label.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("A label must not contain '/' or U+0000.", nameof(label));
        }

        Label = label;
    }

    /// <summary>Gets the assertion label, for example <c>c2pa.actions.v2</c>. A second assertion with the same label is stored as <c>label__1</c>, a third as <c>label__2</c>.</summary>
    public string Label { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Label;
    }

    /// <summary>Builds the assertion superbox under its final label.</summary>
    internal abstract JumbfBox Build(string finalLabel, ManifestBuildContext context);

    /// <summary>Builds a superbox of content type CBOR with one CBOR box, as every <c>c2pa.*</c> assertion is stored.</summary>
    private protected static JumbfBox BuildCborBox(string finalLabel, CborValue value)
    {
        return JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.Cbor, finalLabel, requestable: true),
            [JumbfBox.CreateCbor(CborCodec.Encode(value))]);
    }
}

/// <summary>An assertion with caller-built CBOR content, for assertion types this library has no dedicated class for (for example a hard binding).</summary>
public sealed class CborAssertion : ManifestAssertion
{
    /// <summary>Initializes an assertion.</summary>
    /// <param name="label">The assertion label.</param>
    /// <param name="value">The assertion content.</param>
    public CborAssertion(string label, CborValue value)
        : base(label)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>Gets the assertion content.</summary>
    public CborValue Value { get; }

    internal override JumbfBox Build(string finalLabel, ManifestBuildContext context)
    {
        return BuildCborBox(finalLabel, Value);
    }
}

/// <summary>How an ingredient relates to the asset a manifest describes (C2PA <c>relationship</c>).</summary>
public enum IngredientRelationship
{
    /// <summary>The asset was derived from the ingredient (<c>parentOf</c>).</summary>
    ParentOf = 0,

    /// <summary>The ingredient is a component of the asset (<c>componentOf</c>).</summary>
    ComponentOf = 1,

    /// <summary>The ingredient was an input to a process that produced the asset (<c>inputTo</c>).</summary>
    InputTo = 2,
}

/// <summary>
/// An ingredient assertion (<c>c2pa.ingredient.v3</c>): an asset that went into this one. When <see cref="Manifest"/> is
/// set, the ingredient's own manifest is stored in the manifest store ahead of the active manifest and the assertion
/// refers to it and to its claim signature by hashed URI.
/// </summary>
public sealed class IngredientAssertion : ManifestAssertion
{
    /// <summary>The label of an ingredient assertion.</summary>
    public const string AssertionLabel = "c2pa.ingredient.v3";

    /// <summary>Initializes an ingredient.</summary>
    /// <param name="relationship">How the ingredient relates to the asset.</param>
    /// <param name="title">The <c>dc:title</c> of the ingredient, or <see langword="null"/> to take the title of its manifest.</param>
    /// <param name="format">The <c>dc:format</c> (media type) of the ingredient, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="relationship"/> is not a defined value.</exception>
    public IngredientAssertion(IngredientRelationship relationship, string? title = null, string? format = null)
        : base(AssertionLabel)
    {
        if (!Enum.IsDefined(relationship))
        {
            throw new ArgumentOutOfRangeException(nameof(relationship));
        }

        Relationship = relationship;
        Title = title;
        Format = format;
    }

    /// <summary>Gets how the ingredient relates to the asset.</summary>
    public IngredientRelationship Relationship { get; }

    /// <summary>Gets the <c>dc:title</c> of the ingredient, or <see langword="null"/>.</summary>
    public string? Title { get; }

    /// <summary>Gets the <c>dc:format</c> (media type) of the ingredient, or <see langword="null"/>.</summary>
    public string? Format { get; }

    /// <summary>Gets the <c>instanceID</c> of the ingredient. When <see langword="null"/> and <see cref="Manifest"/> is set, the instance ID of that manifest is used.</summary>
    public string? InstanceId { get; init; }

    /// <summary>Gets the ingredient's own manifest, or <see langword="null"/> for an ingredient without provenance.</summary>
    public ProvenanceManifest? Manifest { get; init; }

    /// <summary>
    /// Gets the manifest store that the ingredient already has, as it was read from its file, or empty. Its manifests go into the new store unchanged, with their own signatures, and the
    /// assertion refers to the active one of them. It is not checked here: use <see cref="Verification.ProvenanceVerifier"/>. It cannot be combined with <see cref="Manifest"/>.
    /// </summary>
    public ReadOnlyMemory<byte> ManifestStore { get; init; }

    /// <summary>Gets the limits for reading <see cref="ManifestStore"/>, or <see langword="null"/> for the default ones.</summary>
    internal JumbfReaderOptions? ReaderOptions { get; init; }

    internal override JumbfBox Build(string finalLabel, ManifestBuildContext context)
    {
        string? title = Title ?? Manifest?.Title;
        string? instanceId = InstanceId ?? Manifest?.InstanceId;
        List<KeyValuePair<string, CborValue>> entries =
        [
            new("relationship", CborValue.FromText(RelationshipName(Relationship))),
        ];
        if (title is not null)
        {
            entries.Add(new("dc:title", CborValue.FromText(title)));
        }

        if (Format is not null)
        {
            entries.Add(new("dc:format", CborValue.FromText(Format)));
        }

        if (instanceId is not null)
        {
            entries.Add(new("instanceID", CborValue.FromText(instanceId)));
        }

        if (context.TryGetNestedManifest(this, out NestedManifestReference? nested))
        {
            entries.Add(new("activeManifest", nested.Manifest.ToCbor()));
            entries.Add(new("claimSignature", nested.ClaimSignature.ToCbor()));
        }

        return BuildCborBox(finalLabel, CborValue.CreateTextMap(entries));
    }

    private static string RelationshipName(IngredientRelationship relationship)
    {
        return relationship switch
        {
            IngredientRelationship.ParentOf => "parentOf",
            IngredientRelationship.ComponentOf => "componentOf",
            _ => "inputTo",
        };
    }
}

/// <summary>One action of an <see cref="ActionsAssertion"/>.</summary>
public sealed class ManifestAction
{
    /// <summary>The action name of an asset's creation.</summary>
    public const string CreatedName = "c2pa.created";

    /// <summary>The action name of a generalized edit.</summary>
    public const string EditedName = "c2pa.edited";

    /// <summary>The action name of opening a parent ingredient.</summary>
    public const string OpenedName = "c2pa.opened";

    /// <summary>The action name of placing a component ingredient.</summary>
    public const string PlacedName = "c2pa.placed";

    private readonly IngredientAssertion[] _ingredients;

    /// <summary>Initializes an action.</summary>
    /// <param name="name">The action name, for example <see cref="EditedName"/>.</param>
    /// <param name="digitalSourceType">An IPTC digital source type URI (see <see cref="DigitalSourceTypes"/>), or <see langword="null"/>.</param>
    /// <param name="when">When the action happened, or <see langword="null"/> to use the clock of the <see cref="ManifestStoreWriter"/>. The time is written in UTC to whole seconds.</param>
    /// <param name="softwareAgent">The software that performed the action, or <see langword="null"/> for the claim generator of the manifest.</param>
    /// <param name="description">A human-readable description, or <see langword="null"/>.</param>
    /// <param name="ingredients">The ingredient assertions the action refers to (they must be assertions of the same manifest), or <see langword="null"/>.</param>
    public ManifestAction(
        string name,
        string? digitalSourceType = null,
        DateTimeOffset? when = null,
        ClaimGeneratorInfo? softwareAgent = null,
        string? description = null,
        IEnumerable<IngredientAssertion>? ingredients = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        List<IngredientAssertion> list = [];
        if (ingredients is not null)
        {
            foreach (IngredientAssertion ingredient in ingredients)
            {
                ArgumentNullException.ThrowIfNull(ingredient, nameof(ingredients));
                list.Add(ingredient);
            }
        }

        Name = name;
        DigitalSourceType = digitalSourceType;
        When = when;
        SoftwareAgent = softwareAgent;
        Description = description;
        _ingredients = [.. list];
    }

    /// <summary>Gets the action name.</summary>
    public string Name { get; }

    /// <summary>Gets the IPTC digital source type URI, or <see langword="null"/>.</summary>
    public string? DigitalSourceType { get; }

    /// <summary>Gets when the action happened, or <see langword="null"/> to use the writer's clock.</summary>
    public DateTimeOffset? When { get; }

    /// <summary>Gets the software that performed the action, or <see langword="null"/> for the claim generator of the manifest.</summary>
    public ClaimGeneratorInfo? SoftwareAgent { get; }

    /// <summary>Gets the human-readable description, or <see langword="null"/>.</summary>
    public string? Description { get; }

    /// <summary>Gets the ingredient assertions the action refers to.</summary>
    public IReadOnlyList<IngredientAssertion> Ingredients => _ingredients;

    /// <summary>Creates a <c>c2pa.created</c> action, which must be the first action of a manifest that does not start from an ingredient.</summary>
    /// <param name="digitalSourceType">The IPTC digital source type URI; see <see cref="DigitalSourceTypes"/>.</param>
    /// <param name="when">When the asset was created, or <see langword="null"/> to use the writer's clock.</param>
    /// <param name="softwareAgent">The software that created the asset, or <see langword="null"/> for the claim generator.</param>
    /// <param name="description">A human-readable description, or <see langword="null"/>.</param>
    /// <returns>The action.</returns>
    public static ManifestAction Created(string digitalSourceType, DateTimeOffset? when = null, ClaimGeneratorInfo? softwareAgent = null, string? description = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(digitalSourceType);
        return new ManifestAction(CreatedName, digitalSourceType, when, softwareAgent, description);
    }

    /// <summary>Creates a <c>c2pa.edited</c> action.</summary>
    /// <param name="digitalSourceType">The IPTC digital source type URI of the edit, or <see langword="null"/>.</param>
    /// <param name="when">When the edit happened, or <see langword="null"/> to use the writer's clock.</param>
    /// <param name="softwareAgent">The software that edited the asset, or <see langword="null"/> for the claim generator.</param>
    /// <param name="description">A human-readable description, or <see langword="null"/>.</param>
    /// <returns>The action.</returns>
    public static ManifestAction Edited(string? digitalSourceType = null, DateTimeOffset? when = null, ClaimGeneratorInfo? softwareAgent = null, string? description = null)
    {
        return new ManifestAction(EditedName, digitalSourceType, when, softwareAgent, description);
    }

    /// <summary>Creates a <c>c2pa.opened</c> action that starts an asset from a parent ingredient.</summary>
    /// <param name="ingredient">The parent ingredient; it must be an assertion of the same manifest.</param>
    /// <param name="when">When the ingredient was opened, or <see langword="null"/> to use the writer's clock.</param>
    /// <param name="softwareAgent">The software that opened it, or <see langword="null"/> for the claim generator.</param>
    /// <returns>The action.</returns>
    public static ManifestAction Opened(IngredientAssertion ingredient, DateTimeOffset? when = null, ClaimGeneratorInfo? softwareAgent = null)
    {
        ArgumentNullException.ThrowIfNull(ingredient);
        return new ManifestAction(OpenedName, when: when, softwareAgent: softwareAgent, ingredients: [ingredient]);
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Name;
    }

    internal CborValue ToCbor(ManifestBuildContext context)
    {
        DateTimeOffset when = (When ?? context.TimeProvider.GetUtcNow()).ToUniversalTime();
        string whenText = when.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        List<KeyValuePair<string, CborValue>> entries =
        [
            new("action", CborValue.FromText(Name)),

            // tdate is CBOR tag 0 (RFC 8949 section 3.4.1) around an RFC 3339 text string.
            new("when", CborValue.CreateTag(0, CborValue.FromText(whenText))),
            new("softwareAgent", (SoftwareAgent ?? context.Generator).ToCbor()),
        ];
        if (Description is not null)
        {
            entries.Add(new("description", CborValue.FromText(Description)));
        }

        if (DigitalSourceType is not null)
        {
            entries.Add(new("digitalSourceType", CborValue.FromText(DigitalSourceType)));
        }

        if (_ingredients.Length != 0)
        {
            List<CborValue> references = new(_ingredients.Length);
            foreach (IngredientAssertion ingredient in _ingredients)
            {
                if (!context.TryGetReference(ingredient, out HashedUri? reference))
                {
                    throw new InvalidOperationException(
                        $"The action '{Name}' refers to an ingredient that is not an assertion of the same manifest.");
                }

                references.Add(reference.ToCbor());
            }

            entries.Add(new("parameters", CborValue.CreateTextMap([new("ingredients", CborValue.CreateArray(references))])));
        }

        return CborValue.CreateTextMap(entries);
    }
}

/// <summary>
/// An actions assertion (<c>c2pa.actions.v2</c>): what was done to the asset. The first action of the first actions
/// assertion of a manifest must be <see cref="ManifestAction.CreatedName"/> or <see cref="ManifestAction.OpenedName"/>,
/// and neither may appear elsewhere.
/// </summary>
public sealed class ActionsAssertion : ManifestAssertion
{
    /// <summary>The label of an actions assertion.</summary>
    public const string AssertionLabel = "c2pa.actions.v2";

    private readonly ManifestAction[] _actions;

    /// <summary>Initializes an actions assertion.</summary>
    /// <param name="actions">The actions in the order they happened; at least one.</param>
    /// <exception cref="ArgumentException"><paramref name="actions"/> is empty.</exception>
    public ActionsAssertion(IEnumerable<ManifestAction> actions)
        : base(AssertionLabel)
    {
        ArgumentNullException.ThrowIfNull(actions);
        List<ManifestAction> list = [];
        foreach (ManifestAction action in actions)
        {
            ArgumentNullException.ThrowIfNull(action, nameof(actions));
            list.Add(action);
        }

        if (list.Count == 0)
        {
            throw new ArgumentException("An actions assertion needs at least one action.", nameof(actions));
        }

        _actions = [.. list];
    }

    /// <summary>Gets the actions in order.</summary>
    public IReadOnlyList<ManifestAction> Actions => _actions;

    internal override JumbfBox Build(string finalLabel, ManifestBuildContext context)
    {
        List<CborValue> items = new(_actions.Length);
        foreach (ManifestAction action in _actions)
        {
            items.Add(action.ToCbor(context));
        }

        return BuildCborBox(finalLabel, CborValue.CreateTextMap([new("actions", CborValue.CreateArray(items))]));
    }
}

/// <summary>An author named in a <see cref="CreativeWorkAssertion"/>.</summary>
public sealed class CreativeWorkAuthor
{
    /// <summary>Initializes an author.</summary>
    /// <param name="name">The name of the person or organization.</param>
    /// <param name="isOrganization"><see langword="true"/> for a schema.org <c>Organization</c>, <see langword="false"/> for a <c>Person</c>.</param>
    /// <param name="identifier">An identifier (for example a URL), or <see langword="null"/>.</param>
    public CreativeWorkAuthor(string name, bool isOrganization = false, string? identifier = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        IsOrganization = isOrganization;
        Identifier = identifier;
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the author is an organization rather than a person.</summary>
    public bool IsOrganization { get; }

    /// <summary>Gets the identifier, or <see langword="null"/>.</summary>
    public string? Identifier { get; }
}

/// <summary>
/// A <c>stds.schema-org.CreativeWork</c> assertion: a schema.org <c>CreativeWork</c> in JSON-LD that names the author.
/// </summary>
/// <remarks>
/// C2PA 2.2 lists this assertion as deprecated in favour of metadata and identity assertions; it is still read by
/// current tools and the owner's backlog asks for it (T40.22.03).
/// </remarks>
public sealed class CreativeWorkAssertion : ManifestAssertion
{
    /// <summary>The label of the assertion.</summary>
    public const string AssertionLabel = "stds.schema-org.CreativeWork";

    private readonly CreativeWorkAuthor[] _authors;

    /// <summary>Initializes the assertion.</summary>
    /// <param name="authors">The authors; at least one.</param>
    /// <exception cref="ArgumentException"><paramref name="authors"/> is empty.</exception>
    public CreativeWorkAssertion(IEnumerable<CreativeWorkAuthor> authors)
        : base(AssertionLabel)
    {
        ArgumentNullException.ThrowIfNull(authors);
        List<CreativeWorkAuthor> list = [];
        foreach (CreativeWorkAuthor author in authors)
        {
            ArgumentNullException.ThrowIfNull(author, nameof(authors));
            list.Add(author);
        }

        if (list.Count == 0)
        {
            throw new ArgumentException("A creative work assertion needs at least one author.", nameof(authors));
        }

        _authors = [.. list];
    }

    /// <summary>Gets the authors.</summary>
    public IReadOnlyList<CreativeWorkAuthor> Authors => _authors;

    internal override JumbfBox Build(string finalLabel, ManifestBuildContext context)
    {
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter json = new(buffer))
        {
            json.WriteStartObject();
            json.WriteString("@context", "http://schema.org/");
            json.WriteString("@type", "CreativeWork");
            json.WriteStartArray("author");
            foreach (CreativeWorkAuthor author in _authors)
            {
                json.WriteStartObject();
                json.WriteString("@type", author.IsOrganization ? "Organization" : "Person");
                json.WriteString("name", author.Name);
                if (author.Identifier is not null)
                {
                    json.WriteString("identifier", author.Identifier);
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.Json, finalLabel, requestable: true),
            [JumbfBox.CreateJson(buffer.WrittenMemory.ToArray())]);
    }
}
