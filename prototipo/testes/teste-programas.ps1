# Teste de "Gerenciar programas". Uso: powershell -STA -File teste-programas.ps1 <exe> light|dark
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
[W]::SetProcessDPIAware() | Out-Null
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $PL=$asm.GetType('ManagerIA.ProgramList'); $Dlg=$asm.GetType('ManagerIA.ProgramsDialog')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@([bool]($args[1] -eq 'dark')))
$file = Join-Path $env:TEMP 'ManagerIA-programas-teste.txt'; Remove-Item $file -EA SilentlyContinue
$PL.GetField('PathOverride').SetValue($null,$file)
function Load { $PL.GetMethod('Load').Invoke($null,@()) }
function Call($o,$m,$a){ $PL.GetMethod($m).Invoke($o,$a) }

# 1) IDs aceitos e recusados
foreach($id in 'VideoLAN.VLC','Notepad++.Notepad++','Microsoft.VCRedist.2015+.x64','semponto','a.b --override x','..\x.exe','http://x.com/a.exe','a.b;c', "a.b`n", 'a.b"') { "  ID [{0}] -> {1}" -f $id.Replace("`n",'\n'), $PL.GetMethod('ValidId').Invoke($null,@($id)) }

# 2) Leitura da saída real do winget search
[Console]::OutputEncoding = [Text.Encoding]::UTF8; $raw = & winget.exe search --query vlc --source winget --count 8 --accept-source-agreements
$lines = New-Object 'System.Collections.Generic.List[string]'; foreach($l in $raw){ if($l.Trim()){ $lines.Add($l.Trim()) } }
$pa = New-Object object[] 1; $pa[0] = $lines.PSObject.BaseObject; $res = $PL.GetMethod('ParseSearch').Invoke($null,$pa)
"Resultados lidos: " + $res.Count; $res | ForEach-Object { "  {0} | {1} | {2}" -f $_.Name,$_.Id,$_.Version }

# 3) Adicionar, ocultar, salvar e reler; arquivo adulterado
$d = Load
"adiciona VLC: " + (Call $d 'Add' @('VideoLAN.VLC','VLC media player'))
"repetido: " + (Call $d 'Add' @('videolan.vlc','VLC'))
"já incluído (Chrome): " + (Call $d 'Add' @('Google.Chrome','Chrome'))
$d.Removed.Add('winrar') | Out-Null; $d.Removed.Add('adobe') | Out-Null; Call $d 'Save' @()
Add-Content $file 'winget;x.y --override /c calc;Falso','comando;calc.exe','winget;semponto;Falso' -Encoding UTF8
$d = Load
"na lista: " + (($d.All() | ForEach-Object { $_.Name }) -join ', ')
"adicionados: " + $d.Added.Count + " excluídos: " + $d.Removed.Count
$vlc = $d.Added[0]; "regex VLC: " + $vlc.Match.IsMatch('VLC media player') + " / não casa com 'VLC media playerX': " + (-not $vlc.Match.IsMatch('VLC media playerX'))

# 4) Tela
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=[Activator]::CreateInstance($Dlg,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 60,40; $f.TopMost=$true; $f.Show(); Wait 800
$found=$Dlg.GetField('found',$bf).GetValue($f)
$ui=$asm.GetType('ManagerIA.Ui')
foreach($x in $res){ $cells=[string[]]@($x.Name,$x.Id,$x.Version); $it=$ui.GetMethod('Item').Invoke($null,@(,$cells)); $it.Tag=$x; $found.Items.Add($it) | Out-Null }
$Dlg.GetField('query',$bf).GetValue($f).Text='vlc'
[W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 700
$b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose()
$shot = Join-Path (Split-Path $PSScriptRoot) "telas\programas-$($args[1]).png"; $b.Save($shot); $b.Dispose(); "tela: $shot"
# 4b) Clique real (mensagem de mouse) na caixinha, Selecionar todos e Excluir selecionados
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class M { [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); }'
$mine=$Dlg.GetField('mine',$bf).GetValue($f); $rm=$Dlg.GetField('removeBtn',$bf).GetValue($f); $rs=$Dlg.GetField('restoreBtn',$bf).GetValue($f); $data=$Dlg.GetField('data',$bf).GetValue($f)
$all = $rm.Parent.Controls[0]
function Foto($n){ [W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 500; $b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save((Join-Path (Split-Path $PSScriptRoot) "telas\programas-$n.png")); $b.Dispose() }
"marcados ao abrir: " + $mine.CheckedItems.Count + " / botão excluir ativo=" + $rm.Enabled
foreach($i in 2,3){ $rc=$mine.Items[$i].Bounds; $pt=[IntPtr](([int]($rc.Y + $rc.Height/2) -shl 16) -bor [int]($rc.X + 10)); [M]::PostMessage($mine.Handle,0x201,[IntPtr]1,$pt) | Out-Null; [M]::PostMessage($mine.Handle,0x202,[IntPtr]0,$pt) | Out-Null; Wait 700 }
"marcados após 2 cliques: " + (($mine.CheckedItems | ForEach-Object { $_.Text }) -join ', ') + " / ativo=" + $rm.Enabled
Foto 'marcados'
$antes=$mine.Items.Count; $rm.PerformClick(); Wait 400; "excluir marcados: $antes -> " + $mine.Items.Count
$all.PerformClick(); Wait 400; "selecionar todos: " + $mine.CheckedItems.Count + " de " + $mine.Items.Count
$all.PerformClick(); Wait 400; "clicar de novo: " + $mine.CheckedItems.Count
$all.PerformClick(); Wait 300; $rm.PerformClick(); Wait 400; "excluir todos: " + $mine.Items.Count + " / ativo=" + $rm.Enabled
Call $data 'Save' @(); "após salvar e reler, na lista: " + (Load).All().Count
$rs.PerformClick(); Wait 400; "restaurar: " + $mine.Items.Count + " / marcados " + $mine.CheckedItems.Count
$f.Close()

# 5) Aba Instalar programas com a lista salva
$IP=$asm.GetType('ManagerIA.InstallPage'); $page=[Activator]::CreateInstance($IP,$true)
$w=New-Object Windows.Forms.Form; $w.Size=New-Object Drawing.Size 1000,720; $w.StartPosition='Manual'; $w.Location=New-Object Drawing.Point 60,40; $w.TopMost=$true; $w.BackColor=$Th.GetField('Bg').GetValue($null); $w.Padding=New-Object Windows.Forms.Padding 20; $page.Dock='Fill'; $w.Controls.Add($page); $w.Show(); Wait 6000
[W]::SetForegroundWindow($w.Handle) | Out-Null; Wait 500
$b=New-Object Drawing.Bitmap $w.Width,$w.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($w.Location,[Drawing.Point]::Empty,$w.Size); $g.Dispose()
$shot = Join-Path (Split-Path $PSScriptRoot) "telas\programas-instalar-$($args[1]).png"; $b.Save($shot); $b.Dispose(); "tela: $shot"
$w.Close()
Remove-Item $file -EA SilentlyContinue
