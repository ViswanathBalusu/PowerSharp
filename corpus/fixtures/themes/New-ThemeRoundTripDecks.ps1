# Copyright (c) PowerSharp contributors. Licensed under the MIT license.
# Makes the PowerPoint deck of the theme round-trip fixtures (TR-THM-002). Two stages, because the object model cannot write custom colours, extra colour
# schemes, object defaults or a theme family: PowerPoint makes the deck (masters, fonts, colours, a slide and a layout override), the script adds those
# components to the first theme part as XML, and PowerPoint opens and saves the result, so that every part in the fixture is PowerPoint's own writing.
# Run through a script that passes a PowerPoint Application and an output folder: & make.ps1 $app $out
# The deck stays out of git (FR-TST-040); add it to the corpus with the manual tag feature:fixture-theme.
# The LibreOffice deck of the same fixtures is this deck resaved by LibreOffice 26.8.3.1 (LibreOffice writes no custom colours, extra schemes, object
# defaults, theme family or theme overrides):
#   soffice -env:UserInstallation=file:///<empty folder> --headless --convert-to "pptx:Impress MS PowerPoint 2007 XML" --outdir <out> theme-components.pptx
param($app, $out)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$p = $app.Presentations.Add(0)
$s1 = $p.Slides.Add(1, 1)
$s1.Shapes.Item(1).TextFrame.TextRange.Text = 'Theme fixture'
$s2 = $p.Slides.Add(2, 2)
$s2.Shapes.Item(1).TextFrame.TextRange.Text = 'Overrides'
$s2.Shapes.Item(2).TextFrame.TextRange.Text = 'Body text'

$scheme = $p.SlideMaster.Theme.ThemeColorScheme
$i = 1
foreach ($rgb in 0x101010, 0xFAFAFA, 0x402010, 0xEEDDCC, 0x3366CC, 0x22AA55, 0x0099DD, 0x884499, 0x777733, 0x2255EE, 0xAA3300, 0x660066) {
    $scheme.Colors($i).RGB = $rgb
    $i++
}
$fonts = $p.SlideMaster.Theme.ThemeFontScheme
$fonts.MajorFont.Item(1).Name = 'Georgia'
$fonts.MinorFont.Item(1).Name = 'Verdana'

# A second design (master with its own theme): the variant of the first with another colour scheme.
$second = $p.Designs.Add('Variant')
$second.SlideMaster.Theme.ThemeColorScheme.Colors(5).RGB = 0x1188FF

# Colour overrides of one slide and of one layout (themeOverride parts).
try { $s2.ThemeColorScheme.Colors(5).RGB = 0x00CC99 } catch { "slide override: $($_.Exception.Message)" }
try { $p.SlideMaster.CustomLayouts.Item(3).ThemeColorScheme.Colors(6).RGB = 0xCC6600 } catch { "layout override: $($_.Exception.Message)" }

$p.RemovePersonalInformation = -1
$p.SaveAs("$out\theme-base.pptx", 24)
$p.Close()

$a = 'http://schemas.openxmlformats.org/drawingml/2006/main'
$edited = "$out\theme-edited.pptx"
Copy-Item "$out\theme-base.pptx" $edited -Force
$zip = [IO.Compression.ZipFile]::Open($edited, 'Update')
try {
    $entry = $zip.GetEntry('ppt/theme/theme1.xml')
    $reader = [IO.StreamReader]::new($entry.Open())
    $xml = $reader.ReadToEnd()
    $reader.Dispose()

    $objects = '<a:objectDefaults><a:spDef><a:spPr/><a:bodyPr/><a:lstStyle/><a:style><a:lnRef idx="1"><a:schemeClr val="accent1"/></a:lnRef><a:fillRef idx="3"><a:schemeClr val="accent1"/></a:fillRef><a:effectRef idx="2"><a:schemeClr val="accent1"/></a:effectRef><a:fontRef idx="minor"><a:schemeClr val="lt1"/></a:fontRef></a:style></a:spDef><a:lnDef><a:spPr><a:ln w="28575"/></a:spPr><a:bodyPr/><a:lstStyle/></a:lnDef></a:objectDefaults>'
    $colors = [regex]::Match($xml, '(?s)<a:clrScheme .*?</a:clrScheme>').Value
    $extra = '<a:extraClrSchemeLst><a:extraClrScheme>' + ($colors -replace '<a:clrScheme name="[^"]*"', '<a:clrScheme name="Extra"') + '<a:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/></a:extraClrScheme></a:extraClrSchemeLst>'
    $custom = '<a:custClrLst><a:custClr name="Brand teal"><a:srgbClr val="0F7C8A"/></a:custClr><a:custClr name="Brand sand"><a:srgbClr val="D9C7A3"/></a:custClr></a:custClrLst>'

    $xml = [regex]::Replace($xml, '(?s)<a:objectDefaults\s*/>|<a:objectDefaults>.*?</a:objectDefaults>', '')
    $xml = [regex]::Replace($xml, '(?s)<a:extraClrSchemeLst\s*/>|<a:extraClrSchemeLst>.*?</a:extraClrSchemeLst>', '')
    $xml = [regex]::Replace($xml, '(?s)<a:custClrLst>.*?</a:custClrLst>', '')
    $xml = $xml.Replace('</a:themeElements>', "</a:themeElements>$objects$extra$custom")
    if ($xml -notmatch 'themeFamily') {
        $family = '<a:extLst><a:ext uri="{05A4C25C-085E-4340-85A3-A5531E510DB2}"><thm15:themeFamily xmlns:thm15="http://schemas.microsoft.com/office/thememl/2012/main" name="PowerSharp fixture" id="{6B1D4F6A-2C7E-4B55-9B0B-0D7A1F3C5E21}" vid="{A3F0C2D9-7E14-4E8B-8C36-52B9D1E4A7F0}"/></a:ext></a:extLst>'
        $xml = $xml.Replace('</a:theme>', "$family</a:theme>")
    }

    $entry.Delete()
    $writer = [IO.StreamWriter]::new($zip.CreateEntry('ppt/theme/theme1.xml').Open(), [Text.UTF8Encoding]::new($false))
    $writer.Write($xml)
    $writer.Dispose()
}
finally { $zip.Dispose() }

$p = $app.Presentations.Open($edited, 0, 0, 0)
$p.RemovePersonalInformation = -1
$p.SaveAs("$out\theme-components.pptx", 24)
$p.Close()
Remove-Item $edited, "$out\theme-base.pptx"
