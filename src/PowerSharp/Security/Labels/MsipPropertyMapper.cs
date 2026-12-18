// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Security;

/// <summary>What <see cref="MsipPropertyMapper.Read"/> did with the legacy label property groups of a document.</summary>
/// <param name="Created">The number of labels that were created from a group because the document has no label metadata part.</param>
/// <param name="Merged">The number of groups whose name, set date or action ID were attached to a label of the label metadata part (or to one created from the group).</param>
/// <param name="Malformed">The number of groups that could not be mapped (PS3212): the identifier in the property name is not a GUID, or a group that would create a label has no usable site, enabled, method or content bits value.</param>
internal readonly record struct MsipReadResult(int Created, int Merged, int Malformed);

/// <summary>
/// Maps the legacy sensitivity label custom properties <c>MSIP_Label_&lt;id&gt;_Enabled</c>, <c>_SetDate</c>, <c>_Method</c>, <c>_Name</c>, <c>_SiteId</c>, <c>_ActionId</c> and
/// <c>_ContentBits</c> of the custom document properties to the labels of <see cref="SecuritySettings.SensitivityLabels"/> and back (spec 32 section 6.5, FR-SEC-182, FR-SEC-183,
/// FR-SEC-189, SR-SEC-013).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading</b> (<see cref="Read"/>). The properties of one label form a group: the properties whose name is <c>MSIP_Label_</c>, an identifier, an underscore and one of the seven
/// suffixes (compared ignoring case, as the names of custom properties are). The identifier is a GUID that is not empty, with or without braces. The properties stay in the custom
/// property collection as they were read; mapping reads them and changes none.
/// </para>
/// <list type="number">
/// <item>The label metadata part has the labels it has (<see cref="LabelInfoWiring"/>). A group whose identifier matches the <see cref="SensitivityLabel.Id"/> of one or more of them gives
/// them its <see cref="SensitivityLabel.Name"/>, <see cref="SensitivityLabel.SetDate"/> and <see cref="SensitivityLabel.ActionId"/>. A group that carries a site identifier attaches only to
/// the labels of that tenant; one without a site identifier attaches to every label with the ID. Enabled, method, site and content bits of the group never override the label metadata part
/// (on conflict the part wins), and a group for an ID that the part does not list creates no label.</item>
/// <item>Only when the document has no label metadata part at all, a group that has a valid site identifier creates a label. A missing <c>_Enabled</c> reads as not enabled, a missing
/// <c>_Method</c> as <see cref="LabelAssignmentMethod.Standard"/> and a missing <c>_ContentBits</c> as <see cref="ContentMarkings.None"/>; a value that is present and not a value of its type
/// leaves the group unmapped. Content bits above the four known markings are dropped.</item>
/// </list>
/// <para>
/// <b>Writing</b> (<see cref="Write"/>) happens only when <see cref="LabelOptions.WriteLegacyCustomProperties"/> is set (FR-SEC-183); otherwise nothing is touched and the properties stay as
/// loaded. For every label that is not removed (the first one of an ID) the seven properties are written as strings (SR-SEC-013): <c>Enabled</c> as <c>true</c> or <c>false</c>, <c>SetDate</c>
/// as ISO 8601 UTC, <c>Method</c> as <c>Standard</c> or <c>Privileged</c>, <c>SiteId</c> and <c>ActionId</c> as GUIDs without braces, <c>ContentBits</c> as a decimal number and <c>Name</c> as given.
/// <c>SetDate</c>, <c>Name</c> and <c>ActionId</c> are written only when the label has a value; a property whose current value already says the same is left alone, so writing again
/// changes nothing. The properties of a label that was marked removed or deleted are removed, because a document with no label metadata part would read them back as a label in force; the
/// properties of a group that could not be mapped are never removed.
/// </para>
/// </remarks>
internal static class MsipPropertyMapper
{
    /// <summary>The start of the name of every legacy label property.</summary>
    internal const string Prefix = "MSIP_Label_";

    // The suffixes in the order PowerPoint writes the properties; the index is the value of Field.
    private static readonly string[] s_suffixes = ["Enabled", "SetDate", "Method", "Name", "SiteId", "ActionId", "ContentBits"];

    private enum Field
    {
        Enabled = 0,
        SetDate = 1,
        Method = 2,
        Name = 3,
        SiteId = 4,
        ActionId = 5,
        ContentBits = 6,
    }

    /// <summary>
    /// Reads the legacy label properties into the labels of <paramref name="settings"/> (FR-SEC-182).
    /// </summary>
    /// <param name="settings">The security settings whose labels were read from the label metadata part, if there is one.</param>
    /// <param name="custom">The custom properties of the document.</param>
    /// <param name="labelInfoPartExists">Whether the document has a label metadata part, even one with no label or one that could not be read.</param>
    /// <param name="reporter">The reporter that receives PS3212 for a group that is not a label, or <see langword="null"/>.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="custom"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A label would be created beyond the number of labels a document may hold.</exception>
    public static MsipReadResult Read(SecuritySettings settings, CustomPropertyCollection custom, bool labelInfoPartExists, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(custom);

        List<Group> groups = Collect(custom, reporter, out int malformed);
        int created = 0;
        int merged = 0;
        foreach (Group group in groups)
        {
            var values = new Values(group);
            List<SensitivityLabel> matches = LabelsWithId(settings.SensitivityLabels, group.Id);
            if (matches.Count > 0)
            {
                bool attached = false;
                foreach (SensitivityLabel label in matches)
                {
                    if (values.SiteId is { } site && label.SiteId != site)
                    {
                        continue;
                    }

                    values.Attach(label);
                    attached = true;
                }

                if (attached)
                {
                    merged++;
                }

                continue;
            }

            if (labelInfoPartExists)
            {
                continue;
            }

            if (!values.IsCreatable)
            {
                Report(reporter, group.IdText);
                malformed++;
                continue;
            }

            SensitivityLabel? fromGroup = settings.SensitivityLabels.AddLoaded(
                group.Id,
                values.SiteId!.Value,
                values.Enabled ?? false,
                removed: false,
                values.Method ?? LabelAssignmentMethod.Standard,
                (ContentMarkings)((values.Bits ?? 0) & LabelInfoReader.ModelBits));
            if (fromGroup is not null)
            {
                values.Attach(fromGroup);
                created++;
                merged++;
            }
        }

        return new MsipReadResult(created, merged, malformed);
    }

    /// <summary>
    /// Brings the legacy label properties up to date with the labels of <paramref name="settings"/>, when <paramref name="options"/> asks for it (FR-SEC-183, SR-SEC-013).
    /// </summary>
    /// <param name="settings">The security settings whose labels are saved.</param>
    /// <param name="custom">The custom properties of the document that is saved.</param>
    /// <param name="options">The label options of the save, or <see langword="null"/> for the defaults, which leave the properties as loaded.</param>
    /// <returns><see langword="true"/> when a property was added, changed or removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> or <paramref name="custom"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A property would be added beyond the number of custom properties a document may hold.</exception>
    public static bool Write(SecuritySettings settings, CustomPropertyCollection custom, LabelOptions? options)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(custom);
        if (options is not { WriteLegacyCustomProperties: true })
        {
            return false;
        }

        List<Group> groups = Collect(custom, reporter: null, out _);
        var byId = new Dictionary<Guid, Group>();
        foreach (Group group in groups)
        {
            byId[group.Id] = group;
        }

        var kept = new HashSet<Guid>();
        bool changed = false;
        foreach (SensitivityLabel label in settings.SensitivityLabels)
        {
            if (label.Removed || !kept.Add(label.Id))
            {
                continue;
            }

            _ = byId.TryGetValue(label.Id, out Group? existing);
            changed |= WriteLabel(custom, existing, label);
        }

        foreach (Group group in groups)
        {
            if (kept.Contains(group.Id) || !(settings.SensitivityLabels.Contains(group.Id) || new Values(group).IsCreatable))
            {
                continue;
            }

            foreach (CustomProperty? property in group.Properties)
            {
                if (property is not null)
                {
                    changed |= custom.Remove(property.Name);
                }
            }
        }

        return changed;
    }

    private static bool WriteLabel(CustomPropertyCollection custom, Group? group, SensitivityLabel label)
    {
        string idText = label.Id.ToString("D", CultureInfo.InvariantCulture);
        uint extra = LabelInfoReader.TryGetTexts(label, out LabelAttributeTexts? texts) ? texts.ExtraBits : 0;
        bool changed = Put(custom, group, idText, Field.Enabled, label.Enabled ? "true" : "false");
        if (label.SetDate is { } date)
        {
            changed |= Put(custom, group, idText, Field.SetDate, FormatDate(date));
        }

        changed |= Put(custom, group, idText, Field.Method, label.Method == LabelAssignmentMethod.Privileged ? "Privileged" : "Standard");
        if (label.Name is { } name)
        {
            changed |= Put(custom, group, idText, Field.Name, name);
        }

        changed |= Put(custom, group, idText, Field.SiteId, label.SiteId.ToString("D", CultureInfo.InvariantCulture));
        if (label.ActionId is { } action)
        {
            changed |= Put(custom, group, idText, Field.ActionId, action.ToString("D", CultureInfo.InvariantCulture));
        }

        changed |= Put(custom, group, idText, Field.ContentBits, ((uint)label.ContentMarkings | extra).ToString(CultureInfo.InvariantCulture));
        return changed;
    }

    // Sets one property of a group as a string. A property that exists and already says the same (read by the rules of its field, so that braces, letter case and the type of the
    // value do not matter) is left as it is.
    private static bool Put(CustomPropertyCollection custom, Group? group, string idText, Field field, string text)
    {
        CustomProperty? existing = group?.Properties[(int)field];
        if (existing is null)
        {
            _ = custom.Set(Prefix + idText + "_" + s_suffixes[(int)field], PropertyValue.From(text));
            return true;
        }

        if (string.Equals(Canonical(field, existing.Value), text, StringComparison.Ordinal))
        {
            return false;
        }

        existing.Value = PropertyValue.From(text);
        return true;
    }

    // The text that SR-SEC-013 writes for the value of a property, or null when the value is not one of its field.
    private static string? Canonical(Field field, PropertyValue value)
    {
        switch (field)
        {
            case Field.Enabled:
                return TryReadBoolean(value, out bool enabled) ? (enabled ? "true" : "false") : null;
            case Field.SetDate:
                return TryReadDate(value, out DateTimeOffset date) ? FormatDate(date) : null;
            case Field.Method:
                return TryReadMethod(value, out LabelAssignmentMethod method) ? (method == LabelAssignmentMethod.Privileged ? "Privileged" : "Standard") : null;
            case Field.Name:
                return value.TryGet(out string? name) ? name : null;
            case Field.SiteId:
            case Field.ActionId:
                return TryReadGuid(value, out Guid guid) ? guid.ToString("D", CultureInfo.InvariantCulture) : null;
            default:
                return TryReadBits(value, out uint bits) ? bits.ToString(CultureInfo.InvariantCulture) : null;
        }
    }

    // ISO 8601 in UTC: whole seconds as in the properties of Office, with a fraction only when the date has one.
    private static string FormatDate(DateTimeOffset value)
    {
        DateTime utc = value.UtcDateTime;
        string format = utc.Ticks % TimeSpan.TicksPerSecond == 0 ? "yyyy-MM-dd'T'HH:mm:ss'Z'" : "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'";
        return utc.ToString(format, CultureInfo.InvariantCulture);
    }

    private static List<SensitivityLabel> LabelsWithId(SensitivityLabelCollection labels, Guid id)
    {
        var matches = new List<SensitivityLabel>();
        foreach (SensitivityLabel label in labels)
        {
            if (label.Id == id)
            {
                matches.Add(label);
            }
        }

        return matches;
    }

    // Finds the groups in the order in which their first property appears. A property of a group that repeats a field of it (the same ID written with and without braces) is not the
    // property of the group. A property that names a group by something that is not a GUID is reported and is not a group.
    private static List<Group> Collect(CustomPropertyCollection custom, DiagnosticsReporter? reporter, out int malformed)
    {
        var groups = new List<Group>();
        var byId = new Dictionary<Guid, Group>();
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        malformed = 0;
        foreach (CustomProperty property in custom)
        {
            if (!TryParseName(property.Name, out string idText, out Field field))
            {
                continue;
            }

            if (!SensitivityLabel.TryParseIdentifier(idText, out Guid id))
            {
                if (reported.Add(idText))
                {
                    Report(reporter, idText);
                    malformed++;
                }

                continue;
            }

            if (!byId.TryGetValue(id, out Group? group))
            {
                group = new Group(id, idText);
                byId.Add(id, group);
                groups.Add(group);
            }

            group.Properties[(int)field] ??= property;
        }

        return groups;
    }

    private static bool TryParseName(string name, out string idText, out Field field)
    {
        idText = string.Empty;
        field = Field.Enabled;
        if (!name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int last = name.LastIndexOf('_');
        if (last < Prefix.Length)
        {
            return false;
        }

        ReadOnlySpan<char> suffix = name.AsSpan(last + 1);
        for (int i = 0; i < s_suffixes.Length; i++)
        {
            if (suffix.Equals(s_suffixes[i], StringComparison.OrdinalIgnoreCase))
            {
                field = (Field)i;
                idText = name.Substring(Prefix.Length, last - Prefix.Length);
                return true;
            }
        }

        return false;
    }

    private static void Report(DiagnosticsReporter? reporter, string idText)
    {
        reporter?.Report(
            DiagnosticDescriptors.MalformedSensitivityLabelPreservedAndIgnored,
            new DiagnosticLocation(PartName: CustomPropertiesMapper.DefaultPartName),
            deduplicationKey: "PS3212:msip:" + idText.ToUpperInvariant());
    }

    // ---- values -----------------------------------------------------------------------------------------------------------------------

    private static bool TryReadBoolean(PropertyValue value, out bool result)
    {
        if (value.TryGet(out bool direct))
        {
            result = direct;
            return true;
        }

        result = false;
        if (!value.TryGet(out string? text))
        {
            return false;
        }

        string trimmed = text.Trim();
        if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "1", StringComparison.Ordinal))
        {
            result = true;
            return true;
        }

        return string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "0", StringComparison.Ordinal);
    }

    private static bool TryReadMethod(PropertyValue value, out LabelAssignmentMethod method)
    {
        method = LabelAssignmentMethod.Standard;
        if (!value.TryGet(out string? text))
        {
            return false;
        }

        string trimmed = text.Trim();
        if (string.Equals(trimmed, "Standard", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(trimmed, "Privileged", StringComparison.OrdinalIgnoreCase))
        {
            method = LabelAssignmentMethod.Privileged;
            return true;
        }

        return false;
    }

    private static bool TryReadDate(PropertyValue value, out DateTimeOffset date)
    {
        if (value.TryGet(out date))
        {
            return true;
        }

        return value.TryGet(out string? text)
            && DateTimeOffset.TryParse(text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date);
    }

    private static bool TryReadGuid(PropertyValue value, out Guid guid)
    {
        if (value.TryGet(out guid))
        {
            return guid != Guid.Empty;
        }

        return value.TryGet(out string? text) && SensitivityLabel.TryParseIdentifier(text.Trim(), out guid);
    }

    private static bool TryReadBits(PropertyValue value, out uint bits)
    {
        bits = 0;
        if (value.TryGet(out uint unsigned))
        {
            bits = unsigned;
            return true;
        }

        if (value.TryGet(out int signed))
        {
            bits = (uint)Math.Max(signed, 0);
            return signed >= 0;
        }

        if (value.TryGet(out long wide))
        {
            if (wide is < 0 or > uint.MaxValue)
            {
                return false;
            }

            bits = (uint)wide;
            return true;
        }

        return value.TryGet(out string? text) && LabelInfoReader.TryParseBits(text, out bits);
    }

    // The properties of one label, by field.
    private sealed class Group
    {
        public Group(Guid id, string idText)
        {
            Id = id;
            IdText = idText;
        }

        public Guid Id { get; }

        public string IdText { get; }

        public CustomProperty?[] Properties { get; } = new CustomProperty?[7];
    }

    // What a group says, read by the rules of each field; a field that is absent is null and one that is present but is no value of its type makes the group unfit to create a label.
    private sealed class Values
    {
        private readonly bool _enabledBad;
        private readonly bool _methodBad;
        private readonly bool _bitsBad;

        public Values(Group group)
        {
            CustomProperty?[] p = group.Properties;
            if (p[(int)Field.Enabled] is { } enabled)
            {
                if (TryReadBoolean(enabled.Value, out bool flag))
                {
                    Enabled = flag;
                }
                else
                {
                    _enabledBad = true;
                }
            }

            if (p[(int)Field.Method] is { } method)
            {
                if (TryReadMethod(method.Value, out LabelAssignmentMethod assignment))
                {
                    Method = assignment;
                }
                else
                {
                    _methodBad = true;
                }
            }

            if (p[(int)Field.ContentBits] is { } content)
            {
                if (TryReadBits(content.Value, out uint parsed))
                {
                    Bits = parsed;
                }
                else
                {
                    _bitsBad = true;
                }
            }

            if (p[(int)Field.SiteId] is { } site && TryReadGuid(site.Value, out Guid siteId))
            {
                SiteId = siteId;
            }

            if (p[(int)Field.ActionId] is { } action && TryReadGuid(action.Value, out Guid actionId))
            {
                ActionId = actionId;
            }

            if (p[(int)Field.SetDate] is { } date && TryReadDate(date.Value, out DateTimeOffset setDate))
            {
                SetDate = setDate;
            }

            if (p[(int)Field.Name] is { } name && name.Value.TryGet(out string? text))
            {
                Name = text;
            }
        }

        public bool? Enabled { get; }

        public LabelAssignmentMethod? Method { get; }

        public uint? Bits { get; }

        public Guid? SiteId { get; }

        public Guid? ActionId { get; }

        public DateTimeOffset? SetDate { get; }

        public string? Name { get; }

        public bool IsCreatable => SiteId is not null && !_enabledBad && !_methodBad && !_bitsBad;

        // Name, set date and action ID are what the label metadata part does not carry (FR-SEC-182).
        public void Attach(SensitivityLabel label)
        {
            if (Name is not null)
            {
                label.Name = Name;
            }

            if (SetDate is { } date)
            {
                label.SetDate = date;
            }

            if (ActionId is { } action)
            {
                label.ActionId = action;
            }
        }
    }
}
