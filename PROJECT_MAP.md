# vBIOS Editor — Project Map

**Powered by Raid Argoub** — Windows desktop (Avalonia UI / .NET 10 / MVVM)

---

## Architecture

```
colats.exe (WinExe, Admin required)
├── Program.cs              Entry point, global exception handlers
├── App.axaml / .cs         DI configuration, global styles, theme
├── ViewLocator.cs          ViewModel → View resolution (reflection)
│
├── Models/                 Data models (HW snapshot, detection logs)
├── ViewModels/             MVVM ViewModels (CommunityToolkit.Mvvm)
├── Views/                  XAML Views (Avalonia)
├── Converters/             XAML value converters
├── Services/               Service interfaces + implementations
└── Tools/                  Vendor flashing executables
    ├── nvflash/            NVIDIA flash utility (present)
    └── amdvbflash/         AMD flash utility (MISSING)
```

---

## File Map

### Entry Point
| File | Role |
|------|------|
| `Program.cs` | `[STAThread] Main`, global crash handlers, `BuildAvaloniaApp()` |
| `App.axaml` | Global styles, color palette, converters, Fluent theme |
| `App.axaml.cs` | DI container setup (`ServiceCollection`) |
| `app.manifest` | `requireAdministrator` UAC manifest |

### Views (XAML + Code-Behind)

| View | ViewModel | Purpose | Status |
|------|-----------|---------|--------|
| `MainWindow.axaml` | `MainWindowViewModel` | Shell: nav rail + content area + status bar | ✅ |
| `DashboardView.axaml` | `DashboardViewModel` | Stat cards, system summary, quick actions | ✅ |
| `ConfigurationView.axaml` | `ConfigurationViewModel` | PC hardware scan with expanders + detection log | ✅ |
| `ServicesView.axaml` | `ServicesViewModel` | GPU backup/flash, live console | ✅ |
| `AnalyzeView.axaml` | `AnalyzeViewModel` | ROM file analysis + export | ✅ |
| `CompareView.axaml` | `CompareViewModel` | Side-by-side ROM comparison + export | ✅ |
| `VbiosEditorView.axaml` | `VbiosEditorViewModel` | Legacy ROM inspector (kept for reference) | ⚠️ Deprecated |
| `EditorView.axaml` | `EditorViewModel` | Power/clock/voltage/thermal editing + hex editor | ✅ Active |
| `LogsView.axaml` | `LogsViewModel` | Operation log DataGrid | ✅ |
| `ExportView.axaml` | `ExportViewModel` | — | ❌ Missing |
| `HexView.axaml` | `HexViewModel` | — | ❌ Missing |

### Services

| Interface | Real Impl | Mock Impl | Registered |
|-----------|-----------|-----------|------------|
| `IGpuDiscoveryService` | `WindowsGpuDiscoveryService` | `MockGpuDiscoveryService` | Real |
| `IVbiosBackupService` | `RealNvidiaBackupService` / `RealAmdBackupService` | `NvidiaMockBackupService` / `AmdMockBackupService` | Real |
| `IVbiosFlashService` | `RealNvidiaFlashService` / `RealAmdFlashService` | `NvidiaMockFlashService` / `AmdMockFlashService` | Real |
| `IRomAnalysisService` | `BasicRomAnalysisService` | `NvidiaMockRomAnalysisService` | Real |
| `ICompatibilityService` | — | — | ❌ Not implemented |
| `IVendorBackendResolver` | `VendorBackendResolver` | — | ✅ |
| `IProcessRunner` | `ProcessRunner` | — | ✅ |
| `IBackendAvailabilityService` | `ProcessRunner` | — | ✅ |
| `IOperationLogService` | `GlobalLogService` | — | ✅ |
| `IHashService` | `RealHashService` | `MockHashService` | Real |
| `IHardwareSnapshotService` | `WindowsHardwareSnapshotService` | — | ✅ |
| `IRomLoaderService` | `RomLoaderService` | — | ✅ |
| `IRomProfileDetector` | `RomProfileDetector` | — | ✅ |
| `IVbiosEditorService` | `VbiosEditorService` | — | ✅ |

---

## Data Flow

### GPU Discovery
```
DashboardViewModel / ServicesViewModel
  → IGpuDiscoveryService.DiscoverGpusAsync()
    → WindowsHardwareSnapshotService.CaptureSnapshotAsync()
      → WMI queries (Win32_VideoController, etc.)
      → Returns PcConfigurationSnapshot
```

### ROM Analysis
```
AnalyzeViewModel.BrowseFileAsync()
  → IVendorBackendResolver.GetRomAnalysisService(vendor)
    → BasicRomAnalysisService.AnalyzeRomAsync()
      → IHashService.ComputeSha256Async()
      → IProcessRunner.RunAsync(nvflash --version)
      → Returns RomFileInfo
```

### Backup / Flash
```
ServicesViewModel.StartBackupAsync()
  → IVendorBackendResolver.GetBackupService(vendor)
    → RealNvidiaBackupService / RealAmdBackupService
      → IProcessRunner.RunAsync(nvflash -b / amdvbflash -s)
      → Returns BackupResult
```

### ROM Inspector
```
VbiosEditorViewModel.OpenRomAsync()
  → IVbiosEditorService.OpenAsync()
    → RomLoaderService.LoadAsync()     (reads bytes, SHA-256)
    → RomProfileDetector.Detect()     (0x55AA header, vendor sig, checksum)
  → PopulateMetadata() + RunValidate()
```

---

## Known Issues

### Critical
| # | Issue | File | Fix Status |
|---|-------|------|------------|
| S1 | `AMDVBFlash` tool missing | `Tools\amdvbflash\` (empty) | ⚠️ Needs exe placed |
| S2 | `GetRomAnalysisService` ignores vendor filter | `MockServices.cs:153` | 🔧 Fixed |
| S3 | `BasicRomAnalysisService.SupportedVendor` returns `Unknown` breaks resolver filter | `RealServices.cs:70` | 🔧 Fixed |
| S4 | `AnalyzeViewModel` hardcodes `Vendor.Nvidia` | `AnalyzeViewModel.cs:81` | 🔧 Fixed |
| S5 | `CompareViewModel` hardcodes `Vendor.Nvidia` | `CompareViewModel.cs:137` | 🔧 Fixed |
| S6 | `GetCompatibilityService` throws `NotImplementedException` | `MockServices.cs:155` | 🔧 Fixed |

### Medium
| # | Issue | File | Fix Status |
|---|-------|------|------------|
| S7 | Backup Browse button missing `Command` | `ServicesView.axaml:94` | 🔧 Fixed |
| S8 | Config buttons lack `Command` bindings | `ConfigurationView.axaml:80-97` | 🔧 Fixed |
| S9 | `RealNvidiaBackupService` / `RealAmdBackupService` SHA-256 hash not computed | `RealServices.cs:214,262` | 🔧 Fixed |
| S10 | Stat cards show hardcoded text | `ServicesView.axaml:29,37` | 🔧 Fixed |
| M1 | Missing `ExportView` / `HexView` files | `Views\` | 🔧 Fixed |
| M2 | "Coming Soon" placeholder removed from Services page | `ServicesView.axaml` | 🔧 Fixed |
| M3 | Power table parsing rewritten for both NVIDIA and AMD | `VbiosEditorServices.cs` | 🔧 Fixed |
| M4 | Auto-confirm Y prompts (stdin piping + `-y` flag) | `ProcessRunner.cs`, `RealServices.cs` | 🔧 Fixed |

### UI Polish
| # | Issue | File | Fix Status |
|---|-------|------|------------|
| P1 | Root margins inconsistent (some use `20`, baseline is `28,24,28,24`) | Multiple views | 🔧 Fixed |
| P2 | Ad-hoc padding overrides on cards (e.g., `Padding="22"`, `Padding="24"`) | Multiple views | 🔧 Fixed |
| P3 | Navigation pane starts collapsed | `MainWindowViewModel.cs:13` | 🔧 Fixed |
| P4 | Config View Copy/Export/View buttons no commands | `ConfigurationView.axaml` | 🔧 Fixed |
| P5 | App renamed to "vBIOS Editor" with "Powered by Raid Argoub" | `MainWindow.axaml` | 🔧 Fixed |

---

## Design Tokens

### Color Palette
```
SurfaceDeepSlate    #0F1115   (page background)
SurfaceGraphite     #1C1F26   (card background)
SurfaceElevated     #2A2E39   (nav rail, elevated surfaces)
SurfaceHover        #263040   (hover state)
BorderSubtle        #3E4452   (dividers, card borders)
BorderFocused       #00E5FF   (hover border glow)

TextPrimary         #E5E9F0   (headings, body)
TextMuted           #A0AABF   (labels, secondary)

StatusSafe          #4CAF50   (NVIDIA, Available)
StatusWarning       #FFC107   (AMD, Warning)
StatusError         #F44336   (Error, Flash danger)
StatusLocked        #607D8B   (Disabled/Coming Soon)

SystemAccentColor   #00E5FF   (Cyan accent)
IconDefault         #90A4AE
IconAccent          #00E5FF
```

### Spacing
| Token | Value | Usage |
|-------|-------|-------|
| `SpacingCard` | 24 | Between sections |
| `SpacingSection` | 16 | Within cards |
| `SpacingItem` | 10 | Tight item spacing |

### Typography
```
PageTitle:     30px Bold
PageSubtitle:  14px Muted
SectionTitle:  16px SemiBold
Card Text:     12-13px
Icon Font:     Segoe Fluent Icons (16px default)
Mono:          Consolas / Courier New (code, hex, logs)
```

---

## Navigation Structure

```
MainWindow
├── Navigation Rail (fixed 220px)
│   ├── vBIOS Editor (logo + "Powered by Raid Argoub")
│   ├── 🏠 Dashboard
│   ├── 🖥 PC Config
│   ├── ───── OPERATIONS ─────
│   ├── 🔧 Services (backup/flash)
│   ├── 🔬 Analyze ROM
│   ├── 📋 Compare ROMs
│   ├── 📖 vBIOS Editor
│   ├── ───── SYSTEM ─────
│   └── 📜 Operation Logs
├── Content Area (dynamic via ContentControl)
└── Status Bar
    ├── Backend status (green dot)
    ├── Last action
    ├── Powered by Raid Argoub
    ├── Selected GPU
    └── Log count
```
