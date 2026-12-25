Push-Location $PSScriptRoot
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /optimize+ /win32icon:Flow.ico /out:Flow.exe Flow.cs Interface.cs Models.cs Release.cs
$code=$LASTEXITCODE
Pop-Location
if($code -ne 0){throw "Flow compilation failed"}
