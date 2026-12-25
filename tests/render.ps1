param([switch]$Notices)
$ErrorActionPreference='Stop'
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    [void][IO.Directory]::CreateDirectory((Join-Path (Get-Location) 'build'))
    $ui = Get-ChildItem -LiteralPath .\src -Filter '*.cs' | Where-Object { $_.Name -ne 'Cli.cs' } | ForEach-Object { $_.FullName }
    & "$fx\csc.exe" /nologo /optimize+ /codepage:65001 /r:System.Web.Extensions.dll,System.Drawing.dll,System.Windows.Forms.dll /resource:src\Vellum.png,Vellum.png /resource:src\Quill.png,Quill.png /out:build\render.exe /main:QuestHud.Hud "/lib:$fx\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll @ui tests\HudRender.cs
    if($LASTEXITCODE){throw 'Compile failed'}
    if($Notices){ & .\build\render.exe --notices } else { & .\build\render.exe }
    if($LASTEXITCODE){throw 'UI tests failed'}
} finally { Pop-Location }
