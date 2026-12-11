// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The validated, immutable value of <see cref="ResourceLimits.ActionOverrides"/> (FR-DIA-135): a copy of the caller's entries,
/// sorted by limit name so that enumeration is deterministic, with value equality so that two <see cref="ResourceLimits"/> that
/// override the same actions are equal.
/// </summary>
internal sealed class ActionOverrideDictionary : IReadOnlyDictionary<LimitId, LimitAction>, IEquatable<ActionOverrideDictionary>
{
    private readonly KeyValuePair<LimitId, LimitAction>[] _entries;

    private ActionOverrideDictionary(KeyValuePair<LimitId, LimitAction>[] entries)
    {
        _entries = entries;
    }

    /// <summary>Gets the dictionary without entries.</summary>
    internal static ActionOverrideDictionary Empty { get; } = new([]);

    public int Count => _entries.Length;

    public IEnumerable<LimitId> Keys
    {
        get
        {
            foreach (KeyValuePair<LimitId, LimitAction> entry in _entries)
            {
                yield return entry.Key;
            }
        }
    }

    public IEnumerable<LimitAction> Values
    {
        get
        {
            foreach (KeyValuePair<LimitId, LimitAction> entry in _entries)
            {
                yield return entry.Value;
            }
        }
    }

    public LimitAction this[LimitId key] => TryGetValue(key, out LimitAction action) ? action : throw new KeyNotFoundException(string.Create(CultureInfo.InvariantCulture, $"No action is overridden for '{key.Name}'."));

    /// <summary>Checks the entries against the rules of the catalog and copies them.</summary>
    /// <param name="source">The entries of the caller.</param>
    /// <param name="paramName">The name of the property that is being set, for the exception.</param>
    /// <returns>The copy, or <see langword="null"/> when there is no entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// A key is not the name of a limit, an action is not allowed for its limit (spec 05 section 8.1), or a limit is listed twice.
    /// </exception>
    internal static ActionOverrideDictionary? Create(IReadOnlyDictionary<LimitId, LimitAction> source, string paramName)
    {
        ArgumentNullException.ThrowIfNull(source, paramName);
        List<KeyValuePair<LimitId, LimitAction>> entries = [];
        foreach (KeyValuePair<LimitId, LimitAction> entry in source)
        {
            int rule = ResourceLimits.ActionRule(entry.Key.Name);
            if (rule < 0)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'{entry.Key.Name}' is not the name of a limit."), paramName);
            }

            if (!IsAllowed(rule, entry.Value))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The action {entry.Value} is not allowed for {entry.Key.Name}, which allows {Describe(rule)} (spec 05 section 8.1)."),
                    paramName);
            }

            entries.Add(entry);
        }

        if (entries.Count == 0)
        {
            return null;
        }

        entries.Sort(static (a, b) => string.CompareOrdinal(a.Key.Name, b.Key.Name));
        for (int i = 1; i < entries.Count; i++)
        {
            if (string.Equals(entries[i - 1].Key.Name, entries[i].Key.Name, StringComparison.Ordinal))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The limit '{entries[i].Key.Name}' is listed twice."), paramName);
            }
        }

        return new ActionOverrideDictionary([.. entries]);
    }

    public bool ContainsKey(LimitId key)
    {
        return TryGetValue(key, out _);
    }

    public bool TryGetValue(LimitId key, out LimitAction value)
    {
        int low = 0;
        int high = _entries.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            int order = string.CompareOrdinal(_entries[middle].Key.Name, key.Name);
            if (order == 0)
            {
                value = _entries[middle].Value;
                return true;
            }

            if (order < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        value = default;
        return false;
    }

    public IEnumerator<KeyValuePair<LimitId, LimitAction>> GetEnumerator()
    {
        return ((IEnumerable<KeyValuePair<LimitId, LimitAction>>)_entries).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public bool Equals(ActionOverrideDictionary? other)
    {
        if (other is null || other._entries.Length != _entries.Length)
        {
            return false;
        }

        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Key != other._entries[i].Key || _entries[i].Value != other._entries[i].Value)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as ActionOverrideDictionary);
    }

    public override int GetHashCode()
    {
        HashCode hash = default;
        foreach (KeyValuePair<LimitId, LimitAction> entry in _entries)
        {
            hash.Add(entry.Key);
            hash.Add(entry.Value);
        }

        return hash.ToHashCode();
    }

    public override string ToString()
    {
        StringBuilder text = new("{");
        for (int i = 0; i < _entries.Length; i++)
        {
            text.Append(i == 0 ? " " : ", ").Append(_entries[i].Key.Name).Append(": ").Append(_entries[i].Value.ToString());
        }

        return text.Append(_entries.Length == 0 ? "}" : " }").ToString();
    }

    private static bool IsAllowed(int rule, LimitAction action)
    {
        return action switch
        {
            LimitAction.Fail => (rule & ResourceLimits.AllowsFail) != 0,
            LimitAction.Clamp => (rule & ResourceLimits.AllowsClamp) != 0,
            _ => false,
        };
    }

    private static string Describe(int rule)
    {
        return (rule & (ResourceLimits.AllowsFail | ResourceLimits.AllowsClamp)) switch
        {
            ResourceLimits.AllowsFail => "only Fail",
            ResourceLimits.AllowsClamp => "only Clamp",
            _ => "Fail and Clamp",
        };
    }
}
