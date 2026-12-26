// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The operations that change text and its formatting (spec 11 section 12.3).</summary>
internal sealed class TextOperationModule : IOperationModule
{
    private TextOperationModule()
    {
    }

    internal static TextOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new TextOperationModule());

    public string Name => "PowerSharp.Text";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<SetTextOperation>(
            "setText", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetTextOperation,
            static () => Schema("setText"), SetTextOperations.Validate, SetTextOperations.Apply),
        new OperationDescriptor<InsertTextOperation>(
            "insertText", "Text", OperationFlags.None, TextOperationJsonContext.Default.InsertTextOperation,
            static () => Schema("insertText"), InsertTextOperations.Validate, InsertTextOperations.Apply),
        new OperationDescriptor<DeleteTextOperation>(
            "deleteText", "Text", OperationFlags.Destructive, TextOperationJsonContext.Default.DeleteTextOperation,
            static () => Schema("deleteText"), DeleteTextOperations.Validate, DeleteTextOperations.Apply),
        new OperationDescriptor<InsertParagraphOperation>(
            "insertParagraph", "Text", OperationFlags.None, TextOperationJsonContext.Default.InsertParagraphOperation,
            static () => Schema("insertParagraph"), ParagraphOperations.ValidateInsert, ParagraphOperations.ApplyInsert),
        new OperationDescriptor<DeleteParagraphOperation>(
            "deleteParagraph", "Text", OperationFlags.Destructive, TextOperationJsonContext.Default.DeleteParagraphOperation,
            static () => Schema("deleteParagraph"), ParagraphOperations.ValidateDelete, ParagraphOperations.ApplyDelete),
        new OperationDescriptor<MoveParagraphOperation>(
            "moveParagraph", "Text", OperationFlags.None, TextOperationJsonContext.Default.MoveParagraphOperation,
            static () => Schema("moveParagraph"), ParagraphOperations.ValidateMove, ParagraphOperations.ApplyMove),
        new OperationDescriptor<SplitParagraphOperation>(
            "splitParagraph", "Text", OperationFlags.None, TextOperationJsonContext.Default.SplitParagraphOperation,
            static () => Schema("splitParagraph"), ParagraphOperations.ValidateSplit, ParagraphOperations.ApplySplit),
        new OperationDescriptor<MergeParagraphsOperation>(
            "mergeParagraphs", "Text", OperationFlags.None, TextOperationJsonContext.Default.MergeParagraphsOperation,
            static () => Schema("mergeParagraphs"), ParagraphOperations.ValidateMerge, ParagraphOperations.ApplyMerge),
        new OperationDescriptor<InsertFieldOperation>(
            "insertField", "Text", OperationFlags.None, TextOperationJsonContext.Default.InsertFieldOperation,
            static () => Schema("insertField"), InsertFieldOperations.Validate, InsertFieldOperations.Apply),
        new OperationDescriptor<SetParagraphFormatOperation>(
            "setParagraphFormat", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetParagraphFormatOperation,
            static () => Schema("setParagraphFormat"), ParagraphFormatOperations.Validate, ParagraphFormatOperations.Apply),
        new OperationDescriptor<SetBulletsOperation>(
            "setBullets", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetBulletsOperation,
            static () => Schema("setBullets"), SetBulletsOperations.Validate, SetBulletsOperations.Apply),
        new OperationDescriptor<SetTextBodyFormatOperation>(
            "setTextBodyFormat", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetTextBodyFormatOperation,
            static () => Schema("setTextBodyFormat"), TextBodyFormatOperations.Validate, TextBodyFormatOperations.Apply),
        new OperationDescriptor<SetAutofitOperation>(
            "setAutofit", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetAutofitOperation,
            static () => Schema("setAutofit"), SetAutofitOperations.Validate, SetAutofitOperations.Apply),
        new OperationDescriptor<SetLanguageOperation>(
            "setLanguage", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetLanguageOperation,
            static () => Schema("setLanguage"), SetLanguageOperations.Validate, SetLanguageOperations.Apply),
        new OperationDescriptor<SetTextStyleOperation>(
            "setTextStyle", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.SetTextStyleOperation,
            static () => Schema("setTextStyle"), SetTextStyleOperations.Validate, SetTextStyleOperations.Apply),
        new OperationDescriptor<FormatTextOperation>(
            "formatText", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.FormatTextOperation,
            static () => Schema("formatText"), FormatTextOperations.Validate, FormatTextOperations.Apply),
        new OperationDescriptor<ReplaceTextOperation>(
            "replaceText", "Text", OperationFlags.None, TextOperationJsonContext.Default.ReplaceTextOperation,
            static () => Schema("replaceText"), ReplaceTextOperations.Validate, ReplaceTextOperations.Apply),
        new OperationDescriptor<HighlightTextOperation>(
            "highlightText", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.HighlightTextOperation,
            static () => Schema("highlightText"), HighlightTextOperations.Validate, HighlightTextOperations.Apply),
        new OperationDescriptor<NormalizeRunsOperation>(
            "normalizeRuns", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.NormalizeRunsOperation,
            static () => Schema("normalizeRuns"), NormalizeRunsOperations.Validate, NormalizeRunsOperations.Apply),
        new OperationDescriptor<MaterializeFormattingOperation>(
            "materializeFormatting", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.MaterializeFormattingOperation,
            static () => Schema("materializeFormatting"), FormattingMaintenanceOperations.ValidateMaterialize, FormattingMaintenanceOperations.ApplyMaterialize),
        new OperationDescriptor<RemoveRedundantFormattingOperation>(
            "removeRedundantFormatting", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.RemoveRedundantFormattingOperation,
            static () => Schema("removeRedundantFormatting"), FormattingMaintenanceOperations.ValidateRemove, FormattingMaintenanceOperations.ApplyRemove),
        new OperationDescriptor<TagLanguagesOperation>(
            "tagLanguages", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.TagLanguagesOperation,
            static () => Schema("tagLanguages"), EnhancementOperations.ValidateTag, EnhancementOperations.ApplyTag),
        new OperationDescriptor<ApplyTypographyOperation>(
            "applyTypography", "Text", OperationFlags.Idempotent, TextOperationJsonContext.Default.ApplyTypographyOperation,
            static () => Schema("applyTypography"), EnhancementOperations.ValidateTypography, EnhancementOperations.ApplyTypography),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SetTextOperation))]
[JsonSerializable(typeof(InsertTextOperation))]
[JsonSerializable(typeof(DeleteTextOperation))]
[JsonSerializable(typeof(InsertParagraphOperation))]
[JsonSerializable(typeof(DeleteParagraphOperation))]
[JsonSerializable(typeof(MoveParagraphOperation))]
[JsonSerializable(typeof(SplitParagraphOperation))]
[JsonSerializable(typeof(MergeParagraphsOperation))]
[JsonSerializable(typeof(InsertFieldOperation))]
[JsonSerializable(typeof(SetParagraphFormatOperation))]
[JsonSerializable(typeof(SetBulletsOperation))]
[JsonSerializable(typeof(SetTextBodyFormatOperation))]
[JsonSerializable(typeof(SetAutofitOperation))]
[JsonSerializable(typeof(SetLanguageOperation))]
[JsonSerializable(typeof(SetTextStyleOperation))]
[JsonSerializable(typeof(FormatTextOperation))]
[JsonSerializable(typeof(ReplaceTextOperation))]
[JsonSerializable(typeof(HighlightTextOperation))]
[JsonSerializable(typeof(NormalizeRunsOperation))]
[JsonSerializable(typeof(MaterializeFormattingOperation))]
[JsonSerializable(typeof(RemoveRedundantFormattingOperation))]
[JsonSerializable(typeof(TagLanguagesOperation))]
[JsonSerializable(typeof(ApplyTypographyOperation))]
internal sealed partial class TextOperationJsonContext : JsonSerializerContext;
