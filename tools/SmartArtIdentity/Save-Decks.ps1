<#
.SYNOPSIS
Opens probe decks in PowerPoint, without a window, and saves them again, so that PowerPoint lays the diagrams out.
.DESCRIPTION
For each <name>.pptx in the directory it writes <name>-out.pptx without personal information. The saved decks hold definitions of Microsoft: never commit
them, and read them only with the tools of this directory, which open the data model and the drawing alone (docs/smartart/authoring.md).
.PARAMETER Application
The PowerPoint.Application object.
.PARAMETER Directory
The directory of the decks.
.PARAMETER Names
The names of the decks without extension.
#>
param([Parameter(Mandatory)] $Application, [Parameter(Mandatory)] [string] $Directory, [Parameter(Mandatory)] [string[]] $Names)

"PowerPoint $($Application.Version) build $($Application.Build)"
foreach ($name in $Names.Split(',')) {
    $deck = $Application.Presentations.Open((Join-Path $Directory "$name.pptx"), 0, 0, 0)
    try {
        $deck.RemovePersonalInformation = -1
        $deck.SaveAs((Join-Path $Directory "$name-out.pptx"), 24)
    }
    finally {
        $deck.Close()
    }
}
