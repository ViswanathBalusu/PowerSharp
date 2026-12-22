<#
.SYNOPSIS
Reads the identifier, the English title and the category that PowerPoint gives the diagrams of a probe deck.
.DESCRIPTION
SmartArtIdentity.cs writes the deck: one diagram for each candidate identifier, without definitions. PowerPoint replaces an identifier that it does not know by its
default, so a candidate exists when the slide reports it unchanged. Writes a JSON array of { candidate, uniqueId, title, category }. PowerPoint must run in English.
.PARAMETER Application
The PowerPoint.Application object.
.PARAMETER Directory
The directory of the deck and of the output.
.PARAMETER Name
The name of the deck without extension; the output is <name>.json.
.PARAMETER Kind
Layout, Color or QuickStyle.
#>
param([Parameter(Mandatory)] $Application, [Parameter(Mandatory)] [string] $Directory, [Parameter(Mandatory)] [string] $Name, [string] $Kind = 'Layout')

$deck = $Application.Presentations.Open((Join-Path $Directory "$Name.pptx"), -1, 0, 0)
try {
    $rows = foreach ($slide in $deck.Slides) {
        $shape = $slide.Shapes(1)
        $entry = $shape.SmartArt.$Kind
        [ordered]@{ candidate = $shape.Name; uniqueId = $entry.Id; title = "$($entry.Name)".Trim(); category = $entry.Category }
    }
    ConvertTo-Json @($rows) | Set-Content (Join-Path $Directory "$Name.json") -Encoding utf8
}
finally {
    $deck.Close()
}
