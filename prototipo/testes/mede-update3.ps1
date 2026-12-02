Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Reflection; using System.Threading; public static class Run { public static void Bg(MethodInfo m){ new Thread(() => { try { m.Invoke(null, m.GetParameters().Length==0 ? null : new object[]{false}); } catch {} }) { IsBackground = true }.Start(); } }'
$asm=[Reflection.Assembly]::LoadFile($args[0]); $mode=$args[1]
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
[Windows.Forms.Application]::EnableVisualStyles()
$m = switch($mode){ 'wu' { $asm.GetType('ManagerIA.WinUpdate').GetMethod('LastInstall') } 'cpu' { $asm.GetType('ManagerIA.Advisor').GetMethod('SampleCpu') } 'sec' { $asm.GetType('ManagerIA.SecurityInfo').GetMethod('Run',[Type[]]@()) } 'ws' { $asm.GetType('ManagerIA.WindowsSize').GetMethod('Measure') } 'hw' { $asm.GetType('ManagerIA.HardwareInfo').GetMethod('Get') } }
[Run]::Bg($m); Start-Sleep -Milliseconds 800
$sw=[Diagnostics.Stopwatch]::StartNew(); $p=[Activator]::CreateInstance($asm.GetType('ManagerIA.UpdatePage')); "{0}: UpdatePage {1} ms" -f $mode,$sw.ElapsedMilliseconds

