// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Spreadsheet.Package;

/// <content>
/// The writer of loaded workbooks (spec 16 FR-CHM-280, FR-CHM-281, SR-CHM-123 to SR-CHM-129): an unmodified workbook is written as its original
/// bytes; an edited one is written from its source package with only the changed parts rewritten.
/// </content>
/// <remarks>
/// <para>
/// <b>Unmodified.</b> A workbook that was read and not edited (<see cref="WorkbookChangeTracker"/>) is written as the bytes it was read from, the
/// compound file of an OLE embedding included, so that the embedded part keeps its blob identity (FR-CHM-281).
/// </para>
/// <para>
/// <b>Edited.</b> The source package is opened again in the operation of the save, without normalizing Strict relationship types, and the parts
/// that changed are replaced in it: the edited worksheets (<see cref="WorksheetWriter"/>), the workbook part when sheets were added or renamed,
/// names changed or the date system changed, the shared strings (<see cref="SharedStringsWriter"/>), the styles (<see cref="StylesEditor"/>), the
/// resized and added tables (<see cref="TableWriter"/>) and the sheet metadata (<see cref="MetadataWriter"/>). <c>/xl/calcChain.xml</c> is dropped
/// with its relationship and its content-type override. Every other part is copied with its compressed bytes, and the parts keep their order and
/// their relationship IDs; new parts come last, with the next free part number and relationship ID. A rewritten part of a Strict workbook is
/// written in Strict form, and new relationships use the Strict types (SR-CHM-120). An edited OLE embedding is written as the OOXML package
/// without the compound file around it.
/// </para>
/// </remarks>
internal static partial class WorkbookPackageWriter
{
    private const string CalcChainType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "calcChain";
    private const string SheetMetadataType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "sheetMetadata";
    private const string SheetMetadataContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheetMetadata+xml";
    private const string MetadataPartName = "/xl/metadata.xml";

    /// <summary>Tells whether a workbook must be written from its model: it was made in memory, or it was read and then edited (FR-CHM-281).</summary>
    /// <param name="workbook">The workbook.</param>
    /// <returns><see langword="false"/> for a workbook that was read and not edited, which is written as its original bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> is <see langword="null"/>.</exception>
    internal static bool IsModified(ChartWorkbook workbook)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        return workbook.Source is not { Changes: { } changes } || changes.IsModified(workbook);
    }

    /// <summary>
    /// Writes a workbook to a stream: a new workbook as the package of <see cref="WriteNew(ChartWorkbook, Stream, OperationScope, PackageWriteOptions?)"/>,
    /// an unmodified loaded workbook as its original bytes, and an edited one from its source package with the changed parts rewritten.
    /// </summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="output">The writable stream that receives the workbook from its current position; it is neither sought nor closed.</param>
    /// <param name="scope">The operation of the save. A loaded workbook needs the operation that read it to be still open.</param>
    /// <param name="options">The options of the package, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/>, <paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The scope, or the operation that read the workbook, has ended.</exception>
    /// <exception cref="XmlException">A part that must be rewritten is not well-formed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Write(ChartWorkbook workbook, Stream output, OperationScope scope, PackageWriteOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        if (workbook.Source is not { } source)
        {
            WriteNew(workbook, output, scope, options);
            return;
        }

        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        ObjectDisposedException.ThrowIf(source.Scope.IsClosed, source.Scope);
        if (!IsModified(workbook))
        {
            CopyAll(source.OriginalStream, output, scope);
            return;
        }

        new EditSession(workbook, source, scope).Write(output, options ?? new PackageWriteOptions());
    }

    /// <summary>Writes a workbook to memory, as <see cref="Write(ChartWorkbook, Stream, OperationScope, PackageWriteOptions?)"/> does.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="options">The options of the package, or <see langword="null"/> for the defaults.</param>
    /// <returns>The bytes of the workbook.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The scope, or the operation that read the workbook, has ended.</exception>
    /// <exception cref="XmlException">A part that must be rewritten is not well-formed.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] Write(ChartWorkbook workbook, OperationScope scope, PackageWriteOptions? options = null)
    {
        using var stream = new MemoryStream();
        Write(workbook, stream, scope, options);
        return stream.ToArray();
    }

    // Copies a seekable stream from offset 0 and puts its position back.
    private static void CopyAll(Stream? source, Stream output, OperationScope scope)
    {
        if (source is null)
        {
            throw new InvalidOperationException("The workbook keeps no stream to copy.");
        }

        long position = source.Position;
        try
        {
            source.Position = 0;
            byte[] buffer = new byte[81920];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                output.Write(buffer, 0, read);
            }
        }
        finally
        {
            source.Position = position;
        }
    }

    private static XElement LoadPart(OpcPart part, OperationScope scope)
    {
        using Stream stream = part.OpenRead();
        using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, part.Name.Value));
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    /// <summary>One save of an edited workbook.</summary>
    private sealed class EditSession
    {
        private readonly ChartWorkbook _workbook;
        private readonly WorkbookPackageSource _source;
        private readonly WorkbookChangeTracker _changes;
        private readonly OperationScope _scope;
        private readonly bool _strict;
        private readonly SharedStringsWriter _strings;
        private readonly CellWriter _cells;
        private readonly Dictionary<Worksheet, List<string>> _newTableIds = [];
        private readonly HashSet<PartName> _rewrittenSheets = [];
        private readonly List<(Worksheet Sheet, string RelationshipId)> _addedSheets = [];
        private OpcPackage _package = null!;
        private OpcPart _workbookPart = null!;
        private StylesEditor? _styles;
        private OpcPart? _stylesPart;
        private MetadataWriter? _metadata;
        private OpcPart? _metadataPart;
        private int _largestTableId = -1;

        internal EditSession(ChartWorkbook workbook, WorkbookPackageSource source, OperationScope scope)
        {
            _workbook = workbook;
            _source = source;
            _changes = source.Changes!;
            _scope = scope;
            _strict = source.IsStrict;
            _strings = new SharedStringsWriter(source.SharedStrings);
            _cells = new CellWriter(_strings, StyleOf, () => Metadata().GetDynamicArrayBlock());
        }

        internal void Write(Stream output, PackageWriteOptions options)
        {
            Stream packageStream = _source.PackageStream ?? throw new InvalidOperationException("The workbook keeps no package stream.");

            // The package is read again from a copy, in the operation of the save; the copy keeps the stream of the loaded workbook free for its
            // own lazy reads.
            using var copy = new MemoryStream();
            CopyAll(packageStream, copy, _scope);
            copy.Position = 0;
            using var package = OpcPackage.Open(copy, PackageReadOptions.Default, _scope);
            _package = package;
            _workbookPart = package.GetPart(_source.WorkbookPart!.Name) ?? throw new InvalidOperationException("The workbook part is missing.");

            DropCalculationChain();
            WriteTables();
            WriteWorksheets();
            WriteSharedStrings();
            WriteWorkbookPart();
            if (_metadata is { IsChanged: true })
            {
                _metadataPart ??= AddWorkbookPart(MetadataPartName, SheetMetadataType, SheetMetadataContentType);
                Store(_metadataPart, Build(writer => _metadata.Root.WriteTo(writer), _strict));
            }

            if (_styles is { IsChanged: true })
            {
                _stylesPart ??= AddWorkbookPart(NewWorkbookTemplate.StylesPartName, NewWorkbookTemplate.StylesType, NewWorkbookTemplate.StylesContentType);
                Store(_stylesPart, Build(writer => _styles.Root.WriteTo(writer), _strict));
            }

            package.Save(output, options, null, _scope);
        }

        private string Type(string transitional)
        {
            return _strict ? OoxmlNamespaces.ToStrictRelationshipType(transitional) : transitional;
        }

        private OpcPart? FindRelated(OpcPart part, string transitionalType)
        {
            foreach (Relationship relationship in part.Relationships.GetByType(Type(transitionalType)))
            {
                if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target && _package.GetPart(target) is { } related)
                {
                    return related;
                }
            }

            return null;
        }

        // A new part related from the workbook part, with the next free part name and relationship ID.
        private OpcPart AddWorkbookPart(string preferredName, string transitionalType, string contentType)
        {
            var name = PartName.Parse(preferredName);
            if (_package.GetPart(name) is not null)
            {
                string stem = preferredName[..^4];
                for (int number = 2; ; number++)
                {
                    name = PartName.Parse(stem + number.ToString(CultureInfo.InvariantCulture) + ".xml");
                    if (_package.GetPart(name) is null)
                    {
                        break;
                    }
                }
            }

            _ = _workbookPart.Relationships.AddInternal(Type(transitionalType), name, _workbookPart.Relationships.NextId());
            return _package.AddPart(name, contentType);
        }

        // The first name /stem1.xml, /stem2.xml, ... that no part has.
        private PartName FreePartName(Func<int, string> nameOf)
        {
            for (int number = 1; ; number++)
            {
                var name = PartName.Parse(nameOf(number));
                if (_package.GetPart(name) is null)
                {
                    return name;
                }
            }
        }

        // SR-CHM-129: the calculation chain goes with its relationship and its override, so that Excel rebuilds it.
        private void DropCalculationChain()
        {
            foreach (Relationship relationship in _workbookPart.Relationships.GetByType(Type(CalcChainType)).ToList())
            {
                if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target && _package.GetPart(target) is not null)
                {
                    _package.DeletePart(target);
                }

                _ = _workbookPart.Relationships.Remove(relationship.Id);
            }
        }

        private StylesEditor Styles()
        {
            if (_styles is null)
            {
                _stylesPart = FindRelated(_workbookPart, NewWorkbookTemplate.StylesType);
                XElement root;
                if (_stylesPart is null)
                {
                    using var stream = new MemoryStream();
                    new StylesWriter().Write(stream);
                    stream.Position = 0;
                    using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, _scope, NewWorkbookTemplate.StylesPartName);
                    root = XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
                }
                else
                {
                    root = LoadPart(_stylesPart, _scope);
                }

                _styles = new StylesEditor(root, _source.Styles);
            }

            return _styles;
        }

        private MetadataWriter Metadata()
        {
            if (_metadata is null)
            {
                _metadataPart = FindRelated(_workbookPart, SheetMetadataType);
                _metadata = new MetadataWriter(_metadataPart is null ? null : LoadPart(_metadataPart, _scope));
            }

            return _metadata;
        }

        // The style of a cell from the model (SR-CHM-126): its previous entry when the format did not change, else the entry of the styles editor.
        private int StyleOf(in CellRecord record, int baseStyle)
        {
            string? code = record.NumberFormat is null || string.Equals(record.NumberFormat, "General", StringComparison.OrdinalIgnoreCase) ? null : record.NumberFormat;
            if (_styles is null)
            {
                WorkbookStyles styles = _source.Styles;
                ResolvedNumberFormat previous = styles.IsPresent ? styles.Resolve(baseStyle) : default;
                if (string.Equals(previous.Code, code, StringComparison.Ordinal)
                    || (code is not null && record.BuiltInNumberFormatId is { } id && id == previous.BuiltInId))
                {
                    return baseStyle;
                }
            }

            return Styles().StyleFor(baseStyle, code, record.BuiltInNumberFormatId);
        }

        // FR-CHM-283, SR-CHM-127: resized tables are rewritten and reported; tables that a data edit added get new parts.
        private void WriteTables()
        {
            IReadOnlyList<Worksheet> sheets = _workbook.Worksheets;
            for (int i = 0; i < sheets.Count; i++)
            {
                Worksheet sheet = sheets[i];
                if (_changes.IsAdded(sheet) || sheet.IsPending || !_changes.AreTablesChanged(sheet)
                    || _source.FindWorksheet(i) is not { Part: { } partName } || _package.GetPart(partName) is not { } sheetPart)
                {
                    continue;
                }

                var silent = new DiagnosticsReporter(DiagnosticsSinks.Null);
                var matched = new HashSet<SpreadsheetTable>();
                foreach (Relationship relationship in sheetPart.Relationships.GetByType(Type(NewWorkbookTemplate.TableType)))
                {
                    if (relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } target || _package.GetPart(target) is not { } tablePart)
                    {
                        continue;
                    }

                    XElement root = LoadPart(tablePart, _scope);
                    SpreadsheetTable? original;
                    using (XmlReader reader = root.CreateReader())
                    {
                        _ = reader.MoveToContent();
                        original = TableReader.Read(reader, silent, tablePart.Name.Value, sheet.Name);
                    }

                    SpreadsheetTable? current = original is null
                        ? null
                        : sheet.Tables.FirstOrDefault(table => string.Equals(table.Name, original.Name, StringComparison.OrdinalIgnoreCase));
                    if (current is null || original is null)
                    {
                        continue;
                    }

                    _ = matched.Add(current);
                    if (TableWriter.Differs(original, current))
                    {
                        TableWriter.Rewrite(root, current);
                        Store(tablePart, Build(writer => root.WriteTo(writer), _strict));
                        TableWriter.ReportResize(_scope.Diagnostics, tablePart.Name.Value, current, original.Range);
                    }
                }

                List<string> added = [];
                foreach (SpreadsheetTable table in sheet.Tables)
                {
                    if (!matched.Contains(table))
                    {
                        added.Add(AddTablePart(sheetPart, table));
                    }
                }

                if (added.Count > 0)
                {
                    _newTableIds[sheet] = added;
                }
            }
        }

        // A table that a data edit added: the next free table part, the largest table ID of the workbook plus one (SR-CHM-127).
        private string AddTablePart(OpcPart sheetPart, SpreadsheetTable table)
        {
            if (_largestTableId < 0)
            {
                _largestTableId = 0;
                foreach (OpcPart part in _package.Parts.ToList())
                {
                    if (string.Equals(part.ContentType, NewWorkbookTemplate.TableContentType, StringComparison.OrdinalIgnoreCase))
                    {
                        using Stream stream = part.OpenRead();
                        using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, _scope, part.Name.Value);
                        if (reader.MoveToContent() == XmlNodeType.Element
                            && int.TryParse(reader.GetAttribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                        {
                            _largestTableId = Math.Max(_largestTableId, id);
                        }
                    }
                }
            }

            int tableId = ++_largestTableId;
            PartName name = FreePartName(NewWorkbookTemplate.TablePartName);
            string relationshipId = sheetPart.Relationships.NextId();
            _ = sheetPart.Relationships.AddInternal(Type(NewWorkbookTemplate.TableType), name, relationshipId);
            OpcPart tablePart = _package.AddPart(name, NewWorkbookTemplate.TableContentType);
            Store(tablePart, Build(writer => TableWriter.WriteNew(writer, table, tableId), _strict));
            return relationshipId;
        }

        // The worksheets in workbook order, so that new shared strings are numbered in order of first use (SR-CHM-125).
        private void WriteWorksheets()
        {
            IReadOnlyList<Worksheet> sheets = _workbook.Worksheets;
            for (int i = 0; i < sheets.Count; i++)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
                Worksheet sheet = sheets[i];
                if (_changes.IsAdded(sheet))
                {
                    AddWorksheet(sheet);
                    continue;
                }

                bool hasNewTables = _newTableIds.TryGetValue(sheet, out List<string>? tableIds);
                if (sheet.IsPending || !(_changes.AreCellsChanged(sheet) || hasNewTables)
                    || _source.FindWorksheet(i) is not { Part: { } partName } || _package.GetPart(partName) is not { } part)
                {
                    continue;
                }

                var edit = new SheetEdit(sheet, _changes, _cells, _strict, part.Name.Value, tableIds ?? [], _scope);
                byte[] content = Build(writer => WorksheetWriter.Rewrite(part.OpenRead, writer, edit), _strict);
                Store(part, content);
                _ = _rewrittenSheets.Add(part.Name);
            }
        }

        private void AddWorksheet(Worksheet sheet)
        {
            PartName name = FreePartName(NewWorkbookTemplate.WorksheetPartName);
            OpcPart part = _package.AddPart(name, NewWorkbookTemplate.WorksheetContentType);
            int tableCount = sheet.Tables.Count;
            for (int k = 0; k < tableCount; k++)
            {
                _ = AddTablePartWithId(part, sheet.Tables[k], RelationshipId(k + 1));
            }

            Store(part, Build(writer => WorksheetWriter.WriteNew(writer, sheet, tableCount, _cells, _scope), _strict));
            string relationshipId = _workbookPart.Relationships.NextId();
            _ = _workbookPart.Relationships.AddInternal(Type(NewWorkbookTemplate.WorksheetType), name, relationshipId);
            _addedSheets.Add((sheet, relationshipId));
            _ = _rewrittenSheets.Add(name);
        }

        private string AddTablePartWithId(OpcPart sheetPart, SpreadsheetTable table, string relationshipId)
        {
            string id = AddTablePart(sheetPart, table);
            if (!string.Equals(id, relationshipId, StringComparison.Ordinal))
            {
                // The relationships of a new part start at rId1, so the next free ID is the one the worksheet writer names.
                throw new InvalidOperationException("The relationship IDs of a new worksheet are not in order.");
            }

            return id;
        }

        // SR-CHM-125: the part is written again when there are new strings or the count of string cells changed.
        private void WriteSharedStrings()
        {
            if (_rewrittenSheets.Count == 0)
            {
                return;
            }

            foreach (WorkbookSheetEntry entry in _source.Sheets)
            {
                if (entry.Part is not { } name || _rewrittenSheets.Contains(name) || entry.Kind is not (WorkbookSheetKind.Worksheet or WorkbookSheetKind.MacroSheet)
                    || _package.GetPart(name) is not { } part)
                {
                    continue;
                }

                using Stream stream = part.OpenRead();
                using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, _scope, name.Value));
                _strings.CountReferences(WorksheetWriter.CountSharedStringCells(reader));
            }

            OpcPart? part2 = FindRelated(_workbookPart, NewWorkbookTemplate.SharedStringsType);
            if (part2 is { } existing)
            {
                int? count;
                using (Stream stream = existing.OpenRead())
                {
                    count = SharedStringsWriter.ReadCount(stream, _scope, existing.Name.Value);
                }

                if (_strings.NewCount == 0 && count == _strings.References)
                {
                    return;
                }

                byte[] content = Build(
                    writer =>
                    {
                        using Stream original = existing.OpenRead();
                        _strings.Rewrite(original, writer, _scope, existing.Name.Value);
                    },
                    _strict);
                Store(existing, content);
                return;
            }

            if (_strings.References > 0)
            {
                OpcPart created = AddWorkbookPart(NewWorkbookTemplate.SharedStringsPartName, NewWorkbookTemplate.SharedStringsType, NewWorkbookTemplate.SharedStringsContentType);
                Store(created, Build(_strings.Write, _strict));
            }
        }

        // The workbook part (SR-CHM-122, FR-CHM-280): rewritten only when sheets were added or renamed, names changed or the date system changed.
        private void WriteWorkbookPart()
        {
            if (!_changes.IsWorkbookPartChanged(_workbook))
            {
                return;
            }

            XElement root = LoadPart(_workbookPart, _scope);
            if (_workbook.DateSystem != _changes.OriginalDateSystem)
            {
                SetDateSystem(root);
            }

            UpdateSheets(root);
            if (_changes.NamesChanged)
            {
                UpdateDefinedNames(root);
            }

            Store(_workbookPart, Build(writer => root.WriteTo(writer), _strict));
        }

        private static XName Main(string localName)
        {
            return XName.Get(localName, SpreadsheetXml.Main);
        }

        // Inserts a child of x:workbook before the first child that follows it in schema order (ECMA-376-1:2016 §18.2.27, CT_Workbook).
        private static void InsertInOrder(XElement root, XElement child)
        {
            string[] order =
            [
                "fileVersion", "fileSharing", "workbookPr", "workbookProtection", "bookViews", "sheets", "functionGroups", "externalReferences",
                "definedNames", "calcPr", "oleSize", "customWorkbookViews", "pivotCaches", "smartTagPr", "smartTagTypes", "webPublishing",
                "fileRecoveryPr", "webPublishObjects", "extLst",
            ];
            int rank = Array.IndexOf(order, child.Name.LocalName);
            foreach (XElement existing in root.Elements())
            {
                if (existing.Name.Namespace == SpreadsheetXml.Main && Array.IndexOf(order, existing.Name.LocalName) > rank)
                {
                    existing.AddBeforeSelf(child);
                    return;
                }
            }

            root.Add(child);
        }

        private void SetDateSystem(XElement root)
        {
            XElement? properties = root.Element(Main("workbookPr"));
            if (_workbook.DateSystem == DateSystem.Excel1904)
            {
                if (properties is null)
                {
                    properties = new XElement(Main("workbookPr"));
                    InsertInOrder(root, properties);
                }

                properties.SetAttributeValue("date1904", "1");
            }
            else
            {
                properties?.SetAttributeValue("date1904", null);
            }
        }

        // Renamed worksheets get their names; added ones are appended with the largest sheetId plus one.
        private void UpdateSheets(XElement root)
        {
            XElement? sheetsElement = root.Element(Main("sheets"));
            if (sheetsElement is null)
            {
                sheetsElement = new XElement(Main("sheets"));
                InsertInOrder(root, sheetsElement);
            }

            var relationshipId = XName.Get("id", OoxmlNamespaces.RelationshipsTransitional);
            List<XElement> elements = [.. sheetsElement.Elements(Main("sheet"))];
            int largestId = 0;
            foreach (XElement element in elements)
            {
                if (int.TryParse((string?)element.Attribute("sheetId"), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
                {
                    largestId = Math.Max(largestId, id);
                }
            }

            for (int k = 0; k < _source.Sheets.Count; k++)
            {
                WorkbookSheetEntry entry = _source.Sheets[k];
                if (entry.WorksheetIndex < 0)
                {
                    continue;
                }

                XElement? element = entry.RelationshipId is { } id
                    ? elements.FirstOrDefault(candidate => (string?)candidate.Attribute(relationshipId) == id)
                    : (k < elements.Count ? elements[k] : null);
                string name = _workbook.Worksheets[entry.WorksheetIndex].Name;
                if (element is not null && !string.Equals((string?)element.Attribute("name"), name, StringComparison.Ordinal))
                {
                    element.SetAttributeValue("name", name);
                }
            }

            XElement? last = elements.LastOrDefault();
            foreach ((Worksheet sheet, string id) in _addedSheets)
            {
                var element = new XElement(
                    Main("sheet"),
                    new XAttribute("name", sheet.Name),
                    new XAttribute("sheetId", (++largestId).ToString(CultureInfo.InvariantCulture)),
                    new XAttribute(relationshipId, id));
                if (last is null)
                {
                    sheetsElement.Add(element);
                }
                else
                {
                    last.AddAfterSelf(element);
                }

                last = element;
            }
        }

        // The position in x:sheets of a worksheet, which localSheetId counts.
        private int? SheetPosition(int worksheetIndex)
        {
            for (int k = 0; k < _source.Sheets.Count; k++)
            {
                if (_source.Sheets[k].WorksheetIndex == worksheetIndex)
                {
                    return k;
                }
            }

            for (int k = 0; k < _addedSheets.Count; k++)
            {
                if (_addedSheets[k].Sheet.Index == worksheetIndex)
                {
                    return _source.Sheets.Count + k;
                }
            }

            return null;
        }

        // Names keep their elements and attributes; names that were removed go, and names that were added are appended (FR-CHM-280).
        private void UpdateDefinedNames(XElement root)
        {
            var model = new List<(DefinedName Name, string? Scope)>();
            foreach (DefinedName name in _workbook.DefinedNames)
            {
                string? position = name.LocalSheetIndex is { } index && SheetPosition(index) is { } found ? found.ToString(CultureInfo.InvariantCulture) : null;
                model.Add((name, position));
            }

            bool[] used = new bool[model.Count];
            XElement? list = root.Element(Main("definedNames"));
            if (list is not null)
            {
                foreach (XElement element in list.Elements(Main("definedName")).ToList())
                {
                    string? name = (string?)element.Attribute("name");
                    string? scope = (string?)element.Attribute("localSheetId");
                    int match = -1;
                    for (int i = 0; i < model.Count; i++)
                    {
                        if (!used[i] && string.Equals(model[i].Name.Name, name, StringComparison.OrdinalIgnoreCase) && model[i].Scope == scope)
                        {
                            match = i;
                            break;
                        }
                    }

                    if (match >= 0)
                    {
                        used[match] = true;
                        DefinedName kept = model[match].Name;
                        if (!string.Equals(element.Value, kept.Formula, StringComparison.Ordinal))
                        {
                            element.Value = kept.Formula;
                        }

                        bool hidden = (string?)element.Attribute("hidden") is "1" or "true";
                        if (hidden != kept.Hidden)
                        {
                            element.SetAttributeValue("hidden", kept.Hidden ? "1" : null);
                        }
                    }
                    else if (IsReadable(scope))
                    {
                        // The model had the name and it was removed; a name that the reader left out is kept as it is.
                        element.Remove();
                    }
                }
            }

            for (int i = 0; i < model.Count; i++)
            {
                if (used[i])
                {
                    continue;
                }

                if (list is null)
                {
                    list = new XElement(Main("definedNames"));
                    InsertInOrder(root, list);
                }

                DefinedName name = model[i].Name;
                var element = new XElement(Main("definedName"), new XAttribute("name", name.Name));
                if (model[i].Scope is { } scope)
                {
                    element.Add(new XAttribute("localSheetId", scope));
                }

                if (name.Hidden)
                {
                    element.Add(new XAttribute("hidden", "1"));
                }

                element.Add(new XText(name.Formula));
                list.Add(element);
            }

            if (list is not null && !list.Elements().Any())
            {
                list.Remove();
            }
        }

        // A name the reader put in the model: one without localSheetId, or one scoped to a worksheet.
        private bool IsReadable(string? scope)
        {
            if (scope is null)
            {
                return true;
            }

            return int.TryParse(scope, NumberStyles.None, CultureInfo.InvariantCulture, out int position)
                && position < _source.Sheets.Count && _source.Sheets[position].WorksheetIndex >= 0;
        }
    }
}
