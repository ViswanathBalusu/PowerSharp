// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Agent;

/// <summary>What a <see cref="ProvenanceStatement"/> says.</summary>
public enum ProvenanceStatementKind
{
    /// <summary>The deck was made from nothing; it needs a <see cref="ProvenanceStatement.DigitalSourceType"/>.</summary>
    Created = 0,

    /// <summary>The deck was changed.</summary>
    Edited = 1,

    /// <summary>Who the author is; it needs a <see cref="ProvenanceStatement.Name"/>.</summary>
    Author = 2,
}

/// <summary>How content was made: the terms of the IPTC vocabulary that apply to a deck (see <see cref="DigitalSourceTypes"/>).</summary>
public enum ProvenanceSourceType
{
    /// <summary>A person made it with software.</summary>
    DigitalCreation = 0,

    /// <summary>A person changed it.</summary>
    HumanEdits = 1,

    /// <summary>It is put together from several sources.</summary>
    Composite = 2,

    /// <summary>A trained model made it.</summary>
    TrainedAlgorithmicMedia = 3,

    /// <summary>It is put together from several sources, and a trained model made some of them.</summary>
    CompositeWithTrainedAlgorithmicMedia = 4,

    /// <summary>A program made it without a trained model.</summary>
    AlgorithmicMedia = 5,
}

/// <summary>One statement of <see cref="AddProvenanceOperation"/>.</summary>
public sealed record ProvenanceStatement
{
    /// <summary>Gets what the statement is about.</summary>
    [JsonConverter(typeof(ProvenanceStatementKindConverter))]
    public required ProvenanceStatementKind Kind { get; init; }

    /// <summary>Gets how the content was made, for <see cref="ProvenanceStatementKind.Created"/> and <see cref="ProvenanceStatementKind.Edited"/>.</summary>
    [JsonConverter(typeof(ProvenanceSourceTypeConverter))]
    public ProvenanceSourceType? DigitalSourceType { get; init; }

    /// <summary>Gets a sentence for people who read the manifest, for <see cref="ProvenanceStatementKind.Created"/> and <see cref="ProvenanceStatementKind.Edited"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the name of the author, for <see cref="ProvenanceStatementKind.Author"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets whether the author is an organization and not a person.</summary>
    public bool? IsOrganization { get; init; }
}

internal sealed class ProvenanceStatementKindConverter() : JsonStringEnumConverter<ProvenanceStatementKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ProvenanceSourceTypeConverter() : JsonStringEnumConverter<ProvenanceSourceType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// States where a deck comes from and signs it (<c>addProvenance</c>, spec 40 section 12, FR-ENH-160, T40.23.05). From then on every file that the deck is saved to in a format of the PPTX family
/// has a signed C2PA manifest, and so have the files that <c>PowerSharp.Conversion</c> exports: inside JPEG, PNG and PDF files and beside the others. A manifest that the deck was loaded with
/// becomes an ingredient of the new one. A second operation replaces the statements of the first.
/// </summary>
/// <remarks>The deck keeps the signer in memory only, for as long as it is open: load it again and it signs nothing until the operation is applied again. An undo takes it back.</remarks>
public sealed record AddProvenanceOperation() : DeckOperation(OperationName)
{
    internal const string OperationName = "addProvenance";

    /// <summary>Gets the handle under which the host registered the signer (<see cref="ProvenanceCredentials"/>). It is never a certificate, a key or a password.</summary>
    public required string Credential { get; init; }

    /// <summary>Gets what the manifest states, in the order in which it happened.</summary>
    public required IReadOnlyList<ProvenanceStatement> Assertions { get; init; }

    /// <summary>Gets the title of the deck in the manifest, or <see langword="null"/> for none.</summary>
    public string? Title { get; init; }
}

/// <summary>
/// The operation <c>addProvenance</c> with the signers of a host. Add it to the operations of a session: <c>new OperationRegistryBuilder().AddCore().Add(new ProvenanceOperationModule(credentials)).Build()</c>.
/// </summary>
public sealed class ProvenanceOperationModule : IOperationModule
{
    /// <summary>The code of the error when the host has no signer under the handle.</summary>
    private const string NoCredential = "PSA4009";

    private const int MaxStatements = 50;
    private const int MaxTextLength = 1000;

    private readonly ProvenanceCredentials _credentials;
    private readonly ProvenanceEmbeddingOptions _options;

    /// <summary>Initializes the module.</summary>
    /// <param name="credentials">The signers of the host.</param>
    /// <param name="options">The clock, the time-stamp client and the limits, or <see langword="null"/> for the default ones.</param>
    /// <exception cref="ArgumentNullException"><paramref name="credentials"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public ProvenanceOperationModule(ProvenanceCredentials credentials, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        _credentials = credentials;
        _options = options ?? ProvenanceEmbeddingOptions.Default;
        _options.Validate();
        Operations =
        [
            new OperationDescriptor<AddProvenanceOperation>(
                AddProvenanceOperation.OperationName, "Provenance", OperationFlags.Idempotent, AddProvenanceJsonContext.Default.AddProvenanceOperation,
                static () => JsonElement.Parse(Schema), Validate, Apply),
        ];
    }

    /// <inheritdoc/>
    public string Name => "PowerSharp.Provenance";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; }

    /// <summary>The JSON Schema of the operation.</summary>
    internal const string Schema =
        """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "$id": "https://schemas.powersharp.dev/agent/operations/addProvenance/1.0/addProvenance.schema.json",
          "title": "addProvenance",
          "description": "The Provenance operation addProvenance: idempotent. Signs the files that the deck is saved and exported to from now on. State only what the user told you or what you did yourself: the statements are signed in the name of the credential.",
          "type": "object",
          "additionalProperties": false,
          "examples": [
            {
              "op": "addProvenance",
              "credential": "press-office",
              "assertions": [ { "kind": "created", "digitalSourceType": "compositeWithTrainedAlgorithmicMedia", "description": "A model drafted the text and a person edited it." } ]
            }
          ],
          "properties": {
            "op": { "type": "string", "const": "addProvenance", "description": "The operation name." },
            "credential": { "type": "string", "minLength": 1, "maxLength": 100, "description": "The handle under which the host registered the signer. Never a certificate, a key or a password." },
            "assertions": {
              "type": "array",
              "minItems": 1,
              "maxItems": 50,
              "description": "What the manifest states, in the order in which it happened.",
              "items": {
                "type": "object",
                "additionalProperties": false,
                "properties": {
                  "kind": { "type": "string", "enum": [ "created", "edited", "author" ], "description": "created: the deck was made from nothing, first in the list and with digitalSourceType. edited: it was changed. author: who made it, with name." },
                  "digitalSourceType": {
                    "type": [ "string", "null" ],
                    "enum": [ "digitalCreation", "humanEdits", "composite", "trainedAlgorithmicMedia", "compositeWithTrainedAlgorithmicMedia", "algorithmicMedia", null ],
                    "description": "How the content was made. trainedAlgorithmicMedia: a model made all of it. compositeWithTrainedAlgorithmicMedia: a model made parts of it."
                  },
                  "description": { "type": [ "string", "null" ], "maxLength": 1000, "description": "A sentence for people who read the manifest." },
                  "name": { "type": [ "string", "null" ], "maxLength": 1000, "description": "The name of the author." },
                  "isOrganization": { "type": [ "boolean", "null" ], "description": "Whether the author is an organization and not a person." }
                },
                "required": [ "kind" ]
              }
            },
            "title": { "type": [ "string", "null" ], "maxLength": 1000, "description": "The title of the deck in the manifest." },
            "id": { "type": [ "string", "null" ] },
            "as": { "type": [ "string", "null" ] }
          },
          "required": [ "op", "credential", "assertions" ]
        }
        """;

    private void Validate(AddProvenanceOperation operation, ValidationContext context)
    {
        if (!_credentials.TryGet(operation.Credential, out _))
        {
            // What an agent wrote there can be a secret that it was told, so the error does not quote it.
            context.Report(
                NoCredential,
                "/credential",
                _credentials.Handles.Count == 0 ? "The host has registered no credential for signing." : "The host has registered no credential under this handle.",
                expected: _credentials.Handles.Count == 0 ? null : _credentials.Handles,
                hint: PsaCodes.DefaultHint(NoCredential));
        }

        if (operation.Assertions.Count is 0 or > MaxStatements)
        {
            Report(context, "/assertions", "The number of assertions must be 1 to 50.", "1 to 50 assertions");
        }

        CheckText(operation.Title, "/title", context);
        bool isFirst = true;
        for (int i = 0; i < operation.Assertions.Count; i++)
        {
            string pointer = "/assertions/" + i.ToString(CultureInfo.InvariantCulture);
            if (operation.Assertions[i] is not { } statement)
            {
                Report(context, pointer, "An assertion must not be null.", "an object with kind");
                continue;
            }

            CheckText(statement.Description, pointer + "/description", context);
            CheckText(statement.Name, pointer + "/name", context);
            if (statement.Kind == ProvenanceStatementKind.Author)
            {
                if (string.IsNullOrWhiteSpace(statement.Name))
                {
                    Report(context, pointer + "/name", "An assertion of the kind author needs a name.", "a name");
                }

                if (statement.DigitalSourceType is not null || statement.Description is not null)
                {
                    Report(context, pointer, "digitalSourceType and description belong to created and edited, not to author.", "kind, name and isOrganization");
                }

                continue;
            }

            if (statement.Name is not null || statement.IsOrganization is not null)
            {
                Report(context, pointer, "name and isOrganization belong to an assertion of the kind author.", "kind, digitalSourceType and description");
            }

            if (statement.Kind == ProvenanceStatementKind.Created && statement.DigitalSourceType is null)
            {
                Report(context, pointer + "/digitalSourceType", "An assertion of the kind created needs a digitalSourceType.", "a digitalSourceType");
            }

            if (statement.Kind == ProvenanceStatementKind.Created && !isFirst)
            {
                Report(context, pointer + "/kind", "A deck is created once and before it is edited.", "edited");
            }

            isFirst = false;
        }

        CheckExisting(context);
    }

    // A manifest that cannot be read cannot be kept, and a save must not fail for a reason that was known here.
    private void CheckExisting(ValidationContext context)
    {
        var limits = JumbfReaderOptions.FromEnhancementLimits(_options.Limits);
        if (DeckSealer.ReadStore(context.Presentation, limits.MaxSize) is not { } store)
        {
            return;
        }

        try
        {
            _ = ManifestStoreWriter.ReadManifests(store, limits);
        }
        catch (FormatException exception)
        {
            context.Report(
                PsaCodes.WrongTargetKind,
                string.Empty,
                "The deck has a manifest that cannot be read, so it cannot be kept as an ingredient of the new one: " + MessageText.Sanitize(exception.Message),
                hint: "Ask the user whether the damaged manifest may go. removePreservedContent takes it away.");
        }
    }

    private void Apply(AddProvenanceOperation operation, ApplyContext context)
    {
        if (!_credentials.TryGet(operation.Credential, out IProvenanceSigner? signer))
        {
            throw new InvalidOperationException("The credential is not registered; the validator should have rejected the operation.");
        }

        var actions = new List<ManifestAction>();
        var authors = new List<CreativeWorkAuthor>();
        foreach (ProvenanceStatement statement in operation.Assertions)
        {
            string? type = statement.DigitalSourceType is { } source ? UriOf(source) : null;
            switch (statement.Kind)
            {
                case ProvenanceStatementKind.Author:
                    authors.Add(new CreativeWorkAuthor(statement.Name!, statement.IsOrganization ?? false));
                    break;
                case ProvenanceStatementKind.Created:
                    actions.Add(ManifestAction.Created(type!, description: statement.Description));
                    break;
                default:
                    actions.Add(ManifestAction.Edited(type, description: statement.Description));
                    break;
            }
        }

        List<ManifestAssertion> assertions = [];
        if (actions.Count > 0)
        {
            assertions.Add(new ActionsAssertion(actions));
        }

        if (authors.Count > 0)
        {
            assertions.Add(new CreativeWorkAssertion(authors));
        }

        bool keepsManifest = DeckSealer.ReadStore(context.Presentation, 1) is not null;
        context.Presentation.SetPackageSealer(new DeckSealer(signer, assertions, operation.Title, _options));
        context.ReportData(JsonElement.Parse(new JsonObject
        {
            ["credential"] = operation.Credential,
            ["signs"] = "Every file that the deck is saved or exported to while it is open.",
            ["keepsEarlierManifest"] = keepsManifest,
        }.ToJsonString()));
    }

    private static string UriOf(ProvenanceSourceType type)
    {
        return type switch
        {
            ProvenanceSourceType.DigitalCreation => DigitalSourceTypes.DigitalCreation,
            ProvenanceSourceType.HumanEdits => DigitalSourceTypes.HumanEdits,
            ProvenanceSourceType.Composite => DigitalSourceTypes.Composite,
            ProvenanceSourceType.TrainedAlgorithmicMedia => DigitalSourceTypes.TrainedAlgorithmicMedia,
            ProvenanceSourceType.CompositeWithTrainedAlgorithmicMedia => DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia,
            _ => DigitalSourceTypes.AlgorithmicMedia,
        };
    }

    private static void CheckText(string? text, string pointer, ValidationContext context)
    {
        if (text is null)
        {
            return;
        }

        if (text.Length > MaxTextLength || text.AsSpan().ContainsAny('\0', '\uFFFF'))
        {
            Report(context, pointer, "The text has more than 1000 characters or a character that cannot be stored.", "at most 1000 characters");
        }
    }

    private static void Report(ValidationContext context, string pointer, string message, string expected)
    {
        context.Report(PsaCodes.ValueOutOfRange, pointer, message, expected: [expected]);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddProvenanceOperation))]
internal sealed partial class AddProvenanceJsonContext : JsonSerializerContext;
