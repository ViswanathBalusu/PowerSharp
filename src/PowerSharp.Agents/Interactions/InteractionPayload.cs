// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// What a front end needs to show an <see cref="Interaction"/>: an <see cref="ApprovalPayload"/>, an <see cref="OutlineReviewPayload"/>, an <see cref="InputPayload"/> or a
/// <see cref="ChoicePayload"/>.
/// </summary>
[ModelHierarchy]
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ApprovalPayload), "approval")]
[JsonDerivedType(typeof(OutlineReviewPayload), "outlineReview")]
[JsonDerivedType(typeof(InputPayload), "input")]
[JsonDerivedType(typeof(ChoicePayload), "choice")]
public abstract record InteractionPayload
{
    private protected InteractionPayload()
    {
    }
}

/// <summary>What somebody needs to decide about a change (FR-AGT-136). The host has computed all of it from a dry run, except <see cref="Explanation"/> and <see cref="Arguments"/>.</summary>
/// <param name="Tool">The name of the tool that the agent called.</param>
/// <param name="Summary">What the change does, written by the host.</param>
/// <param name="Slides">The slides that it touches, in the order of the deck, new ones last. A large list is cut; <see cref="MoreSlides"/> counts the rest.</param>
/// <param name="DeckVersion">The version of the deck that the change was tried on. It is made on this deck or not at all.</param>
/// <param name="Digest">The SHA-256 of the canonical JSON of the call and the version, in hexadecimal digits: what the approval is for (FR-AGT-135).</param>
public sealed record ApprovalPayload(string Tool, string Summary, IReadOnlyList<SlideImpact> Slides, long DeckVersion, string Digest) : InteractionPayload
{
    /// <summary>Gets how many more slides the change touches than <see cref="Slides"/> has.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MoreSlides { get; init; }

    /// <summary>
    /// Gets what the agent said before it called the tool, or <see langword="null"/>. It is text of a model and can be wrong: show it as words of the agent, apart from the
    /// summary.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Explanation { get; init; }

    /// <summary>
    /// Gets the arguments of the call when the tool is one of the application, whose effect the host cannot compute, an export, which leaves the deck as it is, or a change
    /// that links the deck to something outside of it; otherwise <see langword="null"/>. The model wrote them.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Arguments { get; init; }

    /// <summary>
    /// Gets the pictures of the change (RR-AGT-005), in the order of <see cref="Slides"/>, or <see langword="null"/> when there are none: the call is no batch of operations, or
    /// the deck has changed since it was looked at, so that an approval cannot count any more. <see cref="ICanvasService.GetApprovalPreviewAsync"/> gives them while the question
    /// is open.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SlidePreview>? Previews { get; init; }

    /// <summary>Gets how many further slides the change can touch, of which there are no pictures.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MoreSlidesWithoutPreview { get; init; }
}

/// <summary>What a change does to a slide.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="Change">Whether the slide is new, changed or gone.</param>
/// <param name="Index">Its place in the deck before the change, from 1, or <see langword="null"/> for a new slide.</param>
/// <param name="Created">How many elements are new on it.</param>
/// <param name="Changed">How many elements are changed on it.</param>
/// <param name="Deleted">How many elements are gone from it.</param>
public sealed record SlideImpact(
    ElementRef Slide,
    SlideChangeKind Change,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Index,
    int Created,
    int Changed,
    int Deleted);

/// <summary>The pictures of a slide that a change touches, by their numbers.</summary>
/// <param name="Slide">The slide.</param>
/// <param name="Before">The slide as it is, or <see langword="null"/> when the change makes it.</param>
/// <param name="After">The slide as it would be, with an outline around what is different, or <see langword="null"/> when the change deletes it.</param>
public sealed record SlidePreview(
    ElementRef Slide,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Before,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? After);

/// <summary>What happens to a slide as a whole.</summary>
public enum SlideChangeKind
{
    /// <summary>The slide is new.</summary>
    Created = 0,

    /// <summary>The slide stays, with other content.</summary>
    Changed = 1,

    /// <summary>The slide is gone.</summary>
    Deleted = 2,
}

/// <summary>An outline that the agent wants to build the deck from (FR-AGT-138). The answer can have another outline in its place.</summary>
/// <param name="Outline">The outline, which the model wrote: JSON of the schema <c>deck-outline</c>.</param>
/// <param name="ReplacedSlides">How many slides the deck has now. All of them make room for the new ones.</param>
/// <param name="DeckVersion">The version of the deck that the outline was tried on. It is built into this deck or not at all.</param>
/// <param name="Digest">The SHA-256 of the canonical JSON of the call and the version, in hexadecimal digits.</param>
public sealed record OutlineReviewPayload(JsonElement Outline, int ReplacedSlides, long DeckVersion, string Digest) : InteractionPayload
{
    /// <summary>Gets what the agent said before it called the tool, or <see langword="null"/>. Show it as words of the agent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Explanation { get; init; }
}

/// <summary>Fields that the agent asks a person to fill in (FR-AGT-139).</summary>
/// <param name="Fields">The fields, 1 to 8.</param>
public sealed record InputPayload(IReadOnlyList<InputField> Fields) : InteractionPayload;

/// <summary>A field of an <see cref="InputPayload"/>.</summary>
/// <param name="Name">The name of the member of the answer.</param>
/// <param name="Label">What the person sees. The agent wrote it.</param>
/// <param name="Type">The type of the value.</param>
/// <param name="Required">Whether an answer must have it.</param>
public sealed record InputField(string Name, string Label, InputFieldType Type, bool Required)
{
    /// <summary>Gets the values to choose from when <see cref="Type"/> is <see cref="InputFieldType.Enum"/>, otherwise <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Values { get; init; }

    /// <summary>Gets the form of a text, such as <c>date</c> or <c>email</c>, or <see langword="null"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Format { get; init; }
}

#pragma warning disable CA1720 // The names are those of the JSON Schema types that the values have (FR-AGT-130).
/// <summary>The type of the value of an <see cref="InputField"/>.</summary>
public enum InputFieldType
{
    /// <summary>Text.</summary>
    String = 0,

    /// <summary>A number.</summary>
    Number = 1,

    /// <summary>A whole number.</summary>
    Integer = 2,

    /// <summary>Yes or no.</summary>
    Boolean = 3,

    /// <summary>One of a few texts.</summary>
    Enum = 4,
}
#pragma warning restore CA1720

/// <summary>Options of which the agent asks a person to choose one (FR-AGT-139).</summary>
/// <param name="Options">The options, 2 to 8.</param>
public sealed record ChoicePayload(IReadOnlyList<ChoiceOption> Options) : InteractionPayload;

/// <summary>An option of a <see cref="ChoicePayload"/>.</summary>
/// <param name="Id">The ID, which the answer names.</param>
/// <param name="Label">What the person sees. The agent wrote it.</param>
public sealed record ChoiceOption(string Id, string Label);
