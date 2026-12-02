Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=New-Object Windows.Forms.Form; $f.Show()
$info=[Activator]::CreateInstance($asm.GetType('ManagerIA.InfoPage'),[object[]]@($false)); $f.Controls.Add($info); Wait 2500
foreach($n in 'UninstallPage','UpdatePage','NetworkPage'){ $sw=[Diagnostics.Stopwatch]::StartNew(); $p=[Activator]::CreateInstance($asm.GetType('ManagerIA.'+$n)); $f.Controls.Add($p); $p.CreateControl(); "{0}: {1} ms" -f $n,$sw.ElapsedMilliseconds; Wait 300 }
