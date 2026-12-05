# Contributing to Netorious

Thank you for your interest in contributing to **Netorious**!

## Prerequisites

- Windows 10 or Windows 11
- No external SDKs or packages are required — Netorious builds directly with the `.NET Framework 4.x` C# compiler (`csc.exe`) included with Windows.

## Building Locally

1. Close any running instance of Netorious (**Settings → Exit** or **Tray → Exit**).
2. Run `Build.bat` (or `powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1`).
3. Verify `Netorious.exe` compiles cleanly without warnings or errors.

## Code Guidelines

- Keep `Netorious.cs` compatible with **C# 5** (`csc.exe` from `.NET Framework 4.x`) so anyone on Windows 10/11 can build out of the box without installing Visual Studio or newer .NET SDKs.
- Keep UI operations non-blocking: perform network probing, WMI/IPHelper writes, and disk I/O off the UI thread.
- Keep all code, comments, and documentation in English.
- Test any changes on both Dark and Light Windows themes when touching UI painting or dialogs.

## Pull Requests

1. Fork the repository and create a branch from `main`.
2. Make focused changes and verify `Build.ps1` succeeds.
3. Describe the problem, your fix, and how you tested it in the pull request template.
