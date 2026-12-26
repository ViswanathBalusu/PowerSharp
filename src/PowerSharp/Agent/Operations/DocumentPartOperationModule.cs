// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Comments;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Hyperlinks;
using PowerSharp.AgentInterface.Operations.Layouts;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The operations on comments, header and footer, the show, custom data, layouts and hyperlinks (S07.20).</summary>
internal sealed class DocumentPartOperationModule : IOperationModule
{
    private DocumentPartOperationModule()
    {
    }

    internal static DocumentPartOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new DocumentPartOperationModule());

    /// <inheritdoc/>
    public string Name => "PowerSharp.DocumentParts";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddCommentOperation>("addComment", "Comments", OperationFlags.None, DocumentPartJsonContext.Default.AddCommentOperation, static () => Schema("addComment"), CommentOps.ValidateAdd, CommentOps.ApplyAdd),
        new OperationDescriptor<ReplyToCommentOperation>("replyToComment", "Comments", OperationFlags.None, DocumentPartJsonContext.Default.ReplyToCommentOperation, static () => Schema("replyToComment"), CommentOps.ValidateReply, CommentOps.ApplyReply),
        new OperationDescriptor<EditCommentOperation>("editComment", "Comments", OperationFlags.Idempotent, DocumentPartJsonContext.Default.EditCommentOperation, static () => Schema("editComment"), CommentOps.ValidateEdit, CommentOps.ApplyEdit),
        new OperationDescriptor<DeleteCommentOperation>("deleteComment", "Comments", OperationFlags.Destructive, DocumentPartJsonContext.Default.DeleteCommentOperation, static () => Schema("deleteComment"), CommentOps.ValidateDelete, CommentOps.ApplyDelete),
        new OperationDescriptor<ResolveCommentOperation>("resolveComment", "Comments", OperationFlags.Idempotent, DocumentPartJsonContext.Default.ResolveCommentOperation, static () => Schema("resolveComment"), CommentOps.ValidateResolve, CommentOps.ApplyResolve),
        new OperationDescriptor<ConvertCommentsOperation>("convertComments", "Comments", OperationFlags.Destructive | OperationFlags.Idempotent, DocumentPartJsonContext.Default.ConvertCommentsOperation, static () => Schema("convertComments"), CommentOps.ValidateConvert, CommentOps.ApplyConvert),
        new OperationDescriptor<SetHeaderFooterOperation>("setHeaderFooter", "Deck", OperationFlags.Idempotent, DocumentPartJsonContext.Default.SetHeaderFooterOperation, static () => Schema("setHeaderFooter"), PresentationPartOps.ValidateHeaderFooter, PresentationPartOps.ApplyHeaderFooter),
        new OperationDescriptor<SetSlideShowSettingsOperation>("setSlideShowSettings", "Deck", OperationFlags.Idempotent, DocumentPartJsonContext.Default.SetSlideShowSettingsOperation, static () => Schema("setSlideShowSettings"), PresentationPartOps.ValidateShow, PresentationPartOps.ApplyShow),
        new OperationDescriptor<AddCustomShowOperation>("addCustomShow", "Deck", OperationFlags.None, DocumentPartJsonContext.Default.AddCustomShowOperation, static () => Schema("addCustomShow"), PresentationPartOps.ValidateAddShow, PresentationPartOps.ApplyAddShow),
        new OperationDescriptor<UpdateCustomShowOperation>("updateCustomShow", "Deck", OperationFlags.Idempotent, DocumentPartJsonContext.Default.UpdateCustomShowOperation, static () => Schema("updateCustomShow"), PresentationPartOps.ValidateUpdateShow, PresentationPartOps.ApplyUpdateShow),
        new OperationDescriptor<DeleteCustomShowOperation>("deleteCustomShow", "Deck", OperationFlags.Destructive, DocumentPartJsonContext.Default.DeleteCustomShowOperation, static () => Schema("deleteCustomShow"), PresentationPartOps.ValidateDeleteShow, PresentationPartOps.ApplyDeleteShow),
        new OperationDescriptor<SetViewPropertiesOperation>("setViewProperties", "Deck", OperationFlags.None, DocumentPartJsonContext.Default.SetViewPropertiesOperation, static () => Schema("setViewProperties"), PresentationPartOps.ValidateView, PresentationPartOps.ApplyView),
        new OperationDescriptor<SetTagsOperation>("setTags", "Deck", OperationFlags.Idempotent, DocumentPartJsonContext.Default.SetTagsOperation, static () => Schema("setTags"), PresentationPartOps.ValidateTags, PresentationPartOps.ApplyTags),
        new OperationDescriptor<AddCustomXmlPartOperation>("addCustomXmlPart", "Deck", OperationFlags.None, DocumentPartJsonContext.Default.AddCustomXmlPartOperation, static () => Schema("addCustomXmlPart"), PresentationPartOps.ValidateAddXml, PresentationPartOps.ApplyAddXml),
        new OperationDescriptor<DeleteCustomXmlPartOperation>("deleteCustomXmlPart", "Deck", OperationFlags.Destructive, DocumentPartJsonContext.Default.DeleteCustomXmlPartOperation, static () => Schema("deleteCustomXmlPart"), PresentationPartOps.ValidateDeleteXml, PresentationPartOps.ApplyDeleteXml),
        new OperationDescriptor<AddLayoutOperation>("addLayout", "Layouts", OperationFlags.None, DocumentPartJsonContext.Default.AddLayoutOperation, static () => Schema("addLayout"), LayoutOps.ValidateAdd, LayoutOps.ApplyAdd),
        new OperationDescriptor<DeleteLayoutOperation>("deleteLayout", "Layouts", OperationFlags.Destructive, DocumentPartJsonContext.Default.DeleteLayoutOperation, static () => Schema("deleteLayout"), LayoutOps.ValidateDelete, LayoutOps.ApplyDelete),
        new OperationDescriptor<RenameLayoutOperation>("renameLayout", "Layouts", OperationFlags.Idempotent, DocumentPartJsonContext.Default.RenameLayoutOperation, static () => Schema("renameLayout"), LayoutOps.ValidateRename, LayoutOps.ApplyRename),
        new OperationDescriptor<AddPlaceholderOperation>("addPlaceholder", "Layouts", OperationFlags.None, DocumentPartJsonContext.Default.AddPlaceholderOperation, static () => Schema("addPlaceholder"), LayoutOps.ValidatePlaceholder, LayoutOps.ApplyPlaceholder),
        new OperationDescriptor<RemoveUnusedLayoutsOperation>("removeUnusedLayouts", "Layouts", OperationFlags.Destructive | OperationFlags.Idempotent, DocumentPartJsonContext.Default.RemoveUnusedLayoutsOperation, static () => Schema("removeUnusedLayouts"), LayoutOps.ValidateRemoveUnusedLayouts, LayoutOps.ApplyRemoveUnusedLayouts),
        new OperationDescriptor<RemoveUnusedMastersOperation>("removeUnusedMasters", "Layouts", OperationFlags.Destructive | OperationFlags.Idempotent, DocumentPartJsonContext.Default.RemoveUnusedMastersOperation, static () => Schema("removeUnusedMasters"), LayoutOps.ValidateRemoveUnusedMasters, LayoutOps.ApplyRemoveUnusedMasters),
        new OperationDescriptor<DeleteMasterOperation>("deleteMaster", "Layouts", OperationFlags.Destructive, DocumentPartJsonContext.Default.DeleteMasterOperation, static () => Schema("deleteMaster"), LayoutOps.ValidateDeleteMaster, LayoutOps.ApplyDeleteMaster),
        new OperationDescriptor<RemoveHyperlinksOperation>("removeHyperlinks", "Shapes", OperationFlags.Destructive | OperationFlags.Idempotent, DocumentPartJsonContext.Default.RemoveHyperlinksOperation, static () => Schema("removeHyperlinks"), RemoveHyperlinksOps.Validate, RemoveHyperlinksOps.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

/// <summary>The serialization metadata of the operations of this module.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddCommentOperation))]
[JsonSerializable(typeof(ReplyToCommentOperation))]
[JsonSerializable(typeof(EditCommentOperation))]
[JsonSerializable(typeof(DeleteCommentOperation))]
[JsonSerializable(typeof(ResolveCommentOperation))]
[JsonSerializable(typeof(ConvertCommentsOperation))]
[JsonSerializable(typeof(SetHeaderFooterOperation))]
[JsonSerializable(typeof(SetSlideShowSettingsOperation))]
[JsonSerializable(typeof(AddCustomShowOperation))]
[JsonSerializable(typeof(UpdateCustomShowOperation))]
[JsonSerializable(typeof(DeleteCustomShowOperation))]
[JsonSerializable(typeof(SetViewPropertiesOperation))]
[JsonSerializable(typeof(SetTagsOperation))]
[JsonSerializable(typeof(AddCustomXmlPartOperation))]
[JsonSerializable(typeof(DeleteCustomXmlPartOperation))]
[JsonSerializable(typeof(AddLayoutOperation))]
[JsonSerializable(typeof(DeleteLayoutOperation))]
[JsonSerializable(typeof(RenameLayoutOperation))]
[JsonSerializable(typeof(AddPlaceholderOperation))]
[JsonSerializable(typeof(RemoveUnusedLayoutsOperation))]
[JsonSerializable(typeof(RemoveUnusedMastersOperation))]
[JsonSerializable(typeof(DeleteMasterOperation))]
[JsonSerializable(typeof(RemoveHyperlinksOperation))]
internal sealed partial class DocumentPartJsonContext : JsonSerializerContext;

/// <summary>The rules of the schemas that the types do not say.</summary>
internal static class DocumentPartSchemaConstraints
{
    /// <summary>Adds the rules of the operations of this module.</summary>
    /// <param name="core">The rules so far.</param>
    /// <returns>All rules.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SharedSchemaDefinition[] definitions =
        [
            new("showRange", typeof(ShowRangeJson), """{ "description": "The slides of the show: all, a range of slide numbers or a custom show.", "anyOf": [ { "const": "all" }, { "type": "object", "properties": { "from": { "type": "integer", "minimum": 1 }, "to": { "type": "integer", "minimum": 1 } }, "required": [ "from", "to" ], "additionalProperties": false }, { "type": "object", "properties": { "customShow": { "type": "integer", "minimum": 0 } }, "required": [ "customShow" ], "additionalProperties": false } ] }"""),

        ];
        SchemaConstraint[] constraints =
        [
            Example(typeof(AddCommentOperation), """{ "op": "addComment", "slide": "slide:256", "text": "Check the total.", "author": { "name": "Ada Lovelace" }, "anchor": "slide:256/shape:2" }"""),
            Example(typeof(ReplyToCommentOperation), """{ "op": "replyToComment", "comment": "slide:256/comment:1", "text": "Done.", "author": { "name": "Ada Lovelace" } }"""),
            Example(typeof(EditCommentOperation), """{ "op": "editComment", "comment": "slide:256/comment:1", "text": "Check the totals." }"""),
            Example(typeof(DeleteCommentOperation), """{ "op": "deleteComment", "comment": "slide:256/comment:1" }"""),
            Example(typeof(ResolveCommentOperation), """{ "op": "resolveComment", "comment": "slide:256/comment:1" }"""),
            Example(typeof(ConvertCommentsOperation), """{ "op": "convertComments", "to": "modern" }"""),
            Example(typeof(SetHeaderFooterOperation), """{ "op": "setHeaderFooter", "scope": "slides", "footer": { "text": "Contoso" }, "slideNumber": { "visible": true }, "excludeTitleSlides": true }"""),
            Example(typeof(SetSlideShowSettingsOperation), """{ "op": "setSlideShowSettings", "mode": "kiosk", "kioskRestartSeconds": 300, "range": "all" }"""),
            new(typeof(SetSlideShowSettingsOperation), "kioskRestartSeconds", """{ "minimum": 1, "maximum": 86400 }"""),
            Example(typeof(AddCustomShowOperation), """{ "op": "addCustomShow", "name": "Short version", "slides": [ "slide:256" ] }"""),
            new(typeof(AddCustomShowOperation), "slides", """{ "minItems": 1, "maxItems": 1000 }"""),
            Example(typeof(UpdateCustomShowOperation), """{ "op": "updateCustomShow", "showId": 0, "name": "Long version" }"""),
            Example(typeof(DeleteCustomShowOperation), """{ "op": "deleteCustomShow", "showId": 0 }"""),
            Example(typeof(SetViewPropertiesOperation), """{ "op": "setViewProperties", "showComments": false, "guides": { "view": "slide", "add": [ { "orientation": "vertical", "position": "3in" } ] } }"""),
            Example(typeof(SetTagsOperation), """{ "op": "setTags", "target": "deck", "set": { "source": "crm" } }"""),
            Example(typeof(AddCustomXmlPartOperation), """{ "op": "addCustomXmlPart", "xml": "<report xmlns=\"urn:example\"/>" }"""),
            Example(typeof(DeleteCustomXmlPartOperation), """{ "op": "deleteCustomXmlPart", "itemId": "6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31" }"""),
            Example(typeof(AddLayoutOperation), """{ "op": "addLayout", "master": "master:2147483648", "type": "titleOnly", "name": "Heading only" }"""),
            Example(typeof(DeleteLayoutOperation), """{ "op": "deleteLayout", "layout": "layout:2147483650", "reassignTo": "layout:2147483649" }"""),
            Example(typeof(RenameLayoutOperation), """{ "op": "renameLayout", "layout": "layout:2147483649", "name": "Cover" }"""),
            Example(typeof(AddPlaceholderOperation), """{ "op": "addPlaceholder", "layout": "layout:2147483649", "kind": "content", "bounds": { "x": "1in", "y": "2in", "width": "8in", "height": "4in" } }"""),
            Example(typeof(RemoveUnusedLayoutsOperation), """{ "op": "removeUnusedLayouts" }"""),
            Example(typeof(RemoveUnusedMastersOperation), """{ "op": "removeUnusedMasters" }"""),
            Example(typeof(DeleteMasterOperation), """{ "op": "deleteMaster", "master": "master:2147483660", "reassignTo": "master:2147483648" }"""),
            Example(typeof(RemoveHyperlinksOperation), """{ "op": "removeHyperlinks", "scope": "deck", "trigger": "hover" }"""),
        ];
        return SchemaConstraints.Create([.. core.Definitions, .. definitions], [.. core.Constraints, .. constraints]);
    }

    private static SchemaConstraint Example(Type type, string example)
    {
        return new SchemaConstraint(type, null, """{ "examples": [ """ + example + " ] }");
    }
}
