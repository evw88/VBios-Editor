using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace colats.Services;

public class MockGpuDiscoveryService : IGpuDiscoveryService
{
    public async Task<List<GpuAdapterInfo>> DiscoverGpusAsync(CancellationToken cancellationToken = default)
    {
        await Task.Delay(1000, cancellationToken);
        return new List<GpuAdapterInfo>
        {
            new GpuAdapterInfo 
            { 
                Index = 0, Vendor = Vendor.Nvidia, ModelName = "NVIDIA GeForce RTX 4090", 
                PciBus = "01:00.0", BoardId = "0x025A", VBiosVersion = "95.02.18.00.95", 
                ArchitectureFamily = "Ada Lovelace", DisplayActive = true 
            },
            new GpuAdapterInfo 
            { 
                Index = 1, Vendor = Vendor.Amd, ModelName = "AMD Radeon RX 7900 XTX", 
                PciBus = "03:00.0", BoardId = "Navi31", VBiosVersion = "022.001.002.023", 
                ArchitectureFamily = "RDNA3", DisplayActive = false 
            }
        };
    }
}

public class NvidiaMockBackupService : IVbiosBackupService
{
    public Vendor SupportedVendor => Vendor.Nvidia;

    public async Task<BackupResult> BackupRomAsync(GpuAdapterInfo targetGpu, string outputPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("NVFlash: Detecting Adapter...");
        await Task.Delay(500, cancellationToken);
        progressCallback("NVFlash: Reading ROM...");
        await Task.Delay(1500, cancellationToken);
        progressCallback("NVFlash: Saving Backup...");
        await Task.Delay(500, cancellationToken);
        progressCallback("NVFlash: Verifying File...");
        await Task.Delay(500, cancellationToken);
        progressCallback("Completed");
        
        return new BackupResult { Success = true, FilePath = outputPath, FileSizeBytes = 1048576, Sha256Hash = "nv_mock_hash_123", Timestamp = DateTime.Now };
    }
}

public class AmdMockBackupService : IVbiosBackupService
{
    public Vendor SupportedVendor => Vendor.Amd;

    public async Task<BackupResult> BackupRomAsync(GpuAdapterInfo targetGpu, string outputPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("AMDVBFlash: Detecting Adapter...");
        await Task.Delay(500, cancellationToken);
        progressCallback("AMDVBFlash: Reading ROM...");
        await Task.Delay(1500, cancellationToken);
        progressCallback("AMDVBFlash: Saving Backup...");
        await Task.Delay(500, cancellationToken);
        progressCallback("AMDVBFlash: Verifying File...");
        await Task.Delay(500, cancellationToken);
        progressCallback("Completed");
        
        return new BackupResult { Success = true, FilePath = outputPath, FileSizeBytes = 1048576, Sha256Hash = "amd_mock_hash_456", Timestamp = DateTime.Now };
    }
}

public class NvidiaMockFlashService : IVbiosFlashService
{
    public Vendor SupportedVendor => Vendor.Nvidia;

    public async Task<FlashResult> FlashRomAsync(GpuAdapterInfo targetGpu, string romPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("NVFlash: Preflight Validation...");
        await Task.Delay(500, cancellationToken);
        progressCallback("NVFlash: Preparing Adapter...");
        await Task.Delay(1000, cancellationToken);
        progressCallback("NVFlash: Writing ROM (Do not power off)...");
        await Task.Delay(3000, cancellationToken);
        progressCallback("NVFlash: Verifying Result...");
        await Task.Delay(1000, cancellationToken);
        progressCallback("Finalizing...");
        return new FlashResult { Success = true, Log = "NVFlash log..." };
    }
}

public class AmdMockFlashService : IVbiosFlashService
{
    public Vendor SupportedVendor => Vendor.Amd;

    public async Task<FlashResult> FlashRomAsync(GpuAdapterInfo targetGpu, string romPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("AMDVBFlash: Preflight Validation...");
        await Task.Delay(500, cancellationToken);
        progressCallback("AMDVBFlash: Preparing Adapter...");
        await Task.Delay(1000, cancellationToken);
        progressCallback("AMDVBFlash: Writing ROM (Do not power off)...");
        await Task.Delay(3000, cancellationToken);
        progressCallback("AMDVBFlash: Verifying Result...");
        await Task.Delay(1000, cancellationToken);
        progressCallback("Finalizing...");
        return new FlashResult { Success = true, Log = "AMDVBFlash log..." };
    }
}

public class NvidiaMockRomAnalysisService : IRomAnalysisService
{
    public Vendor SupportedVendor => Vendor.Nvidia;

    public async Task<RomFileInfo> AnalyzeRomAsync(string romPath, CancellationToken cancellationToken = default)
    {
        await Task.Delay(500, cancellationToken);
        return new RomFileInfo 
        { 
            Vendor = Vendor.Nvidia, 
            FilePath = romPath, 
            FileSizeBytes = 1048576, 
            Checksum = "0x8A1B", 
            Version = "95.02.18.00.95", 
            ArchitectureFamily = "Ada Lovelace", 
            HasUefi = true, 
            SignatureStatus = "Verified OK", 
            BoardId = "0x025A", 
            SubsystemId = "10DE-161D" 
        };
    }
}

public class VendorBackendResolver : IVendorBackendResolver
{
    private readonly IEnumerable<IVbiosBackupService> _backupServices;
    private readonly IEnumerable<IVbiosFlashService> _flashServices;
    private readonly IEnumerable<IRomAnalysisService> _analysisServices;

    public VendorBackendResolver(IEnumerable<IVbiosBackupService> backupServices, IEnumerable<IVbiosFlashService> flashServices, IEnumerable<IRomAnalysisService> analysisServices)
    {
        _backupServices = backupServices;
        _flashServices = flashServices;
        _analysisServices = analysisServices;
    }

    public IVbiosBackupService GetBackupService(Vendor vendor)
        => _backupServices.FirstOrDefault(s => s.SupportedVendor == vendor) ?? throw new NotSupportedException($"Backup not supported for {vendor}");

    public IVbiosFlashService GetFlashService(Vendor vendor)
        => _flashServices.FirstOrDefault(s => s.SupportedVendor == vendor) ?? throw new NotSupportedException($"Flash not supported for {vendor}");

    public IRomAnalysisService GetRomAnalysisService(Vendor vendor)
        => _analysisServices.FirstOrDefault(s => s.SupportedVendor == vendor || s.SupportedVendor == Vendor.Unknown)
           ?? _analysisServices.FirstOrDefault()
           ?? throw new NotSupportedException($"Analysis service not registered.");

    public ICompatibilityService GetCompatibilityService(Vendor vendor) => new MockCompatibilityService();
}

public class AmdMockRomAnalysisService : IRomAnalysisService
{
    public Vendor SupportedVendor => Vendor.Amd;

    public async Task<RomFileInfo> AnalyzeRomAsync(string romPath, CancellationToken cancellationToken = default)
    {
        await Task.Delay(500, cancellationToken);
        return new RomFileInfo
        {
            Vendor = Vendor.Amd,
            FilePath = romPath,
            FileSizeBytes = 524288,
            Checksum = "0x5A3B",
            Version = "022.001.002.023",
            ArchitectureFamily = "RDNA3",
            HasUefi = true,
            SignatureStatus = "ATOM BIOS Detected",
            BoardId = "Navi31",
            SubsystemId = "1002-747C"
        };
    }
}

public class MockHashService : IHashService
{
    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        await Task.Delay(200, cancellationToken);
        return "a1b2c3d4e5f6g7h8i9j0k1l2m3n4o5p6q7r8s9t0u1v2w3x4y5z6a7b8c9d0e1f2";
    }
}

public class MockCompatibilityService : ICompatibilityService
{
    public Vendor SupportedVendor => Vendor.Unknown;

    public Task<CompatibilityReport> CheckCompatibilityAsync(GpuAdapterInfo targetGpu, RomFileInfo romInfo, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new CompatibilityReport
        {
            IsCompatible = true,
            Warnings = new List<string> { "Compatibility check is not implemented — assuming compatible." }
        });
    }
}
