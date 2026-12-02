Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$sw=[Diagnostics.Stopwatch]::StartNew()
$asm=[Reflection.Assembly]::LoadFile($args[0])
"carregar exe: {0} ms" -f $sw.ElapsedMilliseconds
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm')
$sw.Restart(); $Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@($false)); "L/Theme init: {0} ms" -f $sw.ElapsedMilliseconds
[Windows.Forms.Application]::EnableVisualStyles()
$sw.Restart(); $f=[Activator]::CreateInstance($MF,$true); "MainForm(): {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $f.Show(); [Windows.Forms.Application]::DoEvents(); "Show+Load: {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); [Windows.Forms.Application]::DoEvents(); "StartMode (abre Info): {0} ms" -f $sw.ElapsedMilliseconds
foreach($id in 'check','clean','optimizer','install','uninstall','update','network','security','devices','sensors','admin','info'){
  $sw.Restart(); $MF.GetMethod('ShowPage',$bf).Invoke($f,@($id)); [Windows.Forms.Application]::DoEvents(); "aba {0}: {1} ms" -f $id, $sw.ElapsedMilliseconds }
"--- segunda vez"
foreach($id in 'update','network','security'){ $sw.Restart(); $MF.GetMethod('ShowPage',$bf).Invoke($f,@($id)); [Windows.Forms.Application]::DoEvents(); "aba {0}: {1} ms" -f $id, $sw.ElapsedMilliseconds }
$f.Hide()
$SI=$asm.GetType('ManagerIA.SecurityInfo')
$sw.Restart(); $null=$SI.GetMethod('Run').Invoke($null,$null); "SecurityInfo.Run: {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $null=$SI.GetMethod('Threats').Invoke($null,@(30)); "Threats(30): {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $null=$SI.GetMethod('DefenderBlocker').Invoke($null,$null); "DefenderBlocker: {0} ms" -f $sw.ElapsedMilliseconds
$NT=$asm.GetType('ManagerIA.NetTools')
$sw.Restart(); $ad=$NT.GetMethod('Adapters').Invoke($null,$null); "Net.Adapters: {0} ms" -f $sw.ElapsedMilliseconds
$sw.Restart(); $null=$NT.GetMethod('Public').Invoke($null,$null); "Net.Public: {0} ms" -f $sw.ElapsedMilliseconds
