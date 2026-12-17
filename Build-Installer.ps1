param(
 [string]$MakeNsis='makensis.exe',
 [string]$LocationIndex,
 [string]$TeamSettings,
 [string]$InternalName
)
$ErrorActionPreference='Stop'
$version=(Get-Content (Join-Path $PSScriptRoot VERSION) -Raw).Trim()
$dll=Get-Item (Join-Path $PSScriptRoot 'bin\FindSupportFeature.dll')
if($dll.VersionInfo.FileVersion -ne "$version.0"){throw 'Run Build.ps1 for this version first.'}
$release=Join-Path $PSScriptRoot release
$null=New-Item -ItemType Directory -Force $release
$argsList=@('/V2',"/DVERSION=$version")
$suffix=''
if($InternalName -or $LocationIndex -or $TeamSettings){
 if(!$LocationIndex -or !$TeamSettings -or $InternalName -notmatch '^[A-Za-z0-9_-]+$'){throw 'Specify both profile files and a simple InternalName.'}
 $index=Get-Content -Raw -LiteralPath $LocationIndex | ConvertFrom-Json
 if(!$index.DefaultTeklaModel -or !$index.Members -or $index.Schema -ne 3){throw 'The index needs a target model and indexed members.'}
 $null=Get-Content -Raw -LiteralPath $TeamSettings | ConvertFrom-Json
 $profile=Join-Path $PSScriptRoot 'private'
 $null=New-Item -ItemType Directory -Force $profile
 [IO.File]::WriteAllText((Join-Path $profile 'team-model.txt'),$index.DefaultTeklaModel)
 $argsList+=@('/DINTERNAL',('/DINDEXFILE='+(Resolve-Path $LocationIndex).Path),('/DTEAMFILE='+(Resolve-Path $TeamSettings).Path))
 $suffix="-$InternalName-Internal"
}
$file=Join-Path $release "Find-Support-Tekla2024-$version$suffix.exe"
& $MakeNsis @argsList "/DOUTPUT=$file" (Join-Path $PSScriptRoot 'Installer.nsi')
if($LASTEXITCODE){throw 'Installer compilation failed.'}
Get-Item $file | Select-Object FullName,Length
