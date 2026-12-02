Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false); $asm.GetType('ManagerIA.Theme').GetMethod('Apply').Invoke($null,@($false))
$MF=$asm.GetType('ManagerIA.MainForm')
[Windows.Forms.Application]::EnableVisualStyles()
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 40,40; $f.Size=New-Object Drawing.Size 1196,799
$pagesF=$MF.GetField('pages',$bf)
$script:prev=[Diagnostics.Stopwatch]::StartNew(); $script:t0=[Diagnostics.Stopwatch]::StartNew(); $out=New-Object Collections.ArrayList; $script:lastKeys=''
$tm=New-Object Windows.Forms.Timer; $tm.Interval=50
$tm.Add_Tick({ $g=$script:prev.ElapsedMilliseconds; $keys=($pagesF.GetValue($f).Keys -join ','); if($g -gt 250){ [void]$out.Add(("{0,6:N1}s travou {1,6} ms · abas: {2}" -f ($script:t0.ElapsedMilliseconds/1000),$g,$keys)) }; $script:prev.Restart(); if($script:t0.ElapsedMilliseconds -gt 45000){ $tm.Stop(); [Windows.Forms.Application]::ExitThread() } })
$f.Add_Shown({ $script:t0.Restart(); $script:prev.Restart(); $tm.Start(); $MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')) })
[Windows.Forms.Application]::Run($f)
$out
