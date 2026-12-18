[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\artifacts'),
    [switch] $NoRestore
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\ContextMenuX\ContextMenuX.csproj'
$root = [IO.Path]::GetFullPath($OutputDirectory)
$portable = Join-Path $root ('portable-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $portable | Out-Null
$arguments = @('publish', $project, '-c', 'Release', '-p:PublishProfile=Portable-win-x64',
    '-p:DebugSymbols=false', '-p:DebugType=None', '-o', $portable, '--nologo')
if ($NoRestore) { $arguments += '--no-restore' }
& dotnet @arguments
if ($LASTEXITCODE) { throw "Portable publish failed ($LASTEXITCODE)." }

foreach ($required in 'ContextMenuX.exe', 'ContextMenuX.dll', 'ContextMenuX.ShellLauncher.exe',
    'ContextMenuX.ShellLauncher.dll', 'coreclr.dll', 'Config\Languages\zh-CN.ini', 'LICENSE') {
    if (!(Test-Path -LiteralPath (Join-Path $portable $required) -PathType Leaf)) { throw "Missing file $required." }
}
$files = Get-ChildItem -LiteralPath $portable -Recurse -Force -File | Sort-Object FullName
$hashes = @{}
$manifest = foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($portable, $file.FullName).Replace('\', '/')
    $hashes[$relative] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    "$($hashes[$relative])  $relative"
}
$manifestPath = Join-Path $portable 'SHA256SUMS.txt'
$manifest | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
$hashes['SHA256SUMS.txt'] = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
$version = (Get-Item -LiteralPath (Join-Path $portable 'ContextMenuX.dll')).VersionInfo.ProductVersion
$zip = Join-Path $root "ContextMenuX-$version-win-x64.zip"
if (Test-Path -LiteralPath $zip) { throw "Archive already exists. Select a new output directory. $zip" }
[IO.Compression.ZipFile]::CreateFromDirectory($portable, $zip)
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($entry in $archive.Entries) {
        if (!$entry.Name) { continue }
        $name = $entry.FullName.Replace('\', '/')
        $stream = $entry.Open()
        try { $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if (!$hashes.ContainsKey($name) -or $hashes[$name] -ne $digest) { throw "Unexpected ZIP content $name." }
        $hashes.Remove($name)
    }
    if ($hashes.Count) { throw 'Incomplete portable archive.' }
} finally { $archive.Dispose() }
Get-FileHash -LiteralPath $zip -Algorithm SHA256
