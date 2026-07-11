using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using colats.Models;

namespace colats.Services;

public enum Vendor
{
    Unknown,
    Nvidia,
    Amd
}

public class GpuAdapterInfo
{
    public int Index { get; set; }
    public Vendor Vendor { get; set; }
    public string ModelName { get; set; } = "";
    public string PciBus { get; set; } = "";
    public string SubsystemInfo { get; set; } = "";
    public string VBiosVersion { get; set; } = "";
    public string BoardId { get; set; } = "";
    public string ArchitectureFamily { get; set; } = "";
    public bool DisplayActive { get; set; }
}

public class RomFileInfo
{
    public Vendor Vendor { get; set; }
    public string FilePath { get; set; } = "";
    public long FileSizeBytes { get; set; }
    public string Checksum { get; set; } = "";
    public string Version { get; set; } = "";
    public string ArchitectureFamily { get; set; } = "";
    public bool HasUefi { get; set; }
    public string SignatureStatus { get; set; } = "";
    
    // Extended NVFlash Details
    public string BuildGuid { get; set; } = "";
    public string BuildNumber { get; set; } = "";
    public string ProductName { get; set; } = "";
    public string DeviceNames { get; set; } = "";
    public string VendorId { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string BoardId { get; set; } = "";
    public string SubsystemId { get; set; } = "";
    public string HierarchyId { get; set; } = "";
    public string BuildDate { get; set; } = "";
    public string ModificationDate { get; set; } = "";
    public string UefiVersion { get; set; } = "";
    public string UefiSigners { get; set; } = "";
}

public class CompatibilityReport
{
    public bool IsCompatible { get; set; }
    public List<string> Warnings { get; set; } = new();
    public List<string> Blockers { get; set; } = new();
}

public class BackupResult
{
    public bool Success { get; set; }
    public string FilePath { get; set; } = "";
    public long FileSizeBytes { get; set; }
    public string Sha256Hash { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public string? ErrorMessage { get; set; }
}

public class FlashResult
{
    public bool Success { get; set; }
    public string Log { get; set; } = "";
    public string? ErrorMessage { get; set; }
}

public interface IGpuDiscoveryService
{
    Task<List<GpuAdapterInfo>> DiscoverGpusAsync(CancellationToken cancellationToken = default);
}

public interface IVbiosBackupService
{
    Vendor SupportedVendor { get; }
    Task<BackupResult> BackupRomAsync(GpuAdapterInfo targetGpu, string outputPath, Action<string> progressCallback, CancellationToken cancellationToken = default);
}

public interface IRomAnalysisService
{
    Vendor SupportedVendor { get; }
    Task<RomFileInfo> AnalyzeRomAsync(string romPath, CancellationToken cancellationToken = default);
}

public interface ICompatibilityService
{
    Vendor SupportedVendor { get; }
    Task<CompatibilityReport> CheckCompatibilityAsync(GpuAdapterInfo targetGpu, RomFileInfo romInfo, CancellationToken cancellationToken = default);
}

public interface IVbiosFlashService
{
    Vendor SupportedVendor { get; }
    Task<FlashResult> FlashRomAsync(GpuAdapterInfo targetGpu, string romPath, Action<string> progressCallback, CancellationToken cancellationToken = default);
}

public interface IVendorBackendResolver
{
    IVbiosBackupService GetBackupService(Vendor vendor);
    IVbiosFlashService GetFlashService(Vendor vendor);
    IRomAnalysisService GetRomAnalysisService(Vendor vendor);
    ICompatibilityService GetCompatibilityService(Vendor vendor);
}

public interface IProcessRunner
{
    Task<(int exitCode, string stdout, string stderr)> RunAsync(string fileName, string arguments, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Operation log service. Exposes the Logs collection on the interface
/// so consumers don't need to downcast to the concrete type.
/// </summary>
public interface IOperationLogService
{
    ObservableCollection<DetectionLogEntry> Logs { get; }
    void LogInfo(string message);
    void LogWarning(string message);
    void LogError(string message);
}

public interface IFileDialogService
{
    Task<string?> ShowSaveFileDialogAsync(string defaultExtension, string suggestedFileName);
    Task<string?> ShowOpenFileDialogAsync(string filterName, string filterExtension);
}

public interface IHashService
{
    Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default);
}
