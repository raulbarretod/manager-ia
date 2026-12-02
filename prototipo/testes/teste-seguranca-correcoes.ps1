$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$asm=[Reflection.Assembly]::LoadFile($args[0]); $bf=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
$base="$root\prototipo\testes\seg"; if(Test-Path $base){ cmd /c "rmdir /s /q `"$base`"" }; New-Item -ItemType Directory "$base\vitima\sub" -Force | Out-Null
'a'|Set-Content "$base\vitima\arq1.txt"; 'b'|Set-Content "$base\vitima\sub\arq2.txt"
$FS=$asm.GetType('ManagerIA.FS'); $DR=$asm.GetType('ManagerIA.FS+DelResult')
function Invoke-Limpeza($dir){ $r=[Activator]::CreateInstance($DR); $FS.GetMethod('DeleteContents').Invoke($null,@($dir,$null,$true,$r)); return $r }
# 1) raiz trocada por junção -> não pode apagar nada
cmd /c "mklink /J `"$base\temp-juncao`" `"$base\vitima`"" | Out-Null
$r=Invoke-Limpeza "$base\temp-juncao"; "1. raiz-junção: apagados={0} · vítima intacta={1}" -f $r.Files, ((Test-Path "$base\vitima\arq1.txt") -and (Test-Path "$base\vitima\sub\arq2.txt"))
# 2) pasta real com subpasta-junção -> apaga o que é dela, não segue a junção
New-Item -ItemType Directory "$base\temp-real" | Out-Null; 'x'|Set-Content "$base\temp-real\lixo.tmp"; cmd /c "mklink /J `"$base\temp-real\atalho`" `"$base\vitima`"" | Out-Null
$r=Invoke-Limpeza "$base\temp-real"; "2. subpasta-junção: apagados={0} · lixo apagado={1} · vítima intacta={2}" -f $r.Files, (-not (Test-Path "$base\temp-real\lixo.tmp")), ((Test-Path "$base\vitima\arq1.txt") -and (Test-Path "$base\vitima\sub\arq2.txt"))
# 3) caminho com componente intermediário em junção -> nada
cmd /c "mklink /J `"$base\perfil-juncao`" `"$base`"" | Out-Null
$r=Invoke-Limpeza "$base\perfil-juncao\vitima"; "3. junção no meio do caminho: apagados={0} · vítima intacta={1}" -f $r.Files, ((Test-Path "$base\vitima\arq1.txt"))
# 4) relatório: pasta real aceita, pasta-junção recusada
$SL=$asm.GetType('ManagerIA.SessionLog'); $m=$SL.GetMethod('SafeUserFolder',$bf)
"4. relatório: real={0} · junção={1}" -f $m.Invoke($null,@("$base\vitima",$root)), $m.Invoke($null,@("$base\temp-juncao",$root))
# 5) hash/assinatura dos instaladores embutidos
$SF=$asm.GetType('ManagerIA.SecureFiles')
foreach($n in 'OfficeSetup.exe'){ $f="$base\$n"; $st=$asm.GetManifestResourceStream("ManagerIA.Inst.$n"); $fs=[IO.File]::Create($f); $st.CopyTo($fs); $fs.Close()
  try { $SF.GetMethod('Verify').Invoke($null,@($f,$n)); "5a. $n original: aceito" } catch { "5a. $n original: RECUSADO " + $_.Exception.InnerException.Message }
  $bytes=[IO.File]::ReadAllBytes($f); $bytes[$bytes.Length-1]=$bytes[$bytes.Length-1] -bxor 1; [IO.File]::WriteAllBytes($f,$bytes)
  try { $SF.GetMethod('Verify').Invoke($null,@($f,$n)); "5b. $n alterado: ACEITO (erro)" } catch { "5b. $n alterado: recusado · " + $_.Exception.InnerException.Message } }
# 6) desinstalador do usuário fora de pasta protegida
$IA=$asm.GetType('ManagerIA.InstalledApp'); $U=$asm.GetType('ManagerIA.Uninstaller'); $uc=$U.GetMethod('UnsafeCommand',$bf)
$a=[Activator]::CreateInstance($IA); $a.RootName='HKU'; 'x' | Set-Content "$base\falso.exe"
"6a. HKU + pasta do usuário: " + $uc.Invoke($null,@($a,"$base\falso.exe"))
"6b. HKU + Windows bloqueado: " + ([string]$uc.Invoke($null,@($a,"$env:windir\System32\notepad.exe")) -ne '')
$a.RootName='HKLM64'; "6c. HKLM + pasta do usuário: " + ([string]$uc.Invoke($null,@($a,"$base\falso.exe")) -eq '')
"6d. comando .bat: " + $uc.Invoke($null,@($a,"$base\x.bat"))
# 7) winget
$IN=$asm.GetType('ManagerIA.Installer'); "7. winget encontrado: " + [string]$IN.GetMethod('FindWinget',$bf).Invoke($null,$null)
cmd /c "rmdir `"$base\temp-juncao`" & rmdir `"$base\perfil-juncao`" & rmdir `"$base\temp-real\atalho`"" ; cmd /c "rmdir /s /q `"$base`""

