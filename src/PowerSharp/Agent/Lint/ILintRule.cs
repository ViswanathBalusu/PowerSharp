// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// One lint rule (spec 38 section 7): it looks at the deck or at one slide and reports what is wrong, with a suggested fix where the fix
/// is mechanical.
/// </summary>
/// <remarks>
/// <para>
/// A rule has one code, the <see cref="LintRuleDescriptor.Id"/> of its <see cref="Descriptor"/>, and every finding it reports carries
/// that code. <see cref="DeckLinter"/> adds the severity, the thresholds in effect and the message, so a rule only says where the problem
/// is, what it measured and which operations fix it (<see cref="LintContext.Report"/>). An <see cref="ILintRuleModule"/> contributes
/// rules; nothing is discovered by reflection, which keeps lint safe under NativeAOT and trimming (NFR-AIX-003).
/// </para>
/// <para>
/// An implementation has no state of its own between calls and is safe to call from several threads. It reads the model without
/// changing it, reports in an order that depends on the model only, does not keep the context after it returns, and looks at
/// <see cref="LintContext.CancellationToken"/> in long loops. An exception that it throws ends this call only: the linter discards what
/// the call reported, notes the failure (<see cref="LintNoteKind.RuleFailed"/>) and goes on with the next rule and the next slide.
/// </para>
/// </remarks>
public interface ILintRule
{
    /// <summary>Gets what the rule declares about itself: its code, target, thresholds and needs. It is the same object on every call.</summary>
    LintRuleDescriptor Descriptor { get; }

    /// <summary>Checks the deck (<see cref="LintRuleTarget.Deck"/>) or one slide (<see cref="LintRuleTarget.Slide"/>) and reports findings.</summary>
    /// <param name="context">What to check, the thresholds in effect and the place to report to.</param>
    void Check(LintContext context);
}

/// <summary>
/// A set of lint rules that the core, the rendering package or an area contributes (spec 38 FR-AIX-160). Hosts register modules
/// explicitly with a <see cref="LintRuleRegistryBuilder"/>.
/// </summary>
/// <remarks>An implementation is immutable: its members return the same values on every call.</remarks>
public interface ILintRuleModule
{
    /// <summary>Gets the module name, which errors about its registration quote, for example <c>PowerSharp.Tables</c>.</summary>
    string Name { get; }

    /// <summary>Gets the rules of the module.</summary>
    IReadOnlyList<ILintRule> Rules { get; }

    /// <summary>
    /// Gets a value indicating whether the module brings layout measurements, which the rules that declare
    /// <see cref="LintRuleDescriptor.RequiresLayout"/> need. Only the module of <c>PowerSharp.Rendering</c>, when it was given a measurement
    /// service, returns <see langword="true"/> (FR-AIX-051).
    /// </summary>
    bool ProvidesLayout => false;
}
