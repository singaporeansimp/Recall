# Run on a trusted Windows build machine with the Windows SDK and Velopack CLI installed.
param(
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$Thumbprint,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version
)
$ErrorActionPreference = 'Stop'
$certificate = Get-Item "Cert:\CurrentUser\My\$Thumbprint"
if (!$certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date)) { throw 'A valid signing identity is required.' }
Get-Command signtool.exe, dotnet, vpk | Out-Null
Push-Location "$PSScriptRoot/.."
try {
    $out = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
    dotnet test tests -c Release
    if ($LASTEXITCODE) { throw 'Tests failed.' }
    dotnet publish src -c Release -r win-x64 --self-contained true "-p:Version=$Version" -o $out
    if ($LASTEXITCODE) { throw 'Build failed.' }
    Copy-Item LICENSE "$out/LICENSE.txt"
    $sign = "signtool.exe sign /sha1 $Thumbprint /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 {{file}}"
    vpk pack --packId Recall --packVersion $Version --packDir $out --mainExe Recall.exe --icon src/icon.ico --signTemplate $sign --signParallel 1
    if ($LASTEXITCODE) { throw 'Packaging failed.' }
    $signature = Get-AuthenticodeSignature 'Releases/Recall-win-Setup.exe'
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint) { throw 'Unexpected setup signature.' }
} finally {
    Pop-Location
}
