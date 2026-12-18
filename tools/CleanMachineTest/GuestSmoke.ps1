param(
    [Parameter(Mandatory)][ValidateSet('Stage','Launch','Stop')][string]$Mode,
    [Parameter(Mandatory)][guid]$TestId,
    [guid]$AttemptId = [guid]::Empty,
    [switch]$ResumePrelaunch,
    [string]$ExpectedWindowTitle,
    [string]$PackagePath = 'C:\vm-test\ContextMenuX-net10.zip',
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedPackageHash,
    [string]$GuestRoot = 'C:\vm-test\ContextMenuX-net10-clean',
    [string]$ReceiptPath = 'C:\vm-test\ContextMenuX-net10-receipt.json'
)

$ErrorActionPreference = 'Stop'
$stagingRoot = [IO.Path]::GetFullPath('C:\vm-test\')
$GuestRoot = [IO.Path]::GetFullPath($GuestRoot)
$ReceiptPath = [IO.Path]::GetFullPath($ReceiptPath)
if((-not $GuestRoot.StartsWith($stagingRoot, [StringComparison]::OrdinalIgnoreCase)) -or
    (-not $ReceiptPath.StartsWith($stagingRoot, [StringComparison]::OrdinalIgnoreCase))) {
    throw 'Test outputs must stay in C:\vm-test.'
}
$appRoot = [IO.Path]::GetFullPath((Join-Path $GuestRoot 'app'))
$appExe = Join-Path $appRoot 'ContextMenuX.exe'

if($Mode -eq 'Stop') {
    $receipt = Get-Content -LiteralPath $ReceiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if($receipt.testId -ne $TestId.ToString() -or $receipt.applicationPath -ne $appExe) {
        throw 'Receipt does not belong to this test.'
    }
    $appProcess = Get-Process -Id $receipt.processId -ErrorAction SilentlyContinue
    $stopResult = 'already-exited'
    if($appProcess) {
        if(-not [string]::Equals($appProcess.MainModule.FileName, $appExe, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'PID no longer belongs to the test application.'
        }
        $null = $appProcess.CloseMainWindow()
        if(-not $appProcess.WaitForExit(10000)) {
            $appProcess.Kill()
            $appProcess.WaitForExit(5000) | Out-Null
            $stopResult = 'forced-stop'
        } else { $stopResult = 'closed-window' }
    }
    $receipt | Add-Member -NotePropertyName stopResult -NotePropertyValue $stopResult -Force
    if($appProcess -and $appProcess.HasExited) {
        $receipt | Add-Member -NotePropertyName applicationExitCode -NotePropertyValue $appProcess.ExitCode -Force
    }
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $ReceiptPath -Encoding UTF8
    return
}

$result = [ordered]@{
    schemaVersion = 1; testId = $TestId.ToString(); attemptId = $AttemptId.ToString(); success = $false
    stage = 'preflight'; os = [Environment]::OSVersion.VersionString
    globalRuntimeDirectories = @(); packageSha256 = $null; verifiedFiles = 0
    applicationPath = $appExe; processId = $null; mainWindowHandle = $null
    mainWindowTitle = $null; applicationExitCode = $null; error = $null
}
try {
    $reuseStaging = Test-Path -LiteralPath $appRoot
    if($reuseStaging) {
        if(-not $ResumePrelaunch) { throw 'Application staging already exists; do not repeat an uncertain run.' }
        $previous = Get-Content -LiteralPath $ReceiptPath -Raw -Encoding UTF8 | ConvertFrom-Json
        if($previous.testId -ne $TestId.ToString() -or $previous.success -or
            $previous.stage -ne 'extract' -or $null -ne $previous.processId -or
            $previous.applicationPath -ne $appExe -or $previous.packageSha256 -ne $ExpectedPackageHash) {
            throw 'Staging can only be reused after a verified same-test failure before application launch.'
        }
    }
    if(-not $ExpectedPackageHash) { throw 'Expected package hash is required.' }
    if($Mode -eq 'Launch' -and -not $ExpectedWindowTitle) { throw 'Expected localized window title is required for a launch verdict.' }
    $runtimeDirectories = @($env:ProgramFiles, ${env:ProgramFiles(x86)}) |
        Where-Object { $_ } | ForEach-Object { Join-Path $_ 'dotnet\shared' } |
        Where-Object { Test-Path -LiteralPath $_ }
    $result.globalRuntimeDirectories = @($runtimeDirectories)
    if($runtimeDirectories -or (Get-Command dotnet.exe -ErrorAction SilentlyContinue)) {
        throw 'Global .NET is present; this is not the requested clean-runtime baseline.'
    }
    $result.packageSha256 = (Get-FileHash -LiteralPath $PackagePath -Algorithm SHA256).Hash
    if($result.packageSha256 -ne $ExpectedPackageHash) { throw 'Payload checksum differs.' }
    $result.stage = 'extract'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if(-not $reuseStaging) { [IO.Compression.ZipFile]::ExtractToDirectory($PackagePath, $appRoot) }
    $manifest = Join-Path $appRoot 'SHA256SUMS.txt'
    if(-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
        throw 'The ZIP is missing SHA256SUMS.txt. Rebuild it with tools/Publish-Portable.ps1.'
    }
    $verified = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($line in Get-Content -LiteralPath $manifest -Encoding UTF8) {
        if($line -notmatch '^([a-fA-F0-9]{64})  (.+)$') { throw 'Invalid payload manifest entry.' }
        $expected = $Matches[1]
        $file = [IO.Path]::GetFullPath((Join-Path $appRoot $Matches[2]))
        if(-not $file.StartsWith($appRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Payload manifest path escapes application directory.'
        }
        if(-not $verified.Add($file)) { throw 'Duplicate payload manifest entry.' }
        if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {
            throw 'Published file checksum differs.'
        }
        $result.verifiedFiles++
    }
    if(-not $verified.Contains($appExe)) { throw 'Application missing from payload manifest.' }
    # Avoid network tasks and use only the portable copy's configuration.
    "[General]`r`nLanguage=zh-CN`r`nUpdateFrequency=-1`r`nWinXSortable=0`r`n" |
        Set-Content -LiteralPath (Join-Path $appRoot 'Config\Config.ini') -Encoding Unicode
    if($Mode -eq 'Stage') {
        $result.stage = 'staged-only'
        $result.success = $true
        return
    }
    $result.stage = 'launch'
    $appProcess = Start-Process -FilePath $appExe -WorkingDirectory $appRoot -PassThru
    $result.processId = $appProcess.Id
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        Start-Sleep -Milliseconds 500
        $appProcess.Refresh()
        if($appProcess.HasExited) {
            $result.applicationExitCode = $appProcess.ExitCode
            throw 'Application exited before its main window was ready.'
        }
    } until(($appProcess.MainWindowHandle -ne 0 -and $appProcess.MainWindowTitle -eq $ExpectedWindowTitle) -or [DateTime]::UtcNow -gt $deadline)
    if($appProcess.MainWindowHandle -eq 0 -or $appProcess.MainWindowTitle -ne $ExpectedWindowTitle) {
        throw 'A matching main window was not verified; inspect guest screenshot and stop the owned process.'
    }
    $result.mainWindowHandle = $appProcess.MainWindowHandle.ToInt64()
    $result.mainWindowTitle = $appProcess.MainWindowTitle
    $result.stage = 'main-window-ready'
    $result.success = $true
} catch {
    $result.error = $_.Exception.Message
} finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $ReceiptPath -Encoding UTF8
}
# The receipt is the verdict. vmrun's launcher exit code is not the application's exit code.
