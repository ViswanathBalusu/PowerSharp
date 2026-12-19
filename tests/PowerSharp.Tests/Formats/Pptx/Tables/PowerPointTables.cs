// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Slide parts that PowerPoint 16.0 wrote for decks made for these tests: a table with a 2 by 2 merge, a horizontal merge, a cell fill, a thick border and an anchor, and a table with a
/// background whose first cell was split into four. Line breaks between elements were added here and are taken out again.
/// </summary>
internal static class PowerPointTables
{
    public static string Merged { get; } = Join(
        """
        <p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
         xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
         xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
        <p:cSld>
        <p:spTree>
        <p:nvGrpSpPr>
        <p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
        <p:grpSpPr><a:xfrm><a:off x="0" y="0"/>
        <a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
        <p:graphicFrame>
        <p:nvGraphicFramePr>
        <p:cNvPr id="2" name="Table 1">
        <a:extLst>
        <a:ext uri="{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}">
        <a16:creationId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" id="{4B8B6A4E-8575-53AC-7F37-43653AFE37BC}"/></a:ext></a:extLst></p:cNvPr>
        <p:cNvGraphicFramePr><a:graphicFrameLocks noGrp="1"/></p:cNvGraphicFramePr>
        <p:nvPr>
        <p:extLst>
        <p:ext uri="{D42A27DB-BD31-4B8C-83A1-F6EECF244321}">
        <p14:modId xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" val="643157071"/></p:ext></p:extLst></p:nvPr></p:nvGraphicFramePr>
        <p:xfrm><a:off x="635000" y="762000"/>
        <a:ext cx="6096000" cy="1524000"/></p:xfrm>
        <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table">
        <a:tbl>
        <a:tblPr firstRow="1" lastRow="1" bandRow="1"><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId>
        </a:tblPr>
        <a:tblGrid>
        <a:gridCol w="1905000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="3204125010"/></a:ext></a:extLst></a:gridCol>
        <a:gridCol w="1524000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="952005776"/></a:ext></a:extLst></a:gridCol>
        <a:gridCol w="1524000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="3084948655"/></a:ext></a:extLst></a:gridCol>
        <a:gridCol w="1524000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="2239653331"/></a:ext></a:extLst></a:gridCol>
        </a:tblGrid>
        <a:tr h="508000">
        <a:tc rowSpan="2" gridSpan="2">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R1 C1</a:t></a:r></a:p>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R1 C2</a:t></a:r></a:p>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R2 C1</a:t></a:r></a:p>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R2 C2</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc rowSpan="2" hMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R1 C3</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R1 C4</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="3452364532"/></a:ext></a:extLst>
        </a:tr>
        <a:tr h="508000">
        <a:tc gridSpan="2" vMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc hMerge="1" vMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R2 C3</a:t></a:r></a:p></a:txBody>
        <a:tcPr><a:solidFill><a:srgbClr val="FF0000"/></a:solidFill></a:tcPr></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R2 C4</a:t></a:r></a:p></a:txBody>
        <a:tcPr anchor="ctr"><a:lnB w="38100" cmpd="sng"><a:solidFill><a:schemeClr val="lt1"/></a:solidFill></a:lnB></a:tcPr></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="3136232781"/></a:ext></a:extLst>
        </a:tr>
        <a:tr h="508000">
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R3 C1</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R3 C2</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc gridSpan="2">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R3 C3</a:t></a:r></a:p>
        <a:p><a:r><a:rPr lang="en-US"/><a:t>R3 C4</a:t></a:r></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc hMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="2936861051"/></a:ext></a:extLst>
        </a:tr>
        </a:tbl></a:graphicData></a:graphic></p:graphicFrame></p:spTree>
        <p:extLst>
        <p:ext uri="{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}">
        <p14:creationId xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" val="2927365609"/></p:ext></p:extLst></p:cSld>
        <p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>
        """);

    public static string Split { get; } = Join(
        """
        <p:sld xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main"
         xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"
         xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
        <p:cSld>
        <p:spTree>
        <p:nvGrpSpPr>
        <p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>
        <p:grpSpPr><a:xfrm><a:off x="0" y="0"/>
        <a:ext cx="0" cy="0"/><a:chOff x="0" y="0"/><a:chExt cx="0" cy="0"/></a:xfrm></p:grpSpPr>
        <p:graphicFrame>
        <p:nvGraphicFramePr>
        <p:cNvPr id="2" name="Table 1">
        <a:extLst>
        <a:ext uri="{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}">
        <a16:creationId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" id="{54141937-A00E-B74F-D6FF-DF24D92F17CE}"/></a:ext></a:extLst></p:cNvPr>
        <p:cNvGraphicFramePr><a:graphicFrameLocks noGrp="1"/></p:cNvGraphicFramePr>
        <p:nvPr>
        <p:extLst>
        <p:ext uri="{D42A27DB-BD31-4B8C-83A1-F6EECF244321}">
        <p14:modId xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" val="3943657685"/></p:ext></p:extLst></p:nvPr></p:nvGraphicFramePr>
        <p:xfrm><a:off x="127000" y="127000"/>
        <a:ext cx="2540000" cy="1239520"/></p:xfrm>
        <a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/table">
        <a:tbl>
        <a:tblPr firstRow="1" bandRow="1"><a:solidFill><a:srgbClr val="00FF00"/></a:solidFill><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId>
        </a:tblPr>
        <a:tblGrid>
        <a:gridCol w="635000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="1722538320"/></a:ext></a:extLst></a:gridCol>
        <a:gridCol w="635000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="1080963924"/></a:ext></a:extLst></a:gridCol>
        <a:gridCol w="1270000">
        <a:extLst>
        <a:ext uri="{9D8B030D-6E8A-4147-A177-3AD203B41FA5}">
        <a16:colId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="1021185320"/></a:ext></a:extLst></a:gridCol>
        </a:tblGrid>
        <a:tr h="254000">
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc rowSpan="2">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="1482937597"/></a:ext></a:extLst>
        </a:tr>
        <a:tr h="254000">
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc vMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="2096030236"/></a:ext></a:extLst>
        </a:tr>
        <a:tr h="508000">
        <a:tc gridSpan="2">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc hMerge="1">
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:tc>
        <a:txBody><a:bodyPr/><a:lstStyle/>
        <a:p><a:endParaRPr lang="en-US"/></a:p></a:txBody>
        <a:tcPr/></a:tc>
        <a:extLst>
        <a:ext uri="{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}">
        <a16:rowId xmlns:a16="http://schemas.microsoft.com/office/drawing/2014/main" val="1131606966"/></a:ext></a:extLst>
        </a:tr>
        </a:tbl></a:graphicData></a:graphic></p:graphicFrame></p:spTree>
        <p:extLst>
        <p:ext uri="{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}">
        <p14:creationId xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" val="1967009908"/></p:ext></p:extLst></p:cSld>
        <p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>
        """);

    private static string Join(string lines)
    {
        return lines.ReplaceLineEndings(string.Empty);
    }
}
