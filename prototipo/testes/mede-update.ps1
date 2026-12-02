Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
$T=$asm.GetType('ManagerIA.UpdatePage')
$sw=[Diagnostics.Stopwatch]::StartNew(); $p=[Activator]::CreateInstance($T); "UpdatePage(): {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $p2=[Activator]::CreateInstance($T); "UpdatePage() 2a vez: {0} ms" -f $sw.ElapsedMilliseconds
