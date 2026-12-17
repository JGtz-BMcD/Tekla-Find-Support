param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$sdk = '1.0.2365.46'
$cache = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'dist\deps')
$package = Join-Path $cache.FullName "webview2.$sdk.nupkg"
if (!(Test-Path -LiteralPath $package)) {
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$sdk/microsoft.web.webview2.$sdk.nupkg" -OutFile $package
}
if ((Get-FileHash -LiteralPath $package).Hash -ne '1B0146D842344B8462520FB38AD8EFF46E52031C19B955376C227BEC619FAEFD') {
    throw 'Unexpected Microsoft WebView2 SDK package checksum.'
}
$null = New-Item -ItemType Directory -Force $Destination
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($package)
try {
    foreach ($entry in @('lib/net45/Microsoft.Web.WebView2.Core.dll','lib/net45/Microsoft.Web.WebView2.WinForms.dll','runtimes/win-x64/native/WebView2Loader.dll','LICENSE.txt')) {
        $target = Join-Path $Destination ([IO.Path]::GetFileName($entry))
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry($entry), $target, $true)
    }
} finally { $archive.Dispose() }
$refs = @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll') | ForEach-Object { '/reference:'+(Join-Path $Destination $_) }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /target:winexe /optimize+ ('/out:'+(Join-Path $Destination 'WorkbookReader.exe')) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll @refs (Join-Path $PSScriptRoot 'sharepoint\WorkbookReader.cs')
if ($LASTEXITCODE) { throw 'SharePoint workbook reader compilation failed.' }
