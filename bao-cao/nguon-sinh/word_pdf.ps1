param([string]$Vao, [string]$Ra, [switch]$CapNhat)
$w = New-Object -ComObject Word.Application
$w.Visible = $false
$w.DisplayAlerts = 0
try {
  $d = $w.Documents.Open($Vao, $false, $false)
  if ($CapNhat) {
    foreach ($t in $d.TablesOfContents) { $t.Update() }
    $d.Fields.Update() | Out-Null
    foreach ($t in $d.TablesOfContents) { $t.Update() }
    $d.Save()
  }
  $d.ExportAsFixedFormat($Ra, 17)
  $d.Close($false)
} finally {
  $w.Quit()
}
