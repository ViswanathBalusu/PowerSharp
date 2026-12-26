// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Sections;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>The operations on slides, sections and the deck itself (S07.19).</summary>
internal sealed class DocumentOperationModule : IOperationModule
{
    private DocumentOperationModule()
    {
    }

    internal static DocumentOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new DocumentOperationModule());

    /// <inheritdoc/>
    public string Name => "PowerSharp.Document";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddSlideOperation>(
            "addSlide", "Slides", OperationFlags.None, SlideOperationJsonContext.Default.AddSlideOperation,
            static () => Schema("addSlide"), AddSlideOperations.Validate, AddSlideOperations.Apply),
        new OperationDescriptor<DuplicateSlideOperation>(
            "duplicateSlide", "Slides", OperationFlags.None, SlideOperationJsonContext.Default.DuplicateSlideOperation,
            static () => Schema("duplicateSlide"), SlideOperations.ValidateDuplicate, SlideOperations.ApplyDuplicate),
        new OperationDescriptor<DeleteSlideOperation>(
            "deleteSlide", "Slides", OperationFlags.Destructive, SlideOperationJsonContext.Default.DeleteSlideOperation,
            static () => Schema("deleteSlide"), SlideOperations.ValidateDelete, SlideOperations.ApplyDelete),
        new OperationDescriptor<MoveSlideOperation>(
            "moveSlide", "Slides", OperationFlags.Idempotent, SlideOperationJsonContext.Default.MoveSlideOperation,
            static () => Schema("moveSlide"), SlideOperations.ValidateMove, SlideOperations.ApplyMove),
        new OperationDescriptor<SetSlideHiddenOperation>(
            "setSlideHidden", "Slides", OperationFlags.Idempotent, SlideOperationJsonContext.Default.SetSlideHiddenOperation,
            static () => Schema("setSlideHidden"), SlideOperations.ValidateHidden, SlideOperations.ApplyHidden),
        new OperationDescriptor<ResetSlideOperation>(
            "resetSlide", "Slides", OperationFlags.Idempotent, SlideOperationJsonContext.Default.ResetSlideOperation,
            static () => Schema("resetSlide"), SlideOperations.ValidateReset, SlideOperations.ApplyReset),
        new OperationDescriptor<SetSlideNameOperation>(
            "setSlideName", "Slides", OperationFlags.Idempotent, SlideOperationJsonContext.Default.SetSlideNameOperation,
            static () => Schema("setSlideName"), SlideOperations.ValidateName, SlideOperations.ApplyName),
        new OperationDescriptor<ApplyLayoutOperation>(
            "applyLayout", "Slides", OperationFlags.Idempotent, SlideOperationJsonContext.Default.ApplyLayoutOperation,
            static () => Schema("applyLayout"), ApplyLayoutOperations.Validate, ApplyLayoutOperations.Apply),
        new OperationDescriptor<SetNotesOperation>(
            "setNotes", "Slides", OperationFlags.None, SlideOperationJsonContext.Default.SetNotesOperation,
            static () => Schema("setNotes"), NotesOperations.ValidateSet, NotesOperations.ApplySet),
        new OperationDescriptor<DeleteNotesOperation>(
            "deleteNotes", "Slides", OperationFlags.Destructive | OperationFlags.Idempotent, SlideOperationJsonContext.Default.DeleteNotesOperation,
            static () => Schema("deleteNotes"), NotesOperations.ValidateDelete, NotesOperations.ApplyDelete),
        new OperationDescriptor<ImportSlidesOperation>(
            "importSlides", "Slides", OperationFlags.None, SlideOperationJsonContext.Default.ImportSlidesOperation,
            static () => Schema("importSlides"), ImportSlidesOperations.Validate, ImportSlidesOperations.Apply),
        new OperationDescriptor<AddSectionOperation>(
            "addSection", "Sections", OperationFlags.None, SectionOperationJsonContext.Default.AddSectionOperation,
            static () => Schema("addSection"), SectionOperations.ValidateAdd, SectionOperations.ApplyAdd),
        new OperationDescriptor<RenameSectionOperation>(
            "renameSection", "Sections", OperationFlags.Idempotent, SectionOperationJsonContext.Default.RenameSectionOperation,
            static () => Schema("renameSection"), SectionOperations.ValidateRename, SectionOperations.ApplyRename),
        new OperationDescriptor<DeleteSectionOperation>(
            "deleteSection", "Sections", OperationFlags.Destructive, SectionOperationJsonContext.Default.DeleteSectionOperation,
            static () => Schema("deleteSection"), SectionOperations.ValidateDelete, SectionOperations.ApplyDelete),
        new OperationDescriptor<MoveSectionOperation>(
            "moveSection", "Sections", OperationFlags.Idempotent, SectionOperationJsonContext.Default.MoveSectionOperation,
            static () => Schema("moveSection"), SectionOperations.ValidateMove, SectionOperations.ApplyMove),
        new OperationDescriptor<MoveSlidesToSectionOperation>(
            "moveSlidesToSection", "Sections", OperationFlags.Idempotent, SectionOperationJsonContext.Default.MoveSlidesToSectionOperation,
            static () => Schema("moveSlidesToSection"), SectionOperations.ValidateMoveSlides, SectionOperations.ApplyMoveSlides),
        new OperationDescriptor<SetPropertiesOperation>(
            "setProperties", "Deck", OperationFlags.Idempotent, DeckOperationJsonContext.Default.SetPropertiesOperation,
            static () => Schema("setProperties"), SetPropertiesOperations.Validate, SetPropertiesOperations.Apply),
        new OperationDescriptor<SetSlideSizeOperation>(
            "setSlideSize", "Deck", OperationFlags.None, DeckOperationJsonContext.Default.SetSlideSizeOperation,
            static () => Schema("setSlideSize"), DeckOperations.ValidateSize, DeckOperations.ApplySize),
        new OperationDescriptor<ResizeSlidesOperation>(
            "resizeSlides", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, DeckOperationJsonContext.Default.ResizeSlidesOperation,
            static () => Schema("resizeSlides"), ResizeSlidesOperations.Validate, ResizeSlidesOperations.Apply),
        new OperationDescriptor<SetFirstSlideNumberOperation>(
            "setFirstSlideNumber", "Deck", OperationFlags.Idempotent, DeckOperationJsonContext.Default.SetFirstSlideNumberOperation,
            static () => Schema("setFirstSlideNumber"), DeckOperations.ValidateNumber, DeckOperations.ApplyNumber),
        new OperationDescriptor<SetPresentationSettingsOperation>(
            "setPresentationSettings", "Deck", OperationFlags.Idempotent, DeckOperationJsonContext.Default.SetPresentationSettingsOperation,
            static () => Schema("setPresentationSettings"), DeckOperations.ValidateSettings, DeckOperations.ApplySettings),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

/// <summary>The serialization metadata of the slide operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddSlideOperation))]
[JsonSerializable(typeof(DuplicateSlideOperation))]
[JsonSerializable(typeof(DeleteSlideOperation))]
[JsonSerializable(typeof(MoveSlideOperation))]
[JsonSerializable(typeof(SetSlideHiddenOperation))]
[JsonSerializable(typeof(ResetSlideOperation))]
[JsonSerializable(typeof(SetSlideNameOperation))]
[JsonSerializable(typeof(ApplyLayoutOperation))]
[JsonSerializable(typeof(SetNotesOperation))]
[JsonSerializable(typeof(DeleteNotesOperation))]
[JsonSerializable(typeof(ImportSlidesOperation))]
[JsonSerializable(typeof(SlideKind))]
[JsonSerializable(typeof(IReadOnlyList<string>))]
internal sealed partial class SlideOperationJsonContext : JsonSerializerContext;

/// <summary>The serialization metadata of the section operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddSectionOperation))]
[JsonSerializable(typeof(RenameSectionOperation))]
[JsonSerializable(typeof(DeleteSectionOperation))]
[JsonSerializable(typeof(MoveSectionOperation))]
[JsonSerializable(typeof(MoveSlidesToSectionOperation))]
internal sealed partial class SectionOperationJsonContext : JsonSerializerContext;

/// <summary>The rules of the schemas that the types do not say.</summary>
internal static class DocumentSchemaConstraints
{
    /// <summary>Adds the rules of the operations on slides, sections and the deck.</summary>
    /// <param name="core">The rules so far.</param>
    /// <returns>All rules.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "layoutSelector",
                typeof(LayoutSelectorJson),
                """{ "description": "A layout: its ref, or an object with its name, its type token as in a DeckView (title, obj, twoObj, secHead, titleOnly, blank, ...), or a hint that says what the slide is for.", "anyOf": [ { "type": "string" }, { "type": "object", "properties": { "name": { "type": "string" } }, "required": [ "name" ], "additionalProperties": false }, { "type": "object", "properties": { "type": { "type": "string" } }, "required": [ "type" ], "additionalProperties": false }, { "type": "object", "properties": { "hint": { "enum": [ "title", "section", "bullets", "twoColumn", "comparison", "picture", "chart", "table", "quote", "blank", "closing" ] } }, "required": [ "hint" ], "additionalProperties": false } ] }"""),
            new("slideSelection", typeof(SlideSelectionJson), """{ "description": "Every slide of the source, or a list of slide refs of the source.", "anyOf": [ { "const": "all" }, { "type": "array", "items": { "type": "string" }, "minItems": 1 } ] }"""),
            new(
                "slideSize",
                typeof(SlideSizeJson),
                """{ "description": "A slide size: the name of a preset in landscape orientation, or width and height, each 1 to 56 inches.", "anyOf": [ { "enum": [ "screen4x3", "letter", "a4", "slide35mm", "overhead", "banner", "ledger", "a3", "b4Iso", "b5Iso", "b4Jis", "b5Jis", "hagakiCard", "screen16x9", "screen16x10", "widescreen" ] }, { "type": "object", "properties": { "width": { "$ref": "#/$defs/lengthValue" }, "height": { "$ref": "#/$defs/lengthValue" } }, "required": [ "width", "height" ], "additionalProperties": false } ] }"""),
            new("sectionPlace", typeof(SectionPlaceJson), """{ "description": "The start or end of the section, or a position from 0 among its slides that are not moved.", "anyOf": [ { "enum": [ "start", "end" ] }, { "type": "integer", "minimum": 0 } ] }"""),
            new(
                "propertyTexts",
                typeof(IReadOnlyDictionary<string, string>),
                """{ "description": "Texts by property name; null removes the property.", "type": "object", "additionalProperties": { "type": [ "string", "null" ] } }"""),
            new(
                "customProperties",
                typeof(IReadOnlyDictionary<string, CustomPropertyJson>),
                """{ "description": "Values by property name; null removes the property.", "type": "object", "additionalProperties": { "anyOf": [ { "$ref": "#/$defs/customProperty" }, { "type": "null" } ] } }"""),
            new(
                "customProperty",
                typeof(CustomPropertyJson),
                """{ "description": "The value of a custom property, whose type follows from the value or is given.", "anyOf": [ { "type": [ "string", "number", "boolean" ] }, { "type": "object", "properties": { "type": { "enum": [ "string", "int32", "int64", "double", "bool", "dateTime" ] }, "value": { "type": [ "string", "number", "boolean" ] } }, "required": [ "type", "value" ], "additionalProperties": false } ] }"""),
        ];
        SchemaConstraint[] constraints =
        [
            Example(typeof(AddSlideOperation), """{ "op": "addSlide", "layout": { "hint": "bullets" }, "placeholders": { "title": "Results", "body": "Revenue grew 12%\nCosts fell 3%" }, "notes": "Start with the revenue." }"""),
            new(typeof(AddSlideOperation), "position", """{ "minimum": 0 }"""),
            new(typeof(AddSlideOperation), "placeholders", """{ "description": "Text or paragraphs by role: title, subtitle, body, body2 and so on in z-order, or idx:N for the placeholder with index N." }"""),
            Example(typeof(DuplicateSlideOperation), """{ "op": "duplicateSlide", "slide": "slide:256" }"""),
            new(typeof(DuplicateSlideOperation), "position", """{ "minimum": 0 }"""),
            new(typeof(DuplicateSlideOperation), "count", """{ "minimum": 1, "maximum": 100 }"""),
            Example(typeof(DeleteSlideOperation), """{ "op": "deleteSlide", "slides": [ "slide:256" ] }"""),
            Slides(typeof(DeleteSlideOperation)),
            Example(typeof(MoveSlideOperation), """{ "op": "moveSlide", "slides": [ "slide:256" ], "position": 0 }"""),
            Slides(typeof(MoveSlideOperation)),
            new(typeof(MoveSlideOperation), "position", """{ "minimum": 0 }"""),
            Example(typeof(SetSlideHiddenOperation), """{ "op": "setSlideHidden", "slides": [ "slide:256" ], "hidden": true }"""),
            Slides(typeof(SetSlideHiddenOperation)),
            Example(typeof(ResetSlideOperation), """{ "op": "resetSlide", "slides": [ "slide:256" ] }"""),
            Slides(typeof(ResetSlideOperation)),
            Example(typeof(SetSlideNameOperation), """{ "op": "setSlideName", "slides": [ "slide:256" ], "name": "Results" }"""),
            Slides(typeof(SetSlideNameOperation)),
            Example(typeof(ApplyLayoutOperation), """{ "op": "applyLayout", "slides": [ "slide:256" ], "layout": { "type": "titleOnly" } }"""),
            Slides(typeof(ApplyLayoutOperation)),
            Example(typeof(SetNotesOperation), """{ "op": "setNotes", "slide": "slide:256", "text": "Thank the team.", "mode": "append" }"""),
            new(typeof(SetNotesOperation), "text", """{ "description": "Plain text; \\n starts a paragraph. Give exactly one of text and paragraphs." }"""),
            new(typeof(SetNotesOperation), "paragraphs", """{ "minItems": 1, "maxItems": 10000 }"""),
            Example(typeof(DeleteNotesOperation), """{ "op": "deleteNotes", "slide": "slide:256" }"""),
            Example(typeof(ImportSlidesOperation), """{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "slide:256" ], "layoutPolicy": "keepSourceFormatting" }"""),
            new(typeof(ImportSlidesOperation), "position", """{ "minimum": 0 }"""),
            Example(typeof(AddSectionOperation), """{ "op": "addSection", "name": "Results", "firstSlide": "slide:256" }"""),
            new(typeof(AddSectionOperation), "index", """{ "minimum": 0, "description": "The position of a new empty section. Not together with firstSlide." }"""),
            Example(typeof(RenameSectionOperation), """{ "op": "renameSection", "section": "section:1", "name": "Outlook" }"""),
            Example(typeof(DeleteSectionOperation), """{ "op": "deleteSection", "section": "section:1" }"""),
            Example(typeof(MoveSectionOperation), """{ "op": "moveSection", "section": "section:1", "position": 0 }"""),
            new(typeof(MoveSectionOperation), "position", """{ "minimum": 0 }"""),
            Example(typeof(MoveSlidesToSectionOperation), """{ "op": "moveSlidesToSection", "slides": [ "slide:256" ], "section": "section:1", "position": "start" }"""),
            Slides(typeof(MoveSlidesToSectionOperation)),
            Example(typeof(SetPropertiesOperation), """{ "op": "setProperties", "core": { "title": "Quarterly results", "language": "en-US" }, "custom": { "Reviewed": true } }"""),
            Example(typeof(SetSlideSizeOperation), """{ "op": "setSlideSize", "preset": "widescreen", "scaling": "ensureFit" }"""),
            Example(typeof(ResizeSlidesOperation), """{ "op": "resizeSlides", "size": "widescreen", "mode": "fit" }"""),
            new(typeof(ResizeSlidesOperation), "mode", """{ "description": "scale fills the new size with one factor, so parts may leave the slide; fit keeps everything on it; stretch scales width and height on their own; reflow keeps text sizes and the distances to the slide edges, fits the text and warns with PSA4007 about shapes that then stand badly." }"""),
            Example(typeof(SetFirstSlideNumberOperation), """{ "op": "setFirstSlideNumber", "value": 0 }"""),
            new(typeof(SetFirstSlideNumberOperation), "value", """{ "minimum": 0, "maximum": 9999 }"""),
            Example(typeof(SetPresentationSettingsOperation), """{ "op": "setPresentationSettings", "removePersonalInfoOnSave": true }"""),
        ];
        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, """{ "examples": [ """ + example + " ] }");
    }

    private static SchemaConstraint Slides(Type type)
    {
        return new SchemaConstraint(type, "slides", """{ "minItems": 1, "description": "Slide refs, each once." }""");
    }
}
