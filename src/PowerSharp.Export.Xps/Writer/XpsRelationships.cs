// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// The relationships of an XPS package (spec 28 FR-XPS-011, FR-XPS-012, FR-XPS-016, FR-XPS-070, SR-XPS-002): which part relates to which,
/// with which relationship type, and with which identifier.
/// </summary>
/// <remarks>
/// <para>
/// <b>Identifiers.</b> Every relationships part numbers its relationships <c>R1</c>, <c>R2</c>, … in the order the builder lists them, so the
/// same input gives the same bytes. The orders are fixed per source: the package root lists the fixed representation, then the core
/// properties, then the thumbnail; the FixedDocument lists the document structure, then the restricted fonts; a FixedPage lists its
/// resources.
/// </para>
/// <para>
/// <b>Types.</b> The four XPS types are <c>&lt;base&gt;/fixedrepresentation</c>, <c>&lt;base&gt;/required-resource</c>,
/// <c>&lt;base&gt;/restricted-font</c> and <c>&lt;base&gt;/documentstructure</c>, where the base follows the variant (<see cref="TypeBase"/>); the
/// core properties and the thumbnail use the OPC types of ECMA-376-2, which do not depend on the variant.
/// </para>
/// <para>
/// <b>Targets.</b> Targets are written as absolute part names (<c>/Documents/1/Resources/Fonts/…</c>), the same text from every source, so
/// that a consumer needs no folder arithmetic. The builders accept the part names that <see cref="XpsPartNames"/> hands out and refuse a
/// name that is not in the folder its relationship type expects.
/// </para>
/// <para>
/// <b>Required resources.</b> A page lists each font, image and dictionary it uses once, and nothing else (FR-XPS-016): repeats in the input
/// are one relationship (part names are equal ignoring ASCII case), and the order is the part-name order, so that the list does not depend on
/// the order in which the page happened to use its resources. A page that uses no resource has no relationships and no relationships part
/// (<see cref="Write"/> returns <see langword="false"/>).
/// </para>
/// </remarks>
internal static class XpsRelationships
{
    /// <summary>The prefix of every identifier: <c>R</c>, followed by the number from 1.</summary>
    public const string IdPrefix = "R";

    // The base of the relationship types of MS XPS 1.0 and of OpenXPS (spec 28 section 6.1); the document structure namespace and the
    // markup namespace of each variant are the business of the variant table (T28.10.01).
    private const string MsXpsTypeBase = "http://schemas.microsoft.com/xps/2005/06";

    private const string OpenXpsTypeBase = "http://schemas.openxps.org/oxps/v1.0";

    /// <summary>The relationship type of the core properties part (ECMA-376-2 clause 10.1.2), the same in both variants.</summary>
    public const string CoreProperties = CorePropertiesCodec.RelationshipType;

    /// <summary>The relationship type of the thumbnail part (ECMA-376-2 clause 10.1.3), the same in both variants.</summary>
    public const string Thumbnail = PackageThumbnail.RelationshipType;

    /// <summary>Gets the base of the XPS relationship types of a variant.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>http://schemas.microsoft.com/xps/2005/06</c> or <c>http://schemas.openxps.org/oxps/v1.0</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant.</exception>
    public static string TypeBase(XpsVariant variant)
    {
        return variant switch
        {
            XpsVariant.MsXps => MsXpsTypeBase,
            XpsVariant.OpenXps => OpenXpsTypeBase,
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };
    }

    /// <summary>Gets the type of the relationship from the package to the FixedDocumentSequence.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>&lt;base&gt;/fixedrepresentation</c>.</returns>
    public static string FixedRepresentation(XpsVariant variant)
    {
        return TypeBase(variant) + "/fixedrepresentation";
    }

    /// <summary>Gets the type of the relationship from a FixedPage to a font, image or resource dictionary.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>&lt;base&gt;/required-resource</c>.</returns>
    public static string RequiredResource(XpsVariant variant)
    {
        return TypeBase(variant) + "/required-resource";
    }

    /// <summary>Gets the type of the relationship from the FixedDocument to a restricted (preview-and-print) font.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>&lt;base&gt;/restricted-font</c>.</returns>
    public static string RestrictedFont(XpsVariant variant)
    {
        return TypeBase(variant) + "/restricted-font";
    }

    /// <summary>Gets the type of the relationship from the FixedDocument to the document structure part.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns><c>&lt;base&gt;/documentstructure</c>.</returns>
    public static string DocumentStructure(XpsVariant variant)
    {
        return TypeBase(variant) + "/documentstructure";
    }

    /// <summary>
    /// Builds the relationships of the package itself (the part <see cref="XpsPartNames.PackageRelationships"/>): the fixed representation
    /// <c>R1</c>, the core properties and the thumbnail when present (FR-XPS-011).
    /// </summary>
    /// <param name="variant">The variant, which decides the type of the fixed representation.</param>
    /// <param name="coreProperties"><see langword="true"/> when the package has the core properties part.</param>
    /// <param name="thumbnail">The encoding of the thumbnail part, or <see langword="null"/> when the package has none.</param>
    /// <returns>The collection: <c>R1</c> to the sequence, then <c>R2</c> to the core properties when present, then the thumbnail with the next number.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> or <paramref name="thumbnail"/> is not a defined value.</exception>
    public static RelationshipCollection ForPackage(XpsVariant variant, bool coreProperties, XpsImageFormat? thumbnail)
    {
        var relationships = new RelationshipCollection();
        int number = 0;
        _ = relationships.Add(FixedRepresentation(variant), XpsPartNames.FixedDocumentSequence, TargetMode.Internal, Id(++number));
        if (coreProperties)
        {
            _ = relationships.Add(CoreProperties, XpsPartNames.CoreProperties, TargetMode.Internal, Id(++number));
        }

        if (thumbnail is { } format)
        {
            _ = relationships.Add(Thumbnail, XpsPartNames.Thumbnail(format), TargetMode.Internal, Id(++number));
        }

        return relationships;
    }

    /// <summary>
    /// Builds the relationships of the FixedDocument (the part <see cref="XpsPartNames.FixedDocument"/>): the document structure part when
    /// the package has one, then the restricted fonts (FR-XPS-070, SR-XPS-002).
    /// </summary>
    /// <param name="variant">The variant, which decides the types.</param>
    /// <param name="documentStructure"><see langword="true"/> when the package has the document structure part.</param>
    /// <param name="restrictedFonts">The names of the font parts with preview-and-print rights, in any order and with repeats.</param>
    /// <returns>The collection: the structure first when present, then one relationship per distinct font in part-name order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="restrictedFonts"/> is <see langword="null"/>, or a name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is not a part in the fonts folder.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant.</exception>
    public static RelationshipCollection ForDocument(XpsVariant variant, bool documentStructure, IEnumerable<string> restrictedFonts)
    {
        ArgumentNullException.ThrowIfNull(restrictedFonts);
        List<PartName> fonts = Distinct(restrictedFonts, XpsPartNames.FontsFolder, nameof(restrictedFonts));
        var relationships = new RelationshipCollection(PartName.Parse(XpsPartNames.FixedDocument));
        int number = 0;
        if (documentStructure)
        {
            _ = relationships.Add(DocumentStructure(variant), XpsPartNames.DocumentStructure, TargetMode.Internal, Id(++number));
        }

        string type = RestrictedFont(variant);
        foreach (PartName font in fonts)
        {
            _ = relationships.Add(type, font.Value, TargetMode.Internal, Id(++number));
        }

        return relationships;
    }

    /// <summary>
    /// Builds the relationships of a FixedPage: one required-resource relationship to each distinct font, image and resource dictionary
    /// that the page uses, and to nothing else (FR-XPS-016).
    /// </summary>
    /// <param name="variant">The variant, which decides the type.</param>
    /// <param name="pageNumber">The number of the page, from 1.</param>
    /// <param name="resources">The names of the parts the page refers to, in any order and with repeats: fonts, images and dictionaries from <see cref="XpsPartNames"/>.</param>
    /// <returns>The collection, in part-name order; empty when the page uses no resource.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> is <see langword="null"/>, or a name is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is not a part in the fonts, images or dictionaries folder.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/> is not a defined variant, or <paramref name="pageNumber"/> is below 1.</exception>
    public static RelationshipCollection ForPage(XpsVariant variant, int pageNumber, IEnumerable<string> resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var relationships = new RelationshipCollection(PartName.Parse(XpsPartNames.Page(pageNumber)));
        string type = RequiredResource(variant);
        int number = 0;
        foreach (PartName resource in Distinct(resources, null, nameof(resources)))
        {
            _ = relationships.Add(type, resource.Value, TargetMode.Internal, Id(++number));
        }

        return relationships;
    }

    /// <summary>Writes a relationships part, or nothing when the collection is empty (FR-PKG-161).</summary>
    /// <param name="relationships">The relationships to write, from one of the builders.</param>
    /// <param name="output">The stream that receives the part; the method does not close it.</param>
    /// <returns><see langword="true"/> when a part was written; <see langword="false"/> when there are no relationships and the part is not to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    public static bool Write(RelationshipCollection relationships, Stream output)
    {
        return RelationshipsWriter.Write(relationships, output);
    }

    private static string Id(int number)
    {
        return IdPrefix + number.ToString(CultureInfo.InvariantCulture);
    }

    // The distinct part names in part-name order. With a folder, every name must be in it; without one, in the fonts, images or dictionaries folder.
    private static List<PartName> Distinct(IEnumerable<string> names, string? folder, string parameter)
    {
        var parts = new List<PartName>();
        foreach (string name in names)
        {
            ArgumentNullException.ThrowIfNull(name, parameter);
            if (!IsInFolder(name, folder))
            {
                throw new ArgumentException("The part " + name + " is not in the folder that this relationship points to.", parameter);
            }

            if (!PartName.TryParse(name, out PartName part, out _))
            {
                throw new ArgumentException("The text " + name + " is not a part name.", parameter);
            }

            parts.Add(part);
        }

        // Names that differ only in case are one part; the one that sorts first ordinally is kept, so the choice does not depend on the input order.
        parts.Sort(static (left, right) =>
        {
            int order = left.CompareTo(right);
            return order != 0 ? order : string.CompareOrdinal(left.Value, right.Value);
        });
        var distinct = new List<PartName>(parts.Count);
        foreach (PartName part in parts)
        {
            if (distinct.Count == 0 || !distinct[^1].Equals(part))
            {
                distinct.Add(part);
            }
        }

        return distinct;
    }

    private static bool IsInFolder(string name, string? folder)
    {
        return folder is not null
            ? StartsWithFolder(name, folder)
            : StartsWithFolder(name, XpsPartNames.FontsFolder)
                || StartsWithFolder(name, XpsPartNames.ImagesFolder)
                || StartsWithFolder(name, XpsPartNames.DictionariesFolder);
    }

    // A name is in a folder when it is the folder, a slash and a file name (no deeper folders: the names come from XpsPartNames).
    private static bool StartsWithFolder(string name, string folder)
    {
        return name.Length > folder.Length + 1
            && name.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            && name[folder.Length] == '/'
            && name.IndexOf('/', folder.Length + 1) < 0;
    }
}
