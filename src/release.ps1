# Збирає все для релізу. Запускається через release.bat у корені проєкту.
param([string]$Game)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Set-Location (Split-Path $PSScriptRoot)

function Run([string]$What, [scriptblock]$Command) {
    Write-Host "`n== $What"
    & $Command
    if ($LASTEXITCODE -ne 0) { Write-Host "`nНе вийшло: $What" -ForegroundColor Red; exit 1 }
}

if (-not $Game) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    $vdf = "$steam\steamapps\libraryfolders.vdf"
    if ($steam -and (Test-Path $vdf)) {
        $Game = Select-String $vdf -Pattern '"path"\s+"(.+)"' |
            ForEach-Object { $_.Matches[0].Groups[1].Value.Replace('\\', '\') + '\steamapps\common\Ratchet & Clank - Rift Apart' } |
            Where-Object { Test-Path "$_\RiftApart.exe" } | Select-Object -First 1
    }
}
if (-not $Game -or -not (Test-Path "$Game\RiftApart.exe")) {
    Write-Host 'Гру не знайдено. Запустіть так: release.bat "тека гри"' -ForegroundColor Red
    exit 1
}

# компонувальник Native AOT шукає Visual Studio через vswhere.exe
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
$release = 'publish\release'
$player = 'publish\rcra-ua'

Run 'LocTool' { dotnet publish src\LocTool -o $release --nologo -v quiet }
Run 'Інсталятор' { dotnet publish src\Installer -o $player --nologo -v quiet }
Run 'Самоперевірка' { & "$release\LocTool.exe" --selftest $Game | Out-Host }
Run 'Мод із translate\uk.csv' { & "$release\LocTool.exe" --build $Game translate\uk.csv en_uk "$player\rcra-ua_en-uk.mod" | Out-Host }
Compress-Archive "$player\UA-Installer.exe", "$player\rcra-ua_en-uk.mod" "$release\rcra-ua.zip" -Force

Write-Host "`nГотово. До релізу на GitHub додайте все з теки $release`:" -ForegroundColor Green
Get-ChildItem $release | ForEach-Object { Write-Host "  $($_.Name)" }
