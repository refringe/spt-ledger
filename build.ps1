$ErrorActionPreference = 'Stop'

$ScriptDir = $PSScriptRoot
$ClientDir = Join-Path $ScriptDir 'Client'
$StagingDir = Join-Path $ScriptDir 'build'

# Parse GUIDs and versions from source files
$ClientSource = Get-Content (Join-Path $ClientDir 'LedgerPlugin.cs') -Raw
$ServerSource = Get-Content (Join-Path $ScriptDir 'Ledger.cs') -Raw

if ($ClientSource -match 'BepInPlugin\("([^"]+)",\s*"[^"]+",\s*"([^"]+)"\)') {
    $ClientGuid = $Matches[1]
    $ClientVersion = $Matches[2]
} else {
    throw 'Failed to parse BepInPlugin attribute from Client/LedgerPlugin.cs'
}

if ($ServerSource -match 'ModGuid\s*\{[^}]*\}\s*=\s*"([^"]+)"') {
    $ServerGuid = $Matches[1]
} else {
    throw 'Failed to parse ModGuid from Ledger.cs'
}

if ($ServerSource -match 'Version\s*\{[^}]*\}\s*=\s*new\("([^"]+)"\)') {
    $ServerVersion = $Matches[1]
} else {
    throw 'Failed to parse Version from Ledger.cs'
}

# Validate GUIDs and versions match
$errors = @()
if ($ClientGuid -ne $ServerGuid) {
    $errors += "GUID mismatch: Client='$ClientGuid' Server='$ServerGuid'"
}
if ($ClientVersion -ne $ServerVersion) {
    $errors += "Version mismatch: Client='$ClientVersion' Server='$ServerVersion'"
}
if ($errors.Count -gt 0) {
    throw ($errors -join "`n")
}

$Version = $ClientVersion
$ZipName = "Ledger-${Version}.zip"
$ZipPath = Join-Path $ScriptDir $ZipName
$ClientStaging = Join-Path $StagingDir 'BepInEx\plugins\Refringe-Ledger'
$ServerStaging = Join-Path $StagingDir 'SPT_Runtime\user\mods\Refringe-Ledger'

Write-Host "Building Ledger v${Version}..."

# Build both projects in Release configuration
Write-Host 'Building Client...'
dotnet build $ClientDir -c Release -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Client build failed' }

Write-Host 'Building Server...'
dotnet build (Join-Path $ScriptDir 'Ledger.csproj') -c Release -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Server build failed' }

# Clean and create staging directory
if (Test-Path $StagingDir) { Remove-Item $StagingDir -Recurse -Force }
New-Item -ItemType Directory -Path $ClientStaging -Force | Out-Null
New-Item -ItemType Directory -Path $ServerStaging -Force | Out-Null

# Copy DLLs to staging
Copy-Item (Join-Path $ClientDir 'bin\Release\Ledger.dll') (Join-Path $ClientStaging 'Ledger.dll')
Copy-Item (Join-Path $ScriptDir 'bin\Release\Ledger.dll') (Join-Path $ServerStaging 'Ledger.dll')
Copy-Item (Join-Path $ScriptDir 'config.json') (Join-Path $ServerStaging 'config.json')
Copy-Item (Join-Path $ScriptDir 'wwwroot') (Join-Path $ServerStaging 'wwwroot') -Recurse
Copy-Item (Join-Path $ScriptDir 'data') (Join-Path $ServerStaging 'data') -Recurse

# Create zip
if (Test-Path $ZipPath) { Remove-Item $ZipPath -Force }
Compress-Archive -Path (Join-Path $StagingDir 'BepInEx'), (Join-Path $StagingDir 'SPT_Runtime') `
                 -DestinationPath $ZipPath

# Clean up staging
Remove-Item $StagingDir -Recurse -Force

Write-Host "Created $ZipName"
