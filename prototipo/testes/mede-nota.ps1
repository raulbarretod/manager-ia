Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0]); $bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
$MF=$asm.GetType('ManagerIA.MainForm'); [Windows.Forms.Application]::EnableVisualStyles()
$f=[Activator]::CreateInstance($MF,$true); $f.Size=New-Object Drawing.Size 1196,799
$sw=[Diagnostics.Stopwatch]::StartNew(); $script:done=$false
$tm=New-Object Windows.Forms.Timer; $tm.Interval=250
$tm.Add_Tick({ $pg=$MF.GetField('pages',$bf).GetValue($f)['info']; if($pg){ $v=$pg.GetType().GetField('scoreTotal',$bf).GetValue($pg); if($v -ge 0 -and -not $script:done){ $script:done=$true; $script:msg=("nota {0} apareceu em {1:N1} s" -f $v,($sw.ElapsedMilliseconds/1000)) } }; if($sw.ElapsedMilliseconds -gt 30000){ $tm.Stop(); [Windows.Forms.Application]::ExitThread() } })
$f.Add_Shown({ $sw.Restart(); $MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); $tm.Start() })
[Windows.Forms.Application]::Run($f)
if(-not $script:done){ "nota não apareceu em 30 s" } else { $script:msg }

