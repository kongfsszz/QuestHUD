param([string]$Output = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath "$fx\csc.exe")) { $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$cc = Join-Path $fx 'csc.exe'
[void][IO.Directory]::CreateDirectory($Output)
$common = '/nologo','/optimize+','/codepage:65001','/r:System.Web.Extensions.dll','/warn:4'
Push-Location $PSScriptRoot
try {
    & $cc @common /target:exe "/out:$Output\quest.exe" src\Store.cs src\Cli.cs
    if ($LASTEXITCODE) { throw "quest build failed" }
    $ui = Get-ChildItem -LiteralPath .\src -Filter '*.cs' | Where-Object { $_.Name -ne 'Cli.cs' } | ForEach-Object { $_.FullName }
    $opts = '/target:winexe',"/out:$Output\QuestHUD.exe", "/lib:$fx\WPF", '/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll'
    $opts += '/resource:src\Vellum.png,Vellum.png','/resource:src\Quill.png,Quill.png','/win32icon:src\Quill.ico','/r:System.Drawing.dll,System.Windows.Forms.dll'
    & $cc @common @opts @ui
    if ($LASTEXITCODE) { throw "QuestHUD build failed" }
} finally { Pop-Location }
