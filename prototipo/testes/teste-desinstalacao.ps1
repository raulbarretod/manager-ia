# Testa a regra de segurança da desinstalação (Uninstaller.UnsafeCommand) direto no exe compilado.
# Uso (Windows PowerShell 5.1): powershell -ExecutionPolicy Bypass -File .\prototipo\testes\teste-desinstalacao.ps1 [caminho do exe]
param([string]$Exe = (Join-Path $PSScriptRoot '..\..\bin\ManagerIA.exe'))
$asm = [Reflection.Assembly]::LoadFrom($Exe)
$appT = $asm.GetType('ManagerIA.InstalledApp')
$m = $asm.GetType('ManagerIA.Uninstaller').GetMethod('UnsafeCommand', [Reflection.BindingFlags]'NonPublic,Static')

function Testar([string]$nome, [string]$root, [string]$exe, [bool]$esperaBloquear, [switch]$MesmoSemArquivo) {
    if (-not $MesmoSemArquivo -and -not (Test-Path $exe)) { "PULADO  $nome (não existe: $exe)"; return }
    $a = [Activator]::CreateInstance($appT); $appT.GetField('RootName').SetValue($a, $root)
    $r = $m.Invoke($null, [object[]]@($a, [string]$exe))
    $bloqueou = $r -ne $null
    $ok = if ($bloqueou -eq $esperaBloquear) { 'OK    ' } else { 'FALHOU' }
    "$ok  $nome -> " + $(if ($bloqueou) { 'bloqueado' } else { 'permitido' })
}

$tmpExe = Join-Path $env:TEMP 'teste-desinstalador.exe'
Copy-Item "$env:WINDIR\System32\whoami.exe" $tmpExe -Force
$pf = Get-ChildItem "$env:ProgramFiles\Windows Defender\MpCmdRun.exe", "$env:ProgramFiles\*\unins*.exe", "$env:ProgramFiles\*\uninst*.exe" -ErrorAction SilentlyContinue | Select -First 1

Testar 'Usuário: cmd.exe (pasta do Windows)'           'HKU'    "$env:WINDIR\System32\cmd.exe" $true
Testar 'Usuário: powershell.exe (pasta do Windows)'    'HKU'    "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" $true
Testar 'Usuário: msiexec.exe sem código MSI'           'HKU'    "$env:WINDIR\System32\msiexec.exe" $true
Testar 'Usuário: exe comum da pasta do Windows'        'HKU'    "$env:WINDIR\System32\whoami.exe" $true
Testar 'Usuário: exe em pasta do usuário (%TEMP%)'     'HKU'    $tmpExe $true
Testar 'Usuário: pwsh.exe em Arquivos de Programas'    'HKU'    "$env:ProgramFiles\PowerShell\7\pwsh.exe" $true
Testar 'Usuário: bash.exe em Arquivos de Programas'    'HKU'    "$env:ProgramFiles\Git\bin\bash.exe" $true
if ($pf) { Testar "Usuário: desinstalador em Arquivos de Programas ($($pf.Name))" 'HKU' $pf.FullName $false }
Testar 'Máquina (HKLM): cmd.exe continua aceito'       'HKLM64' "$env:WINDIR\System32\cmd.exe" $false
Testar 'Caminho inexistente é recusado'                'HKLM64' 'C:\nao\existe.exe' $true -MesmoSemArquivo
Remove-Item $tmpExe -Force
