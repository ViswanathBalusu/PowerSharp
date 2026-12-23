// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// The published Strict schema decides which attributes are percent strings and how many decimals they take; the table of <see cref="ConformanceValues"/> must say the same
/// (spec 21 FR-PPTX-183).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("FR-PPTX-183")]
public sealed class StrictPercentageSchemaTests
{
    private const string Transitional = "http://schemas.openxmlformats.org/";
    private const string Strict = "http://purl.oclc.org/ooxml/";

    private static readonly string[] s_vocabularies = ["drawingml/main", "presentationml/main", "drawingml/chart", "drawingml/diagram"];

    [TestMethod]
    public void EveryPercentageOfTheSchema_IsWrittenInItsForm()
    {
        XmlSchemaSet schemas = SchemaAssert.RequireSchemas().For(ConformanceClass.Strict).Set;
        int count = 0;
        List<string> wrong = [];
        foreach ((XmlQualifiedName element, string attribute, XmlSchemaDatatype type) in Attributes(schemas))
        {
            string vocabulary = element.Namespace.Replace(Strict, "", StringComparison.Ordinal);
            if (!s_vocabularies.Contains(vocabulary) || Accepts(type, "50000") || !Accepts(type, "50%"))
            {
                continue;
            }

            count++;
            string source = Transitional + vocabulary.Replace("/", "/2006/", StringComparison.Ordinal);
            int[] samples = vocabulary == "drawingml/chart" ? [50, 77] : [33_333, 50_001, 87_549, 99_999];
            foreach (int sample in samples)
            {
                string written = ConformanceValues.Translate(source, element.Name, attribute, sample.ToString(CultureInfo.InvariantCulture), OoxmlConformance.Strict);
                if (!Accepts(type, written))
                {
                    wrong.Add($"{vocabulary} {element.Name}@{attribute}: {sample} is written as {written}");
                }
            }
        }

        Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
        Assert.IsGreaterThan(80, count);
    }

    private static bool Accepts(XmlSchemaDatatype type, string value)
    {
        try
        {
            _ = type.ParseValue(value, null, null);
            return true;
        }
        catch (XmlSchemaException)
        {
            return false;
        }
    }

    private static HashSet<(XmlQualifiedName Element, string Attribute, XmlSchemaDatatype Type)> Attributes(XmlSchemaSet schemas)
    {
        HashSet<(XmlQualifiedName, string, XmlSchemaDatatype)> result = [];
        foreach (XmlSchemaElement element in schemas.GlobalTypes.Values.OfType<XmlSchemaComplexType>().SelectMany(static type => Elements(type.ContentTypeParticle)).Concat(schemas.GlobalElements.Values.OfType<XmlSchemaElement>()))
        {
            if (element.ElementSchemaType is XmlSchemaComplexType complex)
            {
                foreach (XmlSchemaAttribute attribute in complex.AttributeUses.Values)
                {
                    if (attribute.AttributeSchemaType?.Datatype is { } type)
                    {
                        _ = result.Add((element.QualifiedName, attribute.QualifiedName.Name, type));
                    }
                }
            }
        }

        return result;
    }

    private static IEnumerable<XmlSchemaElement> Elements(XmlSchemaParticle particle)
    {
        return particle switch
        {
            XmlSchemaElement element => [element],
            XmlSchemaGroupBase group => group.Items.OfType<XmlSchemaParticle>().SelectMany(Elements),
            _ => [],
        };
    }
}
