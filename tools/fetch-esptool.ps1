<#
.SYNOPSIS
    Puts the pinned esptool.exe and its license into third_party\esptool\ for the build to embed.

.DESCRIPTION
    Downloads Espressif's esptool v5.6.0 Windows release (or uses -ZipPath), checks the zip's
    SHA-256, and extracts only esptool.exe and LICENSE, checking each file's SHA-256 too.
    Source code for esptool: https://github.com/espressif/esptool/tree/v5.6.0 (GPL-2.0-or-later).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\fetch-esptool.ps1
#>
param(
    [string] $ZipPath
)

$ErrorActionPreference = 'Stop'

$Url = 'https://github.com/espressif/esptool/releases/download/v5.6.0/esptool-v5.6.0-windows-amd64.zip'
$ZipSha256 = 'd55a96fbeb97fd4cb05bd93f201e5c8f6518b7bfcde2fc6966fd0190fd891629'
$Files = [ordered]@{
    'esptool.exe' = '7a4fc0b651197d8034dab52db1468ebf5c009d8e754306e59c7de0aa47767914'
    'LICENSE'     = '498d32907f132c2cd7d3ae269f304aed87156293f63e724b83d9f62ed787d55a'
}

$repo = Split-Path -Parent $PSScriptRoot
$target = Join-Path $repo 'third_party\esptool'

function Get-Sha256([string] $path) {
    (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash.ToLowerInvariant()
}

$download = $null
try {
    if (-not $ZipPath) {
        $download = Join-Path ([IO.Path]::GetTempPath()) ("esptool-" + [Guid]::NewGuid().ToString('N') + '.zip')
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        Write-Host "Downloading $Url"
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $Url -OutFile $download -UseBasicParsing
        $ZipPath = $download
    }

    $actual = Get-Sha256 $ZipPath
    if ($actual -ne $ZipSha256) {
        throw "The esptool zip's SHA-256 is $actual, expected $ZipSha256. Not using it."
    }

    New-Item -ItemType Directory -Force -Path $target | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ZipPath).Path)
    try {
        foreach ($name in $Files.Keys) {
            $entry = $zip.Entries | Where-Object { $_.FullName -eq "esptool-windows-amd64/$name" }
            if (-not $entry) { throw "The esptool zip has no esptool-windows-amd64/$name." }
            $out = Join-Path $target $name
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $out, $true)
            $hash = Get-Sha256 $out
            if ($hash -ne $Files[$name]) {
                Remove-Item -LiteralPath $out
                throw "$name has SHA-256 $hash, expected $($Files[$name])."
            }
            Write-Host "OK  $out"
        }
    }
    finally {
        $zip.Dispose()
    }
}
finally {
    if ($download -and (Test-Path -LiteralPath $download)) { Remove-Item -LiteralPath $download }
}
