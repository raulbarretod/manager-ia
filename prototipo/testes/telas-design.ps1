$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
$asm=[Reflection.Assembly]::LoadFile($args[0]); $dark=$args[1] -eq 'dark'; $tag=$args[1]
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($dark))
$MF=$asm.GetType('ManagerIA.MainForm'); [Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 30,30; $f.Size=New-Object Drawing.Size 1280,820; $f.TopMost=$true; $f.Show()
function Shot($n){ Wait 700; [W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 300; $b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save("$root\prototipo\telas\design-$tag-$n.png"); $b.Dispose() }
Wait 500; Shot 'inicial'
$MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); Wait 12000
foreach($id in 'info','security','update','network','clean'){ $MF.GetMethod('ShowPage',$bf).Invoke($f,@($id)); Shot $id }
$f.Close()
