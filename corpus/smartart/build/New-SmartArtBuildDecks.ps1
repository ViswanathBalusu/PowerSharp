# Makes the decks whose diagrams show how PowerPoint builds presentation points (T18.10.04 to T18.10.07). Each case of select.xml, branch.xml and link.xml is a layout definition and
# the outline of its nodes; it becomes one slide. PowerPoint builds the presentation points when it saves. The alternative text of each frame lists the nodes that PowerPoint hides.
param($app, $out)
$ErrorActionPreference='Stop'
Add-Type -A System.IO.Compression; Add-Type -A System.IO.Compression.FileSystem
$dgm='http://schemas.openxmlformats.org/drawingml/2006/diagram'; $a='http://schemas.openxmlformats.org/drawingml/2006/main'; $r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'
$ns="xmlns:dgm=`"$dgm`" xmlns:a=`"$a`" xmlns:r=`"$r`""
$head='<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
function T($s){ "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=`"en-US`"/><a:t>$s</a:t></a:r></a:p></dgm:t>" }
function Id($kind,$name){ $h=-join([Text.Encoding]::ASCII.GetBytes($name) | ForEach-Object { '{0:X2}' -f $_ }); "{00000001-0000-4000-80$('{0:X2}' -f $kind)-$($h.PadLeft(12,'0'))}" }
# A{B *C} D is a node A with the child B and the assistant C, and a node D.
function New-Data($outline,$uri){
  $doc=Id 0 '0'; $pts=''; $cx=''; $stack=[Collections.Generic.Stack[object]]::new(); $stack.Push(@{id=$doc;n=0}); $last=$doc
  foreach($t in $outline.Replace('{',' { ').Replace('}',' } ').Split(' ',[StringSplitOptions]::RemoveEmptyEntries)){
    if($t -eq '{'){ $stack.Push(@{id=$last;n=0}) } elseif($t -eq '}'){ $null=$stack.Pop() } else {
      $n=$t.TrimStart('*'); $type=if($t[0] -eq '*'){' type="asst"'}; $id=Id 1 $n; $pt=Id 2 $n; $st=Id 3 $n; $ci=Id 4 $n; $p=$stack.Peek()
      $pts+="<dgm:pt modelId=`"$id`"$type><dgm:prSet/><dgm:spPr/>$(T $n)</dgm:pt>"
      $pts+="<dgm:pt modelId=`"$pt`" type=`"parTrans`" cxnId=`"$ci`"><dgm:prSet/><dgm:spPr/>$(T '')</dgm:pt><dgm:pt modelId=`"$st`" type=`"sibTrans`" cxnId=`"$ci`"><dgm:prSet/><dgm:spPr/>$(T '')</dgm:pt>"
      $cx+="<dgm:cxn modelId=`"$ci`" srcId=`"$($p.id)`" destId=`"$id`" srcOrd=`"$($p.n)`" destOrd=`"0`" parTransId=`"$pt`" sibTransId=`"$st`"/>"; $p.n++; $last=$id } }
  "$head<dgm:dataModel $ns><dgm:ptLst><dgm:pt modelId=`"$doc`" type=`"doc`"><dgm:prSet loTypeId=`"$uri`" loCatId=`"list`" qsTypeId=`"urn:powersharp:style/plain`" qsCatId=`"simple`" csTypeId=`"urn:powersharp:colors/one`" csCatId=`"accent1`"/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=`"en-US`"/></a:p></dgm:t></dgm:pt>$pts</dgm:ptLst><dgm:cxnLst>$cx</dgm:cxnLst><dgm:bg/><dgm:whole/></dgm:dataModel>" }
$samp='<dgm:dataModel><dgm:ptLst><dgm:pt modelId="0" type="doc"/><dgm:pt modelId="1"><dgm:prSet phldr="1"/></dgm:pt></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId="2" srcId="0" destId="1" srcOrd="0" destOrd="0"/></dgm:cxnLst><dgm:bg/><dgm:whole/></dgm:dataModel>'
$s3='<dgm:scene3d><a:camera prst="orthographicFront"/><a:lightRig rig="threePt" dir="t"/></dgm:scene3d>'
$style="$head<dgm:styleDef $ns uniqueId=`"urn:powersharp:style/plain`"><dgm:title val=`"`"/><dgm:desc val=`"`"/><dgm:catLst><dgm:cat type=`"simple`" pri=`"1`"/></dgm:catLst>$s3<dgm:styleLbl name=`"node1`">$s3<dgm:sp3d/><dgm:txPr/><dgm:style><a:lnRef idx=`"2`"><a:scrgbClr r=`"0`" g=`"0`" b=`"0`"/></a:lnRef><a:fillRef idx=`"1`"><a:scrgbClr r=`"0`" g=`"0`" b=`"0`"/></a:fillRef><a:effectRef idx=`"0`"><a:scrgbClr r=`"0`" g=`"0`" b=`"0`"/></a:effectRef><a:fontRef idx=`"minor`"><a:schemeClr val=`"lt1`"/></a:fontRef></dgm:style></dgm:styleLbl></dgm:styleDef>"
$colors="$head<dgm:colorsDef $ns uniqueId=`"urn:powersharp:colors/one`"><dgm:title val=`"`"/><dgm:desc val=`"`"/><dgm:catLst><dgm:cat type=`"accent1`" pri=`"1`"/></dgm:catLst><dgm:styleLbl name=`"node1`"><dgm:fillClrLst meth=`"repeat`"><a:schemeClr val=`"accent1`"/></dgm:fillClrLst><dgm:linClrLst meth=`"repeat`"><a:schemeClr val=`"lt1`"/></dgm:linClrLst><dgm:effectClrLst/><dgm:txLinClrLst/><dgm:txFillClrLst/><dgm:txEffectClrLst/></dgm:styleLbl></dgm:colorsDef>"
$parts=@(@('data','diagramData','diagramData'),@('layout','diagramLayout','diagramLayout'),@('quickStyle','diagramStyle','diagramQuickStyle'),@('colors','diagramColors','diagramColors'))
function Get-Part($n){ $s=[IO.StreamReader]::new($z.GetEntry($n).Open()); $t=$s.ReadToEnd(); $s.Dispose(); $t }
function Set-Part($n,$t){ $e=$z.GetEntry($n); if($e){$e.Delete()}; $s=[IO.StreamWriter]::new($z.CreateEntry($n).Open(),[Text.UTF8Encoding]::new($false)); $s.Write($t); $s.Dispose() }
foreach($deck in 'select','branch','link'){
  $x=[xml]::new(); $x.PreserveWhitespace=$true; $x.Load("$PSScriptRoot\$deck.xml"); $cases=@($x.DocumentElement.ChildNodes | Where-Object LocalName -eq 'case')
  $p=$app.Presentations.Add(0); foreach($i in 1..$cases.Count){ $null=$p.Slides.AddSlide($i,$p.SlideMaster.CustomLayouts(7)) }; $p.RemovePersonalInformation=-1; $p.SaveAs("$out\base.pptx",24); $p.Close()
  $z=[IO.Compression.ZipFile]::Open("$out\base.pptx",'Update'); $ct=''; $i=0
  foreach($c in $cases){ $i++; $uri="urn:powersharp:layout/$($c.GetAttribute('name'))"
    $given=$c.ChildNodes | Where-Object LocalName -eq 'data'; $root=($c.ChildNodes | Where-Object LocalName -eq 'layoutNode').OuterXml
    $d=if($given){ "$head<dgm:dataModel $ns>$($given.InnerXml.Replace('urn:powersharp:layout/probe',$uri))</dgm:dataModel>" } else { New-Data $c.GetAttribute('outline') $uri }
    $l="$head<dgm:layoutDef $ns uniqueId=`"$uri`"><dgm:title val=`"PowerSharp probe`"/><dgm:desc val=`"`"/><dgm:catLst><dgm:cat type=`"list`" pri=`"1`"/></dgm:catLst><dgm:sampData>$samp</dgm:sampData><dgm:styleData>$samp</dgm:styleData><dgm:clrData>$samp</dgm:clrData>$root</dgm:layoutDef>"
    $content=@($d,$l,$style,$colors); $rs=''
    foreach($k in 0..3){ $n,$type,$rel=$parts[$k]; Set-Part "ppt/diagrams/$n$i.xml" $content[$k]
      $ct+="<Override PartName=`"/ppt/diagrams/$n$i.xml`" ContentType=`"application/vnd.openxmlformats-officedocument.drawingml.$type+xml`"/>"; $rs+="<Relationship Id=`"rId9$k`" Type=`"$r/$rel`" Target=`"../diagrams/$n$i.xml`"/>" }
    Set-Part "ppt/slides/_rels/slide$i.xml.rels" ((Get-Part "ppt/slides/_rels/slide$i.xml.rels").Replace('</Relationships>',"$rs</Relationships>"))
    $gf="<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=`"20`" name=`"Row diagram`"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=`"1524000`" y=`"1397000`"/><a:ext cx=`"6096000`" cy=`"4064000`"/></p:xfrm><a:graphic><a:graphicData uri=`"$dgm`"><dgm:relIds xmlns:dgm=`"$dgm`" xmlns:r=`"$r`" r:dm=`"rId90`" r:lo=`"rId91`" r:qs=`"rId92`" r:cs=`"rId93`"/></a:graphicData></a:graphic></p:graphicFrame>"
    Set-Part "ppt/slides/slide$i.xml" ((Get-Part "ppt/slides/slide$i.xml").Replace('</p:spTree>',"$gf</p:spTree>")) }
  Set-Part '[Content_Types].xml' ((Get-Part '[Content_Types].xml').Replace('</Types>',"$ct</Types>")); $z.Dispose()
  # The nodes are read before the save: PowerPoint knows which ones are hidden once it has laid the diagram out.
  $p=$app.Presentations.Open("$out\base.pptx",0,0,0)
  foreach($i in 1..$cases.Count){ $f=$p.Slides($i).Shapes(1); $nodes=$f.SmartArt.AllNodes; $hidden=foreach($j in 1..$nodes.Count){ if($nodes.Item($j).Hidden){ $nodes.Item($j).TextFrame2.TextRange.Text } }; $f.AlternativeText="hidden: $($hidden -join ' ')" }
  $p.RemovePersonalInformation=-1; $p.SaveAs("$out\smartart-build-$deck.pptx",24); $p.Close(); Remove-Item "$out\base.pptx"; "$deck $($cases.Count)" }
