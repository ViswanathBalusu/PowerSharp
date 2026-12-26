// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The immutable set of lint rules that a <see cref="DeckLinter"/> runs (spec 38 FR-AIX-160). Create one with
/// <see cref="LintRuleRegistryBuilder"/>, or use <see cref="Core"/>. It is safe to use from several threads.
/// </summary>
public sealed class LintRuleRegistry
{
    private static readonly Lazy<LintRuleRegistry> s_core = new(static () => new LintRuleRegistryBuilder().AddCore().Build());

    private readonly FrozenDictionary<string, LintRuleDescriptor> _byId;

    /// <summary>Creates a registry from checked parts.</summary>
    /// <param name="modules">The modules, in registration order.</param>
    /// <param name="entries">The rules with their descriptors, in ordinal order of their codes, which are unique.</param>
    /// <param name="isLayoutAvailable">Whether a module provides layout measurements.</param>
    internal LintRuleRegistry(ILintRuleModule[] modules, (ILintRule Rule, LintRuleDescriptor Descriptor)[] entries, bool isLayoutAvailable)
    {
        Modules = modules.AsReadOnly();
        Entries = entries;
        IsLayoutAvailable = isLayoutAvailable;
        LintRuleDescriptor[] descriptors = Array.ConvertAll(entries, static entry => entry.Descriptor);
        Rules = descriptors.AsReadOnly();
        _byId = descriptors.ToFrozenDictionary(static descriptor => descriptor.Id, StringComparer.Ordinal);
    }

    /// <summary>Gets the registry of the core rules, which run without <c>PowerSharp.Rendering</c> (FR-AIX-050).</summary>
    public static LintRuleRegistry Core => s_core.Value;

    /// <summary>Gets the registered modules, in registration order.</summary>
    public IReadOnlyList<ILintRuleModule> Modules { get; }

    /// <summary>Gets what the registered rules declare, in ordinal order of their codes.</summary>
    public IReadOnlyList<LintRuleDescriptor> Rules { get; }

    /// <summary>Gets a value indicating whether a module provides layout measurements, so that the rules that need them run.</summary>
    public bool IsLayoutAvailable { get; }

    /// <summary>Gets the rules with their descriptors, in ordinal order of the codes.</summary>
    internal (ILintRule Rule, LintRuleDescriptor Descriptor)[] Entries { get; }

    /// <summary>Looks up a rule by its code.</summary>
    /// <param name="id">The code, for example <c>PSL3801</c>.</param>
    /// <param name="rule">What the rule declares, or <see langword="null"/> when no module contributes the rule.</param>
    /// <returns><see langword="true"/> when the rule is registered.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public bool TryGetRule(string id, [NotNullWhen(true)] out LintRuleDescriptor? rule)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _byId.TryGetValue(id, out rule);
    }
}

/// <summary>
/// Combines <see cref="ILintRuleModule"/>s into a <see cref="LintRuleRegistry"/> (spec 38 FR-AIX-160). Hosts add the modules they use
/// explicitly; nothing is discovered by reflection.
/// </summary>
/// <remarks>
/// The order in which modules are added has no effect on lint results. A builder is not thread-safe. It can build several registries; each
/// sees the modules added so far.
/// </remarks>
public sealed class LintRuleRegistryBuilder
{
    private readonly List<ILintRuleModule> _modules = [];

    /// <summary>Adds a module.</summary>
    /// <param name="module">The module.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="module"/> is <see langword="null"/>.</exception>
    public LintRuleRegistryBuilder Add(ILintRuleModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        _modules.Add(module);
        return this;
    }

    /// <summary>Adds the modules of the core package, whose rules need no rendering.</summary>
    /// <returns>This builder.</returns>
    public LintRuleRegistryBuilder AddCore()
    {
        _modules.AddRange(CoreLintModules.All);
        return this;
    }

    /// <summary>Builds the registry of the modules added so far.</summary>
    /// <returns>The registry, which may have no rules.</returns>
    /// <exception cref="InvalidOperationException">
    /// The modules do not combine; the message lists every problem: a module added twice, without a name or with the name of another, a
    /// module without a rule list, a rule or descriptor that is <see langword="null"/>, or two rules with the same code.
    /// </exception>
    public LintRuleRegistry Build()
    {
        var problems = new List<string>();
        ILintRuleModule[] modules = [.. _modules];
        var entries = new List<(ILintRule Rule, LintRuleDescriptor Descriptor)>();
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<ILintRuleModule>(ReferenceEqualityComparer.Instance);
        bool isLayoutAvailable = false;
        for (int m = 0; m < modules.Length; m++)
        {
            ILintRuleModule module = modules[m];
            string? name = module.Name;
            string label = string.IsNullOrEmpty(name) ? "at position " + Number(m) : "'" + MessageText.Sanitize(name) + "'";
            if (!seen.Add(module))
            {
                problems.Add("The module " + label + " is added twice.");
                continue;
            }

            if (string.IsNullOrEmpty(name))
            {
                problems.Add("The module " + label + " has no name.");
            }
            else if (!names.Add(name))
            {
                problems.Add("Two modules are named " + label + ".");
            }

            isLayoutAvailable |= module.ProvidesLayout;
            if (module.Rules is not { } rules)
            {
                problems.Add("The module " + label + " has no rule list.");
                continue;
            }

            for (int i = 0; i < rules.Count; i++)
            {
                if (rules[i] is not { Descriptor: { } descriptor } rule)
                {
                    problems.Add("Rule " + Number(i) + " of the module " + label + " is null or has no descriptor.");
                }
                else if (!owners.TryAdd(descriptor.Id, label))
                {
                    problems.Add("The rule " + descriptor.Id + " is registered twice: by the module " + owners[descriptor.Id] + " and by the module " + label + ".");
                }
                else
                {
                    entries.Add((rule, descriptor));
                }
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The lint rule modules do not combine:\n" + string.Join('\n', problems));
        }

        entries.Sort(static (a, b) => string.CompareOrdinal(a.Descriptor.Id, b.Descriptor.Id));
        return new LintRuleRegistry(modules, [.. entries], isLayoutAvailable);
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// The lint rule modules of the core package (FR-AIX-050, FR-AIX-160): the explicit composition root that
/// <see cref="LintRuleRegistryBuilder.AddCore"/> registers. A chapter whose model is in the core assembly adds its module here.
/// </summary>
internal static class CoreLintModules
{
    /// <summary>Gets the modules: <see cref="Rules.CoreLintModule"/>, which lists the core rules, and the modules of core chapters that bring their own.</summary>
    internal static ILintRuleModule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [Rules.CoreLintModule.Instance, Media.MediaLintModule.Instance]);
}
