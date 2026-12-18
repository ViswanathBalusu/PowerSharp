// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Resolves element refs against a presentation: the scope to a page or the presentation, then each step through the registered
/// <see cref="IRefStepResolver"/> implementations (spec 38 section 4.2, FR-AIX-001, FR-AIX-101, FR-AIX-102, FR-AIX-210).
/// </summary>
/// <remarks>
/// <para>
/// The scopes resolve as spec 07 section 12.2 says: <c>deck</c> to the <see cref="Presentation"/>; <c>slide:</c>, <c>layout:</c> and
/// <c>master:</c> to the <see cref="Slide"/>, <see cref="SlideLayout"/> or <see cref="SlideMaster"/> with that file ID;
/// <c>notesMaster</c> and <c>handoutMaster</c> to the <see cref="NotesMaster"/> and <see cref="HandoutMaster"/>. The
/// <c>notes:</c>, <c>section:</c>, <c>image:</c> and <c>theme:</c> scopes report <see cref="RefErrorReason.NotSupported"/> until the
/// document model has notes slides, sections, presentation images and named themes (a <c>notes:</c> scope whose slide does not exist
/// reports <see cref="RefErrorReason.NotFound"/>).
/// </para>
/// <para>
/// Each step is given to the resolvers registered for its <see cref="RefStep.Kind"/>, in registration order, with the node the scope
/// and the earlier steps resolved to; the first applicable result wins. A step kind without a resolver fails with
/// <see cref="RefErrorReason.NotSupported"/>, a step that no resolver accepts under its parent with
/// <see cref="RefErrorReason.StepNotApplicable"/>. <see cref="Default"/> registers the core steps: <c>shape</c>, <c>text</c>,
/// <c>para</c>, <c>run</c> and <c>math</c> (spec 09, 11 and 19), <c>comment</c> (spec 07), and <c>timing</c> and <c>node</c> under
/// <c>timing</c> (spec 20).
/// </para>
/// <para>
/// A text range at the end of the ref is not checked here; the resolved node is the element the range lies in. Resolution reads the
/// model and never changes it or its <see cref="Presentation.Version"/>. A resolver is immutable and safe to use from several threads;
/// resolving against one presentation from several threads is safe while nobody changes it (spec 01 section 8).
/// </para>
/// </remarks>
public sealed class RefResolver
{
    // Indexed by RefStepKind up to the largest registered kind; an empty array for a kind without resolver.
    private readonly IRefStepResolver[][] _byKind;

    // Every registered resolver in registration order, for the inverse direction (Of).
    private readonly IRefStepResolver[] _registered;

    /// <summary>Creates a resolver with exactly the given step resolvers.</summary>
    /// <param name="stepResolvers">
    /// The step resolvers, tried in this order for steps of their kind. To extend the core set, pass
    /// <see cref="StepResolvers"/> of <see cref="Default"/> followed by the area resolvers.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="stepResolvers"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A resolver reports a <see cref="IRefStepResolver.Kind"/> that is not a defined step kind.</exception>
    public RefResolver(IEnumerable<IRefStepResolver> stepResolvers)
    {
        ArgumentNullException.ThrowIfNull(stepResolvers);
        var all = new List<IRefStepResolver>();
        var byKind = new List<List<IRefStepResolver>?>();
        foreach (IRefStepResolver resolver in stepResolvers)
        {
            if (resolver is null)
            {
                throw new ArgumentNullException(nameof(stepResolvers), "The step resolvers must not contain null.");
            }

            RefStepKind kind = resolver.Kind;
            if (!RefGrammar.IsDefined(kind))
            {
                throw new ArgumentException(
                    "The step resolver " + resolver.GetType().Name + " reports the kind " + ((int)kind).ToString(CultureInfo.InvariantCulture)
                        + ", which is not a step of the grammar (FR-AIX-210).",
                    nameof(stepResolvers));
            }

            all.Add(resolver);
            while (byKind.Count <= (int)kind)
            {
                byKind.Add(null);
            }

            (byKind[(int)kind] ??= []).Add(resolver);
        }

        _byKind = new IRefStepResolver[byKind.Count][];
        for (int i = 0; i < _byKind.Length; i++)
        {
            _byKind[i] = byKind[i]?.ToArray() ?? [];
        }

        _registered = all.ToArray();
        StepResolvers = new ReadOnlyCollection<IRefStepResolver>(_registered);
    }

    /// <summary>Gets the resolver with the core step resolvers, which <see cref="ElementRef.Resolve(Presentation)"/> uses.</summary>
    public static RefResolver Default { get; } = new(CoreStepResolvers.All);

    /// <summary>Gets the registered step resolvers in registration order.</summary>
    public IReadOnlyList<IRefStepResolver> StepResolvers { get; }

    /// <summary>Gets the registered resolvers without a wrapper; callers must not change the array.</summary>
    internal IRefStepResolver[] Registered => _registered;

    /// <summary>
    /// Returns the canonical ref of a model node, the inverse of <see cref="Resolve(Presentation, ElementRef)"/>: resolving the ref
    /// against the node's presentation returns the same node (spec 38 FR-AIX-100). The steps come from the registered resolvers'
    /// <see cref="IRefStepResolver.TryGetStep(object, object, out RefStep)"/>.
    /// </summary>
    /// <param name="node">The presentation, a page or a node inside a page.</param>
    /// <returns>The ref: <c>deck</c> for the presentation, otherwise a scope and the steps that lead to the node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The node is not addressable: it is detached, its page is not part of the presentation, it is not a model node, or no registered
    /// resolver addresses it. The message names the type, never document text.
    /// </exception>
    public ElementRef Of(object node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return TryOf(node, out ElementRef? reference, out string? problem) ? reference : throw new ArgumentException(problem, nameof(node));
    }

    /// <summary>Tries to create the canonical ref of a model node (see <see cref="Of(object)"/>).</summary>
    /// <param name="node">The node, or <see langword="null"/>.</param>
    /// <param name="reference">The ref, or <see langword="null"/> when the node is <see langword="null"/> or not addressable.</param>
    /// <returns><see langword="true"/> when the node has a canonical ref.</returns>
    public bool TryOf(object? node, [NotNullWhen(true)] out ElementRef? reference)
    {
        if (node is null)
        {
            reference = null;
            return false;
        }

        return TryOf(node, out reference, out _);
    }

    /// <summary>Resolves a ref against a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref.</param>
    /// <returns>The node the ref addresses, or the error that says where and why it does not resolve.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public RefResolution Resolve(Presentation presentation, ElementRef reference)
    {
        return TryResolve(presentation, reference, out object? node, out RefError? error) ? new RefResolution(node, null) : new RefResolution(null, error);
    }

    /// <summary>Tries to resolve a ref against a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reference">The ref.</param>
    /// <param name="node">
    /// The node the ref addresses: the <see cref="Presentation"/>, a page, a shape, a text body, a paragraph, an inline item or the node
    /// of an area step; <see langword="null"/> when the ref does not resolve.
    /// </param>
    /// <param name="error">Where and why the ref does not resolve, or <see langword="null"/> when it resolves.</param>
    /// <returns><see langword="true"/> when the ref resolves.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    public bool TryResolve(Presentation presentation, ElementRef reference, [NotNullWhen(true)] out object? node, [NotNullWhen(false)] out RefError? error)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(reference);
        node = null;
        object? current = ResolveScope(presentation, reference, out RefError? scopeError);
        if (current is null)
        {
            error = scopeError!;
            return false;
        }

        error = null;

        ReadOnlySpan<RefStep> steps = reference.StepSpan;
        for (int i = 0; i < steps.Length; i++)
        {
            RefStep step = steps[i];
            IRefStepResolver[] candidates = (int)step.Kind < _byKind.Length ? _byKind[(int)step.Kind] : [];
            if (candidates.Length == 0)
            {
                error = RefError.ForStep(
                    reference,
                    i,
                    RefErrorReason.NotSupported,
                    "This build has no resolver for '" + step.Name + "' steps.");
                return false;
            }

            RefStepResult result = RefStepResult.NotApplicable;
            foreach (IRefStepResolver candidate in candidates)
            {
                result = candidate.Resolve(current, step);
                if (result.IsApplicable)
                {
                    break;
                }
            }

            if (!result.IsApplicable)
            {
                error = RefError.ForStep(
                    reference,
                    i,
                    RefErrorReason.StepNotApplicable,
                    "'" + step.Name + "' cannot follow " + Describe(current) + ".");
                return false;
            }

            if (result.Node is null)
            {
                error = RefError.ForStep(reference, i, result.Reason, result.Message!);
                return false;
            }

            current = result.Node;
        }

        node = current;
        return true;
    }

    private bool TryOf(object node, [NotNullWhen(true)] out ElementRef? reference, [NotNullWhen(false)] out string? problem)
    {
        return ElementRefFactory.TryCreate(this, node, out reference, out problem);
    }

    private static object? ResolveScope(Presentation presentation, ElementRef reference, out RefError? error)
    {
        error = null;
        RefScope scope = reference.Scope;
        switch (scope.Kind)
        {
            case RefScopeKind.Deck:
                return presentation;

            case RefScopeKind.Slide:
            case RefScopeKind.Layout:
            case RefScopeKind.Master:
                return ResolvePage(presentation, reference, scope, out error);

            case RefScopeKind.Notes:
                error = presentation.Slides.FindById(scope.Id) is null
                    ? RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no slide with ID " + Number(scope.Id) + ".")
                    : RefError.ForScope(reference, RefErrorReason.NotSupported, "This build does not model notes slides yet.");
                return null;

            case RefScopeKind.NotesMaster:
                if (presentation.NotesMaster is { } notesMaster)
                {
                    return notesMaster;
                }

                error = RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no notes master.");
                return null;

            case RefScopeKind.HandoutMaster:
                if (presentation.HandoutMaster is { } handoutMaster)
                {
                    return handoutMaster;
                }

                error = RefError.ForScope(reference, RefErrorReason.NotFound, "The deck has no handout master.");
                return null;

            case RefScopeKind.Section:
                error = RefError.ForScope(reference, RefErrorReason.NotSupported, "This build does not model sections yet.");
                return null;

            case RefScopeKind.Image:
                error = RefError.ForScope(reference, RefErrorReason.NotSupported, "This build does not model presentation images yet.");
                return null;

            default:
                error = RefError.ForScope(reference, RefErrorReason.NotSupported, "This build does not model named themes yet.");
                return null;
        }
    }

    private static SlideBase? ResolvePage(Presentation presentation, ElementRef reference, RefScope scope, out RefError? error)
    {
        error = null;
        SlideBase? page = presentation.FindById(scope.Id);
        bool matches = scope.Kind switch
        {
            RefScopeKind.Slide => page is Slide,
            RefScopeKind.Layout => page is SlideLayout,
            _ => page is SlideMaster,
        };
        if (matches)
        {
            return page;
        }

        string wanted = RefGrammar.NameOf(scope.Kind);
        string detail = page switch
        {
            Slide => "ID " + Number(scope.Id) + " is a slide; address it as 'slide:" + Number(scope.Id) + "'.",
            SlideLayout => "ID " + Number(scope.Id) + " is a layout; address it as 'layout:" + Number(scope.Id) + "'.",
            SlideMaster => "ID " + Number(scope.Id) + " is a master; address it as 'master:" + Number(scope.Id) + "'.",
            _ => "The deck has no " + wanted + " with ID " + Number(scope.Id) + ".",
        };
        error = RefError.ForScope(reference, RefErrorReason.NotFound, detail);
        return null;
    }

    private static string Describe(object node)
    {
        return node switch
        {
            Presentation => "the deck scope",
            _ => "a node of type " + node.GetType().Name,
        };
    }

    private static string Number(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// The outcome of resolving an element ref (<see cref="RefResolver.Resolve(Presentation, ElementRef)"/>,
/// <see cref="ElementRef.Resolve(Presentation)"/>): the addressed node, or the error (spec 38 section 4.2).
/// </summary>
/// <remarks><c>default(RefResolution)</c> has neither a node nor an error and is not <see cref="Succeeded"/>.</remarks>
public readonly struct RefResolution : IEquatable<RefResolution>
{
    /// <summary>Initializes a result.</summary>
    /// <param name="node">The node, or <see langword="null"/>.</param>
    /// <param name="error">The error, or <see langword="null"/>.</param>
    internal RefResolution(object? node, RefError? error)
    {
        Node = node;
        Error = error;
    }

    /// <summary>
    /// Gets the node the ref addresses: the <see cref="Presentation"/>, a page, a shape, a text body, a paragraph, an inline item or the
    /// node of an area step; <see langword="null"/> when the ref does not resolve.
    /// </summary>
    public object? Node { get; }

    /// <summary>Gets where and why the ref does not resolve, or <see langword="null"/> when it resolves.</summary>
    public RefError? Error { get; }

    /// <summary>Gets a value indicating whether the ref resolved to <see cref="Node"/>.</summary>
    [MemberNotNullWhen(true, nameof(Node))]
    public bool Succeeded => Node is not null;

    /// <summary>Tells whether two results are equal.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they have the same node and error (by reference).</returns>
    public static bool operator ==(RefResolution left, RefResolution right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two results differ.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they differ in node or error.</returns>
    public static bool operator !=(RefResolution left, RefResolution right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this result equals another: the same node and the same error, both by reference.</summary>
    /// <param name="other">The other result.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(RefResolution other)
    {
        return ReferenceEquals(Node, other.Node) && ReferenceEquals(Error, other.Error);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefResolution other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Node is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Node),
            Error is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Error));
    }

    /// <summary>Returns a short description: the type of the node, or the error message.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Node is not null ? "resolved to " + Node.GetType().Name : Error?.Message ?? "not resolved";
    }
}
