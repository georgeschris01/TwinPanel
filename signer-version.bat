@echo off
rem TwinPanel : outil de l auteur (mises a jour signees). La phrase secrete est tapee ici, jamais enregistree.
chcp 65001 >nul
cd /d "%~dp0"
dotnet run --project tools\TwinPanel.ReleaseSigner -- signer .
pause
