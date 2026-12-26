@echo off
setlocal
cd /d "%~dp0.."

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" goto :nocsc
if not exist obj mkdir obj

"%CSC%" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 ^
  /out:obj\DSH-Mover-Integration.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Management.dll ^
  tests\TestStubDshProcesses.cs tests\IntegrationTest.cs ^
  src\MainForm.cs src\MainForm.Actions.cs src\DshEnvironment.cs src\DataMigrator.cs src\LongPath.cs ^
  src\StateStore.cs src\MoverStorage.cs src\SystemState.cs src\OptionalData.cs src\UiKit.cs src\RestartDialog.cs
if errorlevel 1 exit /b 1

obj\DSH-Mover-Integration.exe
exit /b %errorlevel%

:nocsc
echo .NET Framework 4.x compiler not found: %CSC%
echo Please install .NET Framework 4.8.
exit /b 1
