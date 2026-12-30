@echo off
setlocal DisableDelayedExpansion
set "updater=%~dp0Update-Enhanced.ps1"
set "shell=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not exist "%shell%" (
    echo PowerShell 7.4 or newer is required in Program Files\PowerShell\7.
    echo See MULAI-DI-SINI.txt for manual updates.
    pause
    exit /b 1
)
cd /d "%~dp0.." || (
    echo Cannot open the parent folder. Use a local, writable installation.
    pause
    exit /b 1
)
rem Read the whole block before the updater moves this directory.
(
    echo Checking for a stable BrimDeck Enhanced release...
    "%shell%" -NoLogo -NoProfile -NonInteractive -File "%updater%"
    if errorlevel 1 (
        echo Update failed. Review the error above and see MULAI-DI-SINI.txt.
        pause
        exit /b 1
    )
    pause
    exit /b 0
)
