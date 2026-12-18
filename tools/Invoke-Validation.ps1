param(
    [ValidateSet('Debug', 'Release')]
    [string[]] $Configuration = @('Debug', 'Release'),

    [string] $OutputDirectory,
    [switch] $Publish
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if ($OutputDirectory) {
    $parent = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
} else {
    $parent = Join-Path $repo '.sandbox-test'
}
$results = Join-Path $parent ('validation-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $results | Out-Null
Write-Output "Validation results: $results"

function Invoke-Dotnet {
    param([string] $Log, [string[]] $Arguments)

    & dotnet @Arguments 2>&1 | Tee-Object -FilePath (Join-Path $results $Log)
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet exited with code $LASTEXITCODE. See $Log."
    }
}

Push-Location -LiteralPath $repo
$originalTimingMode = $env:CONTEXTMENUX_NAV_TIMINGS
try {
    if (!$originalTimingMode) { $env:CONTEXTMENUX_NAV_TIMINGS = 'sidebar' }
    foreach ($config in $Configuration) {
        $migration = Join-Path $results "migration-$config"
        $registry = Join-Path $results "registry-$config"
        $registryOutput = Join-Path $results "registry-results-$config"
        Invoke-Dotnet "solution-$config.log" @('build', 'ContextMenuX.sln', '-c', $config, '--nologo')
        Invoke-Dotnet "migration-build-$config.log" @('build', 'tools/MigrationSmoke/MigrationSmoke.csproj', '-c', $config, '-o', $migration, '--nologo')
        Invoke-Dotnet "registry-build-$config.log" @('build', 'tools/RegistrySafetySmoke/RegistrySafetySmoke.csproj', '-c', $config, '-o', $registry, '--nologo')
        foreach ($language in 'en-US', 'ar-DZ') {
            Invoke-Dotnet "language-$language-$config.log" @((Join-Path $migration 'MigrationSmoke.dll'), "--language=$language")
        }
        Invoke-Dotnet "migration-$config.log" @((Join-Path $migration 'MigrationSmoke.dll'), '--commands', '--ini', '--files', '--directories', '--history')
        Invoke-Dotnet "navigation-$config.log" @((Join-Path $migration 'MigrationSmoke.dll'), '--navigation')
        Invoke-Dotnet "registry-$config.log" @((Join-Path $registry 'RegistrySafetySmoke.dll'), '--classes-view', $registryOutput)

        $registryResult = Get-Content -LiteralPath (Join-Path $registryOutput 'result.json') -Raw | ConvertFrom-Json
        if (!$registryResult.Success) { throw "$config registry checks did not complete." }
        foreach ($path in $registryResult.TestRoot, $registryResult.ClassesViewTestRoot, $registryResult.ClassesView32TestRoot) {
            if (!$path -or (Test-Path -LiteralPath ('Registry::' + $path))) {
                throw "$config registry fixture cleanup could not be verified: $path"
            }
        }
        Write-Output "$config passed $($registryResult.Passed) registry checks. All test roots are absent."
        if ($Publish -and $config -eq 'Release') {
            & (Join-Path $PSScriptRoot 'Publish-Portable.ps1') -OutputDirectory $results
        }
    }
} finally {
    $env:CONTEXTMENUX_NAV_TIMINGS = $originalTimingMode
    Pop-Location
}
