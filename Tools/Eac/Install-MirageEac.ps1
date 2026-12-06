$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Abra o PowerShell como administrador e execute este script novamente.'
}

$settings = Join-Path $PSScriptRoot 'EasyAntiCheat/Settings.json'
$installer = Join-Path $PSScriptRoot 'EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe'
if (-not (Test-Path -LiteralPath $installer -PathType Leaf)) { throw 'Instalador oficial do EAC ausente.' }
$config = Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
$product = $config.productid
if (($product -isnot [string]) -or ($product -cnotmatch '^[a-zA-Z0-9-]{8,128}$')) { throw 'Product ID do EOS invalido.' }
$signature = Get-AuthenticodeSignature -LiteralPath $installer
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(EasyAntiCheat|Epic Games)') {
    throw 'Nao foi possivel validar a assinatura oficial do instalador EAC.'
}
$process = Start-Process -FilePath $installer -ArgumentList 'install', $product -WorkingDirectory $PSScriptRoot -Wait -PassThru
if ($process.ExitCode -ne 0) { throw "O instalador oficial retornou codigo $($process.ExitCode)." }
Write-Host 'Servico EAC instalado. Abra o launcher e escolha Jogar protegido (EAC).'
