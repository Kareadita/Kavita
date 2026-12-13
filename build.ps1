#Requires -Version 7
param([string]$Rid = 'win-x64')

$ErrorActionPreference = 'Stop'

function Assert-ExitCode([string]$Step, [int]$Max = 0) {
    if ($LASTEXITCODE -gt $Max) { throw "$Step failed with exit code $LASTEXITCODE" }
}

$tempConfig = Join-Path ([IO.Path]::GetTempPath()) "kavita-local-release-$PID.yml"
$previousRids = $env:BUILD_SERVER_RIDS

Push-Location $PSScriptRoot
try {
    Push-Location 'UI/Web'
    try {
        npm ci --legacy-peer-deps
        Assert-ExitCode 'npm ci'
        npm run prod
        Assert-ExitCode 'npm run prod'
    }
    finally {
        Pop-Location
    }

    # kavita-releasetools moves dist/browser, which Windows denies while an IDE (WebStorm's tsserver) watches a folder inside it
    robocopy 'UI/Web/dist/browser' 'Kavita.Server/wwwroot' /MIR /R:3 /W:1 /NFL /NDL /NJH /NP
    # robocopy exit codes 1-7 are success
    Assert-ExitCode 'Copying the frontend to wwwroot' -Max 7

    $config = (Get-Content 'local-release.yml' -Raw) -replace '(?m)^BuildFrontend:[ \t]*(\r?)$', "BuildFrontend:`$1`n  Disabled: true`$1"
    if ($config -notmatch '(?m)^BuildFrontend:\s+Disabled: true') { throw 'No BuildFrontend section found in local-release.yml' }
    Set-Content $tempConfig $config -NoNewline

    $env:BUILD_SERVER_RIDS = "Stable=$Rid"
    kavita-releasetools run --config $tempConfig
    Assert-ExitCode 'kavita-releasetools'

    $archive = "_output/kavita-$Rid.tar.gz"
    $extractTo = "_output/$Rid"
    if (Test-Path $extractTo) { Remove-Item $extractTo -Recurse -Force }
    New-Item $extractTo -ItemType Directory | Out-Null
    tar -xzf $archive -C $extractTo
    Assert-ExitCode 'Extracting the archive'

    Write-Host "`nArchive: $((Get-Item $archive).FullName)"
    Write-Host "Folder:  $((Get-Item "$extractTo/Kavita").FullName)"
}
finally {
    $env:BUILD_SERVER_RIDS = $previousRids
    Remove-Item $tempConfig -ErrorAction SilentlyContinue
    Pop-Location
}
