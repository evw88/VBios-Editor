# vBIOS Editor

**Powered by Raid Argoub** — Windows desktop tool for GPU firmware engineering.

## Features

- **Backup & Flash** — Save and write vBIOS ROMs for NVIDIA and AMD GPUs
- **Analyze** — Inspect ROM files (vendor, architecture, checksum, protection)
- **Compare** — Side-by-side ROM comparison with diff export
- **Edit** — Modify power limits, P-states (clocks), voltages, and thermals
- **Hex Editor** — Raw ROM byte editing with live hex dump
- **GPU Detection** — Auto-detect installed GPUs with updatable device database
- **Auto-Confirm** — Flash tools auto-answer all prompts (no manual Y/N clicks)

## Requirements

- Windows 10/11
- .NET 10 Runtime
- Administrator privileges (for GPU access)

## Build

```bash
dotnet build -c Release
```

## Usage

1. Run `colats.exe` as Administrator
2. Navigate to **vBIOS Editor** in the sidebar
3. Click **Open ROM** to load a `.rom` or `.bin` file
4. Edit power, clocks, voltages, or hex values
5. Click **Save As** to export the modified ROM

## Project Structure

```
├── Views/              XAML UI files
├── ViewModels/         MVVM ViewModels
├── Services/           Backend services (flash, backup, analysis)
├── Models/             Data models
├── Tools/              Flash utilities (nvflash, amdvbflash)
└── Data/               GPU device ID database
```

## License

MIT
