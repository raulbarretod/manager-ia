# Gera um relatório de exemplo com recomendações de peças. Uso: powershell -File teste-relatorio-links.ps1 <exe> <saida.html>
$asm=[Reflection.Assembly]::LoadFile($args[0])
$bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$asm.GetType('ManagerIA.L').GetField('En').SetValue($null,$false)
$Adv=$asm.GetType('ManagerIA.Advice'); $lt=[Type]::GetType('System.Collections.Generic.List`1').MakeGenericType($Adv); $list=[Activator]::CreateInstance($lt)
function A($lv,$area,$shop,$text){ $a=[Activator]::CreateInstance($Adv,$true); $a.Level=$lv; $a.Area=$area; $a.Shop=$shop; $a.Text=$text; $list.Add($a) }
A 2 'Memória' 'ram-ddr4-sodimm-16gb' 'Memória RAM com uso alto (91% de 8 GB). Recomendado upgrade para 16 GB.'
A 1 'Disco' 'ssd-sata-480gb' 'O Windows está num HD (disco mecânico). Trocar por um SSD deixa a máquina muito mais rápida.'
A 1 'Disco' 'ssd-sata-480gb' 'Disco C: com 84% usado (30 GB livres).'
A 0 'Processador' '' 'Processador sem alertas.'
$S=$asm.GetType('ManagerIA.SessionLog')
$S.GetMethods($bf) | Where-Object { $_.Name -eq 'SetAttention' -and $_.GetParameters().Count -eq 1 } | ForEach-Object { $p = New-Object object[] 1; $p[0]=$list.PSObject.BaseObject; $_.Invoke($null,$p) }
$u=$asm.GetType('ManagerIA.UserContext').GetMethod('Get',[type[]]@()).Invoke($null,@())
$html=$S.GetMethod('Html').Invoke($null,@($u))
[IO.File]::WriteAllText($args[1],$html,(New-Object Text.UTF8Encoding $true))
"links no relatório: " + ([regex]::Matches($html,'<a href="https://meli\.la/')).Count
