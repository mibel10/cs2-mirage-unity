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
if ($config.executable -cne 'CS2Tactical.exe') { throw 'Settings.json nao aponta para CS2Tactical.exe.' }
foreach ($idField in 'productid', 'sandboxid', 'deploymentid') {
    $idValue = $config.$idField
    if (($idValue -isnot [string]) -or ($idValue -cnotmatch '^[a-zA-Z0-9-]{8,128}$') -or ($idValue -match '(?i)your|replace|example|placeholder')) {
        throw "Campo $idField do Settings.json invalido."
    }
}
$product = $config.productid
$signature = Get-AuthenticodeSignature -LiteralPath $installer
$signer = $signature.SignerCertificate
# Anchored at the start of the DN: a substring anywhere in the subject is not enough.
$subjectOk = ($null -ne $signer) -and ($signer.Subject -match '^CN=(Epic Games, Inc\.|Epic Games|EasyAntiCheat Oy|EasyAntiCheat)(,|$)')
$ekuOids = @()
if ($null -ne $signer) { $ekuOids = @($signer.EnhancedKeyUsageList | ForEach-Object { $_.Value }) }
$ekuOk = $ekuOids -contains '1.3.6.1.5.5.7.3.3' # code signing
$expectedThumbprint = ($env:MIRAGE_EAC_EXPECTED_THUMBPRINT -replace '[\s:]', '').ToUpperInvariant()
$thumbprintOk = [string]::IsNullOrEmpty($expectedThumbprint) -or (($null -ne $signer) -and ($signer.Thumbprint -ceq $expectedThumbprint))
if ($signature.Status -ne 'Valid' -or -not $subjectOk -or -not $ekuOk -or -not $thumbprintOk) {
    throw 'Nao foi possivel validar a assinatura oficial do instalador EAC.'
}
$process = Start-Process -FilePath $installer -ArgumentList 'install', $product -WorkingDirectory $PSScriptRoot -Wait -PassThru
if ($process.ExitCode -ne 0) { throw "O instalador oficial retornou codigo $($process.ExitCode)." }
Write-Host 'Servico EAC instalado. Abra o launcher e escolha Jogar protegido (EAC).'
