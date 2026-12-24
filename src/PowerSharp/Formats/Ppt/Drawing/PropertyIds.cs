// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// The property identifiers of [MS-ODRAW] section 2.3 (<c>OfficeArtFOPTEOPID.opid</c>) that the reader of drawings uses. Every property that is not
/// <see cref="IsMapped"/> stays on its shape as preserved data (FR-PPT-154).
/// </summary>
internal static class PropertyIds
{
    /// <summary><c>left</c> (Transform).</summary>
    internal const ushort Left = 0x0000;

    /// <summary><c>top</c> (Transform).</summary>
    internal const ushort Top = 0x0001;

    /// <summary><c>right</c> (Transform).</summary>
    internal const ushort Right = 0x0002;

    /// <summary><c>bottom</c> (Transform).</summary>
    internal const ushort Bottom = 0x0003;

    /// <summary><c>rotation</c> (Transform).</summary>
    internal const ushort Rotation = 0x0004;

    /// <summary><c>Transform Boolean Properties</c> (Transform).</summary>
    internal const ushort TransformBooleans = 0x003F;

    /// <summary><c>Protection Boolean Properties</c> (Protection).</summary>
    internal const ushort ProtectionBooleans = 0x007F;

    /// <summary><c>lTxid</c> (Text).</summary>
    internal const ushort TextId = 0x0080;

    /// <summary><c>dxTextLeft</c> (Text).</summary>
    internal const ushort TextLeft = 0x0081;

    /// <summary><c>dyTextTop</c> (Text).</summary>
    internal const ushort TextTop = 0x0082;

    /// <summary><c>dxTextRight</c> (Text).</summary>
    internal const ushort TextRight = 0x0083;

    /// <summary><c>dyTextBottom</c> (Text).</summary>
    internal const ushort TextBottom = 0x0084;

    /// <summary><c>WrapText</c> (Text).</summary>
    internal const ushort WrapText = 0x0085;

    /// <summary><c>anchorText</c> (Text).</summary>
    internal const ushort AnchorText = 0x0087;

    /// <summary><c>txflTextFlow</c> (Text).</summary>
    internal const ushort TextFlow = 0x0088;

    /// <summary><c>cdirFont</c> (Text).</summary>
    internal const ushort FontDirection = 0x0089;

    /// <summary><c>hspNext</c> (Text).</summary>
    internal const ushort NextTextShape = 0x008A;

    /// <summary><c>txdir</c> (Text).</summary>
    internal const ushort TextDirection = 0x008B;

    /// <summary><c>Text Boolean Properties</c> (Text).</summary>
    internal const ushort TextBooleans = 0x00BF;

    /// <summary><c>gtextUNICODE</c> (Geometry Text).</summary>
    internal const ushort GeometryText = 0x00C0;

    /// <summary><c>gtextAlign</c> (Geometry Text).</summary>
    internal const ushort GeometryTextAlign = 0x00C2;

    /// <summary><c>gtextSize</c> (Geometry Text).</summary>
    internal const ushort GeometryTextSize = 0x00C3;

    /// <summary><c>gtextSpacing</c> (Geometry Text).</summary>
    internal const ushort GeometryTextSpacing = 0x00C4;

    /// <summary><c>gtextFont</c> (Geometry Text).</summary>
    internal const ushort GeometryTextFont = 0x00C5;

    /// <summary><c>gtextCSSFont</c> (Geometry Text).</summary>
    internal const ushort GeometryTextCssFont = 0x00C6;

    /// <summary><c>Geometry Text Boolean Properties</c> (Geometry Text).</summary>
    internal const ushort GeometryTextBooleans = 0x00FF;

    /// <summary><c>cropFromTop</c> (Blip).</summary>
    internal const ushort CropFromTop = 0x0100;

    /// <summary><c>cropFromBottom</c> (Blip).</summary>
    internal const ushort CropFromBottom = 0x0101;

    /// <summary><c>cropFromLeft</c> (Blip).</summary>
    internal const ushort CropFromLeft = 0x0102;

    /// <summary><c>cropFromRight</c> (Blip).</summary>
    internal const ushort CropFromRight = 0x0103;

    /// <summary><c>pib</c> (Blip).</summary>
    internal const ushort Picture = 0x0104;

    /// <summary><c>pibName</c> (Blip).</summary>
    internal const ushort PictureName = 0x0105;

    /// <summary><c>pibFlags</c> (Blip).</summary>
    internal const ushort PictureFlags = 0x0106;

    /// <summary><c>pictureTransparent</c> (Blip).</summary>
    internal const ushort PictureTransparent = 0x0107;

    /// <summary><c>pictureContrast</c> (Blip).</summary>
    internal const ushort PictureContrast = 0x0108;

    /// <summary><c>pictureBrightness</c> (Blip).</summary>
    internal const ushort PictureBrightness = 0x0109;

    /// <summary><c>pictureFillCrMod</c> (Blip).</summary>
    internal const ushort PictureFillModification = 0x010D;

    /// <summary><c>pictureLineCrMod</c> (Blip).</summary>
    internal const ushort PictureLineModification = 0x010E;

    /// <summary><c>Blip Boolean Properties</c> (Blip).</summary>
    internal const ushort BlipBooleans = 0x013F;

    /// <summary><c>geoLeft</c> (Geometry).</summary>
    internal const ushort GeometryLeft = 0x0140;

    /// <summary><c>geoTop</c> (Geometry).</summary>
    internal const ushort GeometryTop = 0x0141;

    /// <summary><c>geoRight</c> (Geometry).</summary>
    internal const ushort GeometryRight = 0x0142;

    /// <summary><c>geoBottom</c> (Geometry).</summary>
    internal const ushort GeometryBottom = 0x0143;

    /// <summary><c>shapePath</c> (Geometry).</summary>
    internal const ushort ShapePath = 0x0144;

    /// <summary><c>pVertices</c> (Geometry).</summary>
    internal const ushort Vertices = 0x0145;

    /// <summary><c>pSegmentInfo</c> (Geometry).</summary>
    internal const ushort SegmentInfo = 0x0146;

    /// <summary><c>adjustValue</c> (Geometry).</summary>
    internal const ushort AdjustValue = 0x0147;

    /// <summary><c>adjust8Value</c> (Geometry).</summary>
    internal const ushort Adjust8Value = 0x014E;

    /// <summary><c>pConnectionSites</c> (Geometry).</summary>
    internal const ushort ConnectionSites = 0x0151;

    /// <summary><c>pConnectionSitesDir</c> (Geometry).</summary>
    internal const ushort ConnectionSiteDirections = 0x0152;

    /// <summary><c>xLimo</c> (Geometry).</summary>
    internal const ushort LimitX = 0x0153;

    /// <summary><c>yLimo</c> (Geometry).</summary>
    internal const ushort LimitY = 0x0154;

    /// <summary><c>pAdjustHandles</c> (Geometry).</summary>
    internal const ushort AdjustHandles = 0x0155;

    /// <summary><c>pGuides</c> (Geometry).</summary>
    internal const ushort Guides = 0x0156;

    /// <summary><c>pInscribe</c> (Geometry).</summary>
    internal const ushort TextRectangles = 0x0157;

    /// <summary><c>cxk</c> (Geometry).</summary>
    internal const ushort ConnectionSiteKind = 0x0158;

    /// <summary><c>Geometry Boolean Properties</c> (Geometry).</summary>
    internal const ushort GeometryBooleans = 0x017F;

    /// <summary><c>fillType</c> (Fill Style).</summary>
    internal const ushort FillType = 0x0180;

    /// <summary><c>fillColor</c> (Fill Style).</summary>
    internal const ushort FillColor = 0x0181;

    /// <summary><c>fillOpacity</c> (Fill Style).</summary>
    internal const ushort FillOpacity = 0x0182;

    /// <summary><c>fillBackColor</c> (Fill Style).</summary>
    internal const ushort FillBackColor = 0x0183;

    /// <summary><c>fillBackOpacity</c> (Fill Style).</summary>
    internal const ushort FillBackOpacity = 0x0184;

    /// <summary><c>fillCrMod</c> (Fill Style).</summary>
    internal const ushort FillColorModification = 0x0185;

    /// <summary><c>fillBlip</c> (Fill Style).</summary>
    internal const ushort FillBlip = 0x0186;

    /// <summary><c>fillBlipName</c> (Fill Style).</summary>
    internal const ushort FillBlipName = 0x0187;

    /// <summary><c>fillBlipFlags</c> (Fill Style).</summary>
    internal const ushort FillBlipFlags = 0x0188;

    /// <summary><c>fillAngle</c> (Fill Style).</summary>
    internal const ushort FillAngle = 0x018B;

    /// <summary><c>fillFocus</c> (Fill Style).</summary>
    internal const ushort FillFocus = 0x018C;

    /// <summary><c>fillToLeft</c> (Fill Style).</summary>
    internal const ushort FillToLeft = 0x018D;

    /// <summary><c>fillToTop</c> (Fill Style).</summary>
    internal const ushort FillToTop = 0x018E;

    /// <summary><c>fillToRight</c> (Fill Style).</summary>
    internal const ushort FillToRight = 0x018F;

    /// <summary><c>fillToBottom</c> (Fill Style).</summary>
    internal const ushort FillToBottom = 0x0190;

    /// <summary><c>fillShadeColors</c> (Fill Style).</summary>
    internal const ushort FillShadeColors = 0x0197;

    /// <summary><c>Fill Style Boolean Properties</c> (Fill Style).</summary>
    internal const ushort FillBooleans = 0x01BF;

    /// <summary><c>lineColor</c> (Line Style).</summary>
    internal const ushort LineColor = 0x01C0;

    /// <summary><c>lineOpacity</c> (Line Style).</summary>
    internal const ushort LineOpacity = 0x01C1;

    /// <summary><c>lineBackColor</c> (Line Style).</summary>
    internal const ushort LineBackColor = 0x01C2;

    /// <summary><c>lineType</c> (Line Style).</summary>
    internal const ushort LineType = 0x01C4;

    /// <summary><c>lineFillBlip</c> (Line Style).</summary>
    internal const ushort LineFillBlip = 0x01C5;

    /// <summary><c>lineFillBlipName</c> (Line Style).</summary>
    internal const ushort LineFillBlipName = 0x01C6;

    /// <summary><c>lineFillBlipFlags</c> (Line Style).</summary>
    internal const ushort LineFillBlipFlags = 0x01C7;

    /// <summary><c>lineWidth</c> (Line Style).</summary>
    internal const ushort LineWidth = 0x01CB;

    /// <summary><c>lineMiterLimit</c> (Line Style).</summary>
    internal const ushort LineMiterLimit = 0x01CC;

    /// <summary><c>lineStyle</c> (Line Style).</summary>
    internal const ushort LineStyle = 0x01CD;

    /// <summary><c>lineDashing</c> (Line Style).</summary>
    internal const ushort LineDashing = 0x01CE;

    /// <summary><c>lineDashStyle</c> (Line Style).</summary>
    internal const ushort LineDashStyle = 0x01CF;

    /// <summary><c>lineStartArrowhead</c> (Line Style).</summary>
    internal const ushort LineStartArrowhead = 0x01D0;

    /// <summary><c>lineEndArrowhead</c> (Line Style).</summary>
    internal const ushort LineEndArrowhead = 0x01D1;

    /// <summary><c>lineStartArrowWidth</c> (Line Style).</summary>
    internal const ushort LineStartArrowWidth = 0x01D2;

    /// <summary><c>lineStartArrowLength</c> (Line Style).</summary>
    internal const ushort LineStartArrowLength = 0x01D3;

    /// <summary><c>lineEndArrowWidth</c> (Line Style).</summary>
    internal const ushort LineEndArrowWidth = 0x01D4;

    /// <summary><c>lineEndArrowLength</c> (Line Style).</summary>
    internal const ushort LineEndArrowLength = 0x01D5;

    /// <summary><c>lineJoinStyle</c> (Line Style).</summary>
    internal const ushort LineJoinStyle = 0x01D6;

    /// <summary><c>lineEndCapStyle</c> (Line Style).</summary>
    internal const ushort LineEndCapStyle = 0x01D7;

    /// <summary><c>pictureId</c> (Blip): the external object of an OLE object or control.</summary>
    internal const ushort PictureId = 0x010B;

    /// <summary><c>Line Style Boolean Properties</c> (Line Style).</summary>
    internal const ushort LineBooleans = 0x01FF;

    /// <summary><c>shadowType</c> (Shadow Style).</summary>
    internal const ushort ShadowType = 0x0200;

    /// <summary><c>shadowColor</c> (Shadow Style).</summary>
    internal const ushort ShadowColor = 0x0201;

    /// <summary>The color of the second shadow of a double or embossed one.</summary>
    internal const ushort ShadowHighlight = 0x0202;

    /// <summary><c>shadowOpacity</c> (Shadow Style).</summary>
    internal const ushort ShadowOpacity = 0x0204;

    /// <summary><c>shadowOffsetX</c> (Shadow Style).</summary>
    internal const ushort ShadowOffsetX = 0x0205;

    /// <summary><c>shadowOffsetY</c> (Shadow Style).</summary>
    internal const ushort ShadowOffsetY = 0x0206;

    /// <summary>The horizontal offset of the second shadow of a double or embossed one.</summary>
    internal const ushort ShadowSecondOffsetX = 0x0207;

    /// <summary>The vertical offset of the second shadow of a double or embossed one.</summary>
    internal const ushort ShadowSecondOffsetY = 0x0208;

    /// <summary><c>shadowScaleXToX</c> (Shadow Style).</summary>
    internal const ushort ShadowScaleXToX = 0x0209;

    /// <summary><c>shadowScaleYToX</c> (Shadow Style).</summary>
    internal const ushort ShadowScaleYToX = 0x020A;

    /// <summary><c>shadowScaleXToY</c> (Shadow Style).</summary>
    internal const ushort ShadowScaleXToY = 0x020B;

    /// <summary><c>shadowScaleYToY</c> (Shadow Style).</summary>
    internal const ushort ShadowScaleYToY = 0x020C;

    /// <summary><c>shadowOriginX</c> (Shadow Style).</summary>
    internal const ushort ShadowOriginX = 0x0210;

    /// <summary><c>shadowOriginY</c> (Shadow Style).</summary>
    internal const ushort ShadowOriginY = 0x0211;

    /// <summary><c>shadowSoftness</c> (Shadow Style).</summary>
    internal const ushort ShadowSoftness = 0x021C;

    /// <summary><c>Shadow Style Boolean Properties</c> (Shadow Style).</summary>
    internal const ushort ShadowBooleans = 0x023F;

    /// <summary><c>c3DSpecularAmt</c> (3D Object).</summary>
    internal const ushort ThreeDSpecularAmount = 0x0280;

    /// <summary><c>c3DDiffuseAmt</c> (3D Object).</summary>
    internal const ushort ThreeDDiffuseAmount = 0x0281;

    /// <summary><c>c3DExtrudeForward</c> (3D Object).</summary>
    internal const ushort ThreeDExtrudeForward = 0x0284;

    /// <summary><c>c3DExtrudeBackward</c> (3D Object).</summary>
    internal const ushort ThreeDExtrudeBackward = 0x0285;

    /// <summary><c>c3DExtrusionColor</c> (3D Object).</summary>
    internal const ushort ThreeDExtrusionColor = 0x0287;

    /// <summary><c>3D Object Boolean Properties</c> (3D Object).</summary>
    internal const ushort ThreeDObjectBooleans = 0x02BF;

    /// <summary><c>c3DYRotationAngle</c> (3D Style).</summary>
    internal const ushort ThreeDYRotationAngle = 0x02C0;

    /// <summary><c>c3DXRotationAngle</c> (3D Style).</summary>
    internal const ushort ThreeDXRotationAngle = 0x02C1;

    /// <summary><c>c3DRenderMode</c> (3D Style).</summary>
    internal const ushort ThreeDRenderMode = 0x02C9;

    /// <summary><c>c3DXViewpoint</c> (3D Style).</summary>
    internal const ushort ThreeDXViewpoint = 0x02CB;

    /// <summary><c>c3DYViewpoint</c> (3D Style).</summary>
    internal const ushort ThreeDYViewpoint = 0x02CC;

    /// <summary><c>c3DKeyX</c> (3D Style).</summary>
    internal const ushort ThreeDKeyX = 0x02D3;

    /// <summary><c>c3DKeyY</c> (3D Style).</summary>
    internal const ushort ThreeDKeyY = 0x02D4;

    /// <summary><c>c3DAmbientIntensity</c> (3D Style).</summary>
    internal const ushort ThreeDAmbientIntensity = 0x02D2;

    /// <summary><c>c3DKeyIntensity</c> (3D Style).</summary>
    internal const ushort ThreeDKeyIntensity = 0x02D6;

    /// <summary><c>c3DFillIntensity</c> (3D Style).</summary>
    internal const ushort ThreeDFillIntensity = 0x02DA;

    /// <summary><c>3D Style Boolean Properties</c> (3D Style).</summary>
    internal const ushort ThreeDStyleBooleans = 0x02FF;

    /// <summary><c>hspMaster</c> (Shape).</summary>
    internal const ushort MasterShape = 0x0301;

    /// <summary><c>cxstyle</c> (Shape).</summary>
    internal const ushort ConnectorStyle = 0x0303;

    /// <summary><c>bWMode</c> (Shape).</summary>
    internal const ushort BlackWhiteMode = 0x0304;

    /// <summary><c>Shape Boolean Properties</c> (Shape).</summary>
    internal const ushort ShapeBooleans = 0x033F;

    /// <summary><c>wzName</c> (Group Shape).</summary>
    internal const ushort ShapeName = 0x0380;

    /// <summary><c>wzDescription</c> (Group Shape).</summary>
    internal const ushort ShapeDescription = 0x0381;

    /// <summary><c>pWrapPolygonVertices</c> (Group Shape).</summary>
    internal const ushort WrapVertices = 0x0383;

    /// <summary><c>tableProperties</c> (Group Shape): the flags of a group that stands for a table.</summary>
    internal const ushort TableProperties = 0x039F;

    /// <summary><c>tableRowProperties</c> (Group Shape): the heights of the rows of the table in master units.</summary>
    internal const ushort TableRowProperties = 0x03A0;

    /// <summary><c>metroBlob</c> (Group Shape): the package with the DrawingML of the shape. It stays unmapped, because a PPT save writes it back.</summary>
    internal const ushort MetroBlob = 0x03A9;

    /// <summary><c>Group Shape Boolean Properties</c> (Group Shape).</summary>
    internal const ushort GroupShapeBooleans = 0x03BF;

    /// <summary>The first identifier of the Diagram property set.</summary>
    internal const ushort DiagramFirst = 0x0500;

    /// <summary><c>Diagram Boolean Properties</c> (Diagram).</summary>
    internal const ushort DiagramBooleans = 0x053F;

    /// <summary>Tells whether a property is an <c>IMsoArray</c>.</summary>
    /// <param name="id">The property identifier, without the <c>fBid</c> and <c>fComplex</c> bits.</param>
    /// <returns><see langword="true"/> for the arrays of the geometry, of gradient stops, of dashes and of the text wrapping.</returns>
    internal static bool IsArray(ushort id)
    {
        return id is Vertices or SegmentInfo or ConnectionSites or ConnectionSiteDirections or AdjustHandles or Guides or TextRectangles or FillShadeColors or LineDashStyle or WrapVertices or TableRowProperties;
    }

    /// <summary>
    /// Tells whether the reader turns the property into the model. The properties of legacy 3D are not among them: they stay preserved beside the
    /// nearest 3D settings (FR-PPT-144). A Boolean group counts as mapped only for the groups all of whose bits the model or the reader knows; the
    /// others stay preserved because the model has no place for some of their bits.
    /// </summary>
    /// <param name="id">The property identifier, without the <c>fBid</c> and <c>fComplex</c> bits.</param>
    /// <returns><see langword="true"/> when the model holds what the property says.</returns>
    internal static bool IsMapped(ushort id)
    {
        return id switch
        {
            Rotation or
            ProtectionBooleans or
            TextLeft or
            TextTop or
            TextRight or
            TextBottom or
            WrapText or
            AnchorText or
            TextFlow or
            FontDirection or
            TextBooleans or
            GeometryText or
            GeometryTextAlign or
            GeometryTextSize or
            GeometryTextSpacing or
            GeometryTextFont or
            CropFromTop or
            CropFromBottom or
            CropFromLeft or
            CropFromRight or
            Picture or
            PictureName or
            PictureFlags or
            PictureTransparent or
            PictureContrast or
            PictureBrightness or
            GeometryLeft or
            GeometryTop or
            GeometryRight or
            GeometryBottom or
            ShapePath or
            Vertices or
            SegmentInfo or
            ConnectionSites or
            ConnectionSiteDirections or
            Guides or
            TextRectangles or
            ConnectionSiteKind or
            FillType or
            FillColor or
            FillOpacity or
            FillBackColor or
            FillBackOpacity or
            FillBlip or
            FillBlipName or
            FillBlipFlags or
            FillAngle or
            FillFocus or
            FillToLeft or
            FillToTop or
            FillToRight or
            FillToBottom or
            FillShadeColors or
            LineColor or
            LineOpacity or
            LineBackColor or
            LineType or
            LineFillBlip or
            LineFillBlipName or
            LineFillBlipFlags or
            LineWidth or
            LineMiterLimit or
            LineStyle or
            LineDashing or
            LineStartArrowhead or
            LineEndArrowhead or
            LineStartArrowWidth or
            LineStartArrowLength or
            LineEndArrowWidth or
            LineEndArrowLength or
            LineJoinStyle or
            LineEndCapStyle or
            ShadowType or
            ShadowColor or
            ShadowOpacity or
            ShadowOffsetX or
            ShadowOffsetY or
            ShadowScaleXToX or
            ShadowScaleYToX or
            ShadowScaleXToY or
            ShadowScaleYToY or
            ShadowOriginX or
            ShadowOriginY or
            ShadowSoftness or
            MasterShape or
            ShapeName or
            ShapeDescription or
            TableProperties or
            TableRowProperties or
            (>= AdjustValue and <= Adjust8Value) => true,
            _ => false,
        };
    }
}
