param([string]$TeklaBin=(Join-Path $env:ProgramFiles 'Tekla Structures\2024.0\bin'))
$ErrorActionPreference='Stop'
$out=Join-Path $PSScriptRoot 'bin'
$null=New-Item -ItemType Directory -Force $out
$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System','System.Core','System.Xaml','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Xml','System.Xml.Linq','System.Net.Http','System.IO.Compression','Microsoft.CSharp','netstandard') | ForEach-Object {"/reference:$(Join-Path $fx ($_+'.dll'))"}
$refs+=@('WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration') | ForEach-Object {"/reference:$(Join-Path $fx ('WPF\'+$_+'.dll'))"}
$refs+=@('Fusion','Tekla.Structures','Tekla.Structures.Model') | ForEach-Object {"/reference:$(Join-Path $TeklaBin ($_+'.dll'))"}
$version=(Get-Content (Join-Path $PSScriptRoot VERSION) -Raw).Trim()
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected a three-part version.'}
$info=Join-Path $out 'Version.cs'
"[assembly:System.Reflection.AssemblyVersion(`"$version.0`")] [assembly:System.Reflection.AssemblyFileVersion(`"$version.0`")]" | Set-Content $info
$sources=(Get-ChildItem (Join-Path $PSScriptRoot src) -Filter '*.cs').FullName
& (Join-Path $fx csc.exe) /nologo /codepage:65001 /target:library /platform:x64 /optimize+ ('/out:'+(Join-Path $out 'FindSupportFeature.dll')) @refs $info @sources
if($LASTEXITCODE){throw 'Pane compilation failed.'}
& (Join-Path $PSScriptRoot 'Build-SharePointReader.ps1') -Destination (Join-Path $out 'SharePoint')
$macros=@{FindSupport='Find';SectionHere='Pick';LargerBox='Larger';SmallerBox='Smaller';ClearBox='Clear'}
$template=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ribbon\SupplementalSteelFindSupport.cs'))
foreach($item in $macros.GetEnumerator()){
 $file=Join-Path $out ('SupplementalSteel'+$item.Key+'.cs')
 [IO.File]::WriteAllText($file,$template.Replace('string action="Find";',('string action="'+$item.Value+'";')))
}
Write-Output "Built Find Support $version."
