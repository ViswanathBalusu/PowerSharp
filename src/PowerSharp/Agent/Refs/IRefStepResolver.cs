// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Resolves one kind of element-ref step against the node its parent resolved to (spec 38 section 4.2, FR-AIX-101, FR-AIX-210).
/// </summary>
/// <remarks>
/// <para>
/// Area chapters add their steps by implementing this interface and registering the implementation explicitly with a
/// <see cref="RefResolver"/>; the grammar parser does not change, and only the step kinds of <see cref="RefStepKind"/> exist. A step's
/// meaning may depend on its parent (<c>node:</c> under a SmartArt frame or under <c>timing</c>, <c>cell:</c> under a table or a
/// worksheet), so several resolvers may register the same <see cref="Kind"/>: the resolver tries them in registration order and uses
/// the first one whose result is applicable.
/// </para>
/// <para>
/// An implementation must be deterministic, must not change the model (resolution is a read) and must be safe to call from several
/// threads on an unchanged presentation. It reports failures as <see cref="RefStepResult.Failed(RefErrorReason, string)"/>, not as
/// exceptions.
/// </para>
/// </remarks>
public interface IRefStepResolver
{
    /// <summary>Gets the kind of step this resolver resolves.</summary>
    RefStepKind Kind { get; }

    /// <summary>Resolves <paramref name="refStep"/> under <paramref name="parent"/>.</summary>
    /// <param name="parent">
    /// The node the scope and the earlier steps resolved to: the <see cref="Presentation"/> for <c>deck</c>, otherwise a model node such
    /// as a page, a shape, a text body or a paragraph.
    /// </param>
    /// <param name="refStep">The step, whose <see cref="RefStep.Kind"/> is <see cref="Kind"/>.</param>
    /// <returns>
    /// <see cref="RefStepResult.Found(object)"/> with the node; <see cref="RefStepResult.Failed(RefErrorReason, string)"/> when the step
    /// applies to the parent but addresses nothing; or <see cref="RefStepResult.NotApplicable"/> when this resolver does not handle
    /// parents of that type.
    /// </returns>
    RefStepResult Resolve(object parent, RefStep refStep);

    /// <summary>
    /// The inverse of <see cref="Resolve(object, RefStep)"/>: gives the step of this resolver's <see cref="Kind"/> that leads from
    /// <paramref name="parent"/> to <paramref name="node"/> (spec 38 FR-AIX-100). <see cref="ElementRef.Of(object)"/> asks the
    /// registered resolvers this for each ancestor of a node, nearest first, until one of them answers.
    /// </summary>
    /// <param name="parent">
    /// An ancestor of <paramref name="node"/> in the model: the node a ref would resolve to before the step. It need not be the
    /// direct <see cref="ModelNode.Parent"/>: a shape in a group is addressed directly under its page.
    /// </param>
    /// <param name="node">The node to address.</param>
    /// <param name="refStep">The step, with <see cref="RefStep.Kind"/> equal to <see cref="Kind"/>, or <c>default</c> when the result is <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when <c>Resolve(parent, refStep)</c> returns <paramref name="node"/> (the same instance); otherwise
    /// <see langword="false"/>. The default implementation returns <see langword="false"/>, which means the resolver's nodes have no
    /// canonical ref until it overrides this method. An implementation must be deterministic, must not change the model and must not
    /// build the step from document text.
    /// </returns>
    bool TryGetStep(object parent, object node, out RefStep refStep)
    {
        refStep = default;
        return false;
    }
}

/// <summary>The outcome of <see cref="IRefStepResolver.Resolve(object, RefStep)"/>: a node, a failure, or not applicable.</summary>
/// <remarks><c>default(RefStepResult)</c> is <see cref="NotApplicable"/>.</remarks>
public readonly struct RefStepResult : IEquatable<RefStepResult>
{
    private RefStepResult(object? node, RefErrorReason reason, string? message)
    {
        Node = node;
        Reason = reason;
        Message = message;
    }

    /// <summary>Gets the result of a resolver that does not handle parents of the given type, so that the next resolver is tried.</summary>
    public static RefStepResult NotApplicable => default;

    /// <summary>Gets the node the step resolved to, or <see langword="null"/> when it did not resolve.</summary>
    public object? Node { get; }

    /// <summary>Gets the reason of a failure; <see cref="RefErrorReason.NotFound"/> when there is none.</summary>
    public RefErrorReason Reason { get; }

    /// <summary>
    /// Gets the sentence that says what was found instead, for example <c>The text body has 2 paragraphs.</c>, or
    /// <see langword="null"/> when the step resolved or did not apply.
    /// </summary>
    public string? Message { get; }

    /// <summary>Gets a value indicating whether the step resolved to <see cref="Node"/>.</summary>
    public bool IsFound => Node is not null;

    /// <summary>Gets a value indicating whether the resolver handled the parent: the step resolved or failed.</summary>
    public bool IsApplicable => Node is not null || Message is not null;

    /// <summary>Returns the result of a step that resolved.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    public static RefStepResult Found(object node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new RefStepResult(node, RefErrorReason.NotFound, null);
    }

    /// <summary>Returns the result of a step that applies to its parent but addresses nothing.</summary>
    /// <param name="reason">The reason code.</param>
    /// <param name="message">
    /// A sentence, ending with a full stop, that says what the parent has instead, for example <c>The page has no shape with ID 9.</c>
    /// It must not quote document content.
    /// </param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="message"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/> is not a defined reason.</exception>
    public static RefStepResult Failed(RefErrorReason reason, string message)
    {
        ArgumentException.ThrowIfNullOrEmpty(message);
        if (reason is < RefErrorReason.NotFound or > RefErrorReason.InvalidRange)
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "The value is not a defined ref error reason.");
        }

        return new RefStepResult(null, reason, message);
    }

    /// <summary>Tells whether two results are equal.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they have the same node (by reference), reason and message.</returns>
    public static bool operator ==(RefStepResult left, RefStepResult right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two results differ.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they differ in node, reason or message.</returns>
    public static bool operator !=(RefStepResult left, RefStepResult right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this result equals another: the same node (by reference), reason and message (ordinal).</summary>
    /// <param name="other">The other result.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(RefStepResult other)
    {
        return ReferenceEquals(Node, other.Node) && Reason == other.Reason && string.Equals(Message, other.Message, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefStepResult other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Node is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Node),
            Reason,
            Message is null ? 0 : string.GetHashCode(Message, StringComparison.Ordinal));
    }
}
