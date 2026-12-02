$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); }'
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$Lt=$asm.GetType('ManagerIA.L'); $Th=$asm.GetType('ManagerIA.Theme'); $MF=$asm.GetType('ManagerIA.MainForm')
$Shop=$asm.GetType('ManagerIA.Shop'); $Hw=$asm.GetType('ManagerIA.HwInfo'); $Dk=$asm.GetType('ManagerIA.DiskInfo'); $DH=$asm.GetType('ManagerIA.DiskHealth')
$Lt.GetField('En').SetValue($null,$false); $Th.GetMethod('Apply').Invoke($null,@([bool]($args[1] -eq 'dark')))

# 1) Máquina real
$h=$asm.GetType('ManagerIA.HardwareInfo').GetMethod('Get').Invoke($null,@($false))
"Esta máquina: RAM " + [math]::Round($h.RamTotal/1GB) + " GB tipo=" + $h.RamType + " formato=" + $h.RamForm + " -> " + $Shop.GetMethod('ForRam').Invoke($null,@($h))
foreach($d in $h.Disks){ "Disco " + $d.Model + " (" + $d.Kind + ", " + $d.Health.Interface + ", " + $d.Health.Transfer + ") -> " + $Shop.GetMethod('ForDisk').Invoke($null,@($d)) }

# 2) Casos simulados
function Ram($t,$f,$gb){ $x=[Activator]::CreateInstance($Hw,$true); $x.RamType=$t; $x.RamForm=$f; $x.RamTotal=[long]$gb*1GB; "  RAM $t $f $gb GB -> " + $Shop.GetMethod('ForRam').Invoke($null,@($x)) }
Ram 'DDR3' 'SODIMM' 4; Ram 'DDR3' 'DIMM' 4; Ram 'DDR4' 'SODIMM' 4; Ram 'DDR4' 'SODIMM' 8; Ram 'DDR4' 'DIMM' 16; Ram 'DDR5' 'DIMM' 8; Ram 'DDR5' 'SODIMM' 4; Ram 'LPDDR4' 'SODIMM' 8; Ram 'DDR4' '' 8
function Disk($k,$iface,$tr,$gb){ $x=[Activator]::CreateInstance($Dk,$true); $x.Kind=$k; $x.Size=[long]$gb*1000000000; $hh=[Activator]::CreateInstance($DH,$true); $hh.Interface=$iface; $hh.Transfer=$tr; $x.Health=$hh; "  Disco $k $iface '$tr' $gb GB -> " + $Shop.GetMethod('ForDisk').Invoke($null,@($x)) }
Disk 'HD' 'Serial ATA' '' 500; Disk 'SSD' 'Serial ATA' '' 240; Disk 'SSD NVMe' 'NVM Express' 'PCIe 3.0 x4 | PCIe 3.0 x4' 256; Disk 'SSD NVMe' 'NVM Express' 'PCIe 4.0 x4 | PCIe 4.0 x4' 512; Disk 'SSD NVMe' 'NVM Express' 'PCIe 3.0 x4 | PCIe 4.0 x4' 1000; Disk 'USB' 'USB' '' 500

# 3) Tela: recomendações simuladas (RAM DDR4 SO-DIMM 16 GB e SSD SATA 480 GB)
[Windows.Forms.Application]::EnableVisualStyles()
function Wait($ms){ $end=(Get-Date).AddMilliseconds($ms); while((Get-Date) -lt $end){[Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 20} }
$f=[Activator]::CreateInstance($MF,$true); $f.StartPosition='Manual'; $f.Location=New-Object Drawing.Point 40,40; $f.Size=New-Object Drawing.Size 1196,860; $f.TopMost=$true; $f.Show()
$MF.GetMethod('StartMode',$bf).Invoke($f,@('Verification')); Wait 9000
$MF.GetMethod('ShowPage',$bf).Invoke($f,@('info')); Wait 1500
$page=$MF.GetField('pages',$bf).GetValue($f)['info']
$Adv=$asm.GetType('ManagerIA.Advice'); $lt=[Type]::GetType('System.Collections.Generic.List`1').MakeGenericType($Adv); $list=[Activator]::CreateInstance($lt)
function A($lv,$area,$shop,$text){ $a=[Activator]::CreateInstance($Adv,$true); $a.Level=$lv; $a.Area=$area; $a.Shop=$shop; $a.Text=$text; $list.Add($a) }
A 2 'Memória' 'ram-ddr4-sodimm-16gb' 'Memória RAM com uso alto (91% de 8 GB). Recomendado upgrade para 16 GB. Há 1 slot(s) livre(s): dá para adicionar um pente.'
A 1 'Disco' 'ssd-sata-480gb' 'O Windows está num HD (disco mecânico). Trocar por um SSD deixa a máquina muito mais rápida.'
A 1 'Disco' 'ssd-sata-480gb' 'Disco C: com 84% usado (30 GB livres).'
A 0 'Processador' '' 'Processador sem alertas.'
$page.GetType().GetMethod('ShowAdvice',$bf).Invoke($page,@($list,$false)); Wait 800
# rola até o cartão de recomendações
$grid=$page.GetType().GetField('grid',$bf).GetValue($page); $card=$grid.GetControlFromPosition(0,2)
$sc=$card; while($sc -ne $null -and -not $sc.AutoScroll){ $sc=$sc.Parent }; if($sc){ $sc.ScrollControlIntoView($card) }; Wait 600
[W]::SetForegroundWindow($f.Handle) | Out-Null; Wait 400
$b=New-Object Drawing.Bitmap $f.Width,$f.Height; $g=[Drawing.Graphics]::FromImage($b); $g.CopyFromScreen($f.Location,[Drawing.Point]::Empty,$f.Size); $g.Dispose(); $b.Save("$root\prototipo\telas\afiliados-$($args[1]).png"); $b.Dispose()
$f.Close()
