# TreeScope Disk Analyzer

TreeScope is a Windows WPF desktop app for finding where disk space is being used. It is inspired by TreeSize-style workflows: pick a drive or folder, scan it, then inspect the folder tree, visual space map, extension totals, and largest files.

## Features

- Drive picker and folder browser
- Async recursive scanning with cancel support
- Folder tree sorted by size
- Optional file display inside the tree
- Treemap-style visual overview
- Extension summary table
- Top 100 largest files table
- Skipped/inaccessible folder count

## Run

```powershell
dotnet run
```

## Build

```powershell
dotnet build
```

## Publish a Windows executable

```powershell
dotnet publish -c Release -r win-x64 --self-contained false
```

The published executable is written under `bin\Release\net8.0-windows\win-x64\publish`.
