$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$asm=[Reflection.Assembly]::LoadFile($args[0])
$AP=$asm.GetType('ManagerIA.AdminProfiles'); $P=$asm.GetType('ManagerIA.AdminProfile')
$file="$root\prototipo\testes\perfis-teste.dat"; Remove-Item $file -EA SilentlyContinue
$AP.GetField('PathOverride').SetValue($null,$file)
$sw=[Diagnostics.Stopwatch]::StartNew(); $AP.GetMethod('Create').Invoke($null,@('senhamestre-teste')); "criar: {0} ms" -f $sw.ElapsedMilliseconds
$p=[Activator]::CreateInstance($P); $p.Title='Cliente Exemplo'; $p.User='suporte.ti'; $p.Password='Ex#emplo 123 çã'; $p.NeverExpires=$true
$AP.GetMethod('Put').Invoke($null,@($p))
$AP.GetMethod('Lock').Invoke($null,$null)
"senha errada abre? " + $AP.GetMethod('Unlock').Invoke($null,@('outra-senha'))
$sw.Restart(); "senha certa abre? " + $AP.GetMethod('Unlock').Invoke($null,@('senhamestre-teste')) + (" ({0} ms)" -f $sw.ElapsedMilliseconds)
$all=$AP.GetProperty('All').GetValue($null); foreach($x in $all){ "perfil: {0} · {1} · senha confere: {2} · nunca expira: {3}" -f $x.Title,$x.User,($x.Password -eq 'Ex#emplo 123 çã'),$x.NeverExpires }
$bytes=[IO.File]::ReadAllBytes($file); $txt=[Text.Encoding]::GetEncoding(28591).GetString($bytes)
"arquivo: {0} bytes · senha visível no arquivo? {1} · usuário visível? {2}" -f $bytes.Length, $txt.Contains('Ex#emplo'), $txt.Contains('suporte.ti')
$bytes[30] = $bytes[30] -bxor 1; [IO.File]::WriteAllBytes($file,$bytes); $AP.GetMethod('Lock').Invoke($null,$null)
"arquivo alterado abre? " + $AP.GetMethod('Unlock').Invoke($null,@('senhamestre-teste'))
Remove-Item $file
