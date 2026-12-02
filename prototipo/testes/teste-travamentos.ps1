$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm')
"Dicionário de traduções: " + $Lt.GetField('Dict',$bf).GetValue($null).Count + " entradas (sem chave repetida)"
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@([bool]($args[1] -eq 'dark')))

$sw=[Diagnostics.Stopwatch]::StartNew()
$r=$asm.GetType('ManagerIA.Stability').GetMethod('Run').Invoke($null,@(30))
"Leitura: " + $sw.ElapsedMilliseconds + " ms"
"Índice=" + $r.Index + " Boot=" + [math]::Round($r.BootSec) + "s Telas azuis=" + $r.Bsod + " Deslig=" + $r.Shutdowns + " Vídeo=" + $r.Video + " Disco=" + $r.Disk + " Hardware=" + $r.Hardware + " Apps=" + $r.AppCrash + "/" + $r.AppHang + " Serviços=" + $r.Services
"--- Diagnóstico"
foreach($a in $r.Findings){ "  [" + $a.Level + "] " + $a.Text }
"--- Linha do tempo (10 primeiros de " + $r.Events.Count + ")"
foreach($e in ($r.Events | Select-Object -First 10)){ "  " + $e.When.ToString('dd/MM HH:mm') + " | " + $e.Kind + " | " + $e.Title + " | " + $e.Detail }

[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 40,40; $f.Size=New-Object Drawing.Size 1196,860; $f.TopMost=$true; $f.Show()
$MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); Wait 6000
$MF.GetMethod('ShowPage',$bf).Invoke($f,@('stability')); Wait 8000
[W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 400
$b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save("$root\prototipo\telas\travamentos-$($args[1]).png"); $b.Dispose()
$MF.GetMethod('ShowPage',$bf).Invoke($f,@('info')); Wait 9000
$page=$MF.GetField('pages',$bf).GetValue($f)['info']; $grid=$page.GetType().GetField('grid',$bf).GetValue($page); $card=$grid.GetControlFromPosition(0,2)
$sc=$card; while($sc -ne $null -and -not $sc.AutoScroll){ $sc=$sc.Parent }; if($sc){ $sc.ScrollControlIntoView($card) }; Wait 600
[W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 400
$b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save("$root\prototipo\telas\travamentos-info-$($args[1]).png"); $b.Dispose()
$f.Close()
