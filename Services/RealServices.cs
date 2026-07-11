using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using colats.Models;

namespace colats.Services;

public class WindowsGpuDiscoveryService : IGpuDiscoveryService
{
    private readonly IHardwareSnapshotService _hardwareSnapshotService;

    public WindowsGpuDiscoveryService(IHardwareSnapshotService hardwareSnapshotService)
    {
        _hardwareSnapshotService = hardwareSnapshotService;
    }

    public async Task<List<GpuAdapterInfo>> DiscoverGpusAsync(CancellationToken cancellationToken = default)
    {
        var (snapshot, _) = await _hardwareSnapshotService.CaptureSnapshotAsync(cancellationToken);
        var result = new List<GpuAdapterInfo>();

        for (int i = 0; i < snapshot.Gpus.Count; i++)
        {
            var gpu = snapshot.Gpus[i];
            
            Vendor vendorEnum = Vendor.Unknown;
            if (gpu.Vendor.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase)) vendorEnum = Vendor.Nvidia;
            else if (gpu.Vendor.Equals("AMD", StringComparison.OrdinalIgnoreCase)) vendorEnum = Vendor.Amd;

            // Optional: Skip Intel/Integrated GPUs for flashing workflows, 
            // but for discovery, we can include them if we want, or filter.
            // We'll include them so the user sees their real config.
            result.Add(new GpuAdapterInfo
            {
                Index = i,
                Vendor = vendorEnum,
                ModelName = gpu.ModelName,
                PciBus = ExtractPciBus(gpu.DeviceId),
                VBiosVersion = "Unknown", 
                BoardId = "Unknown",
                ArchitectureFamily = "Unknown",
                DisplayActive = true
            });
        }
        
        return result;
    }

    private string ExtractPciBus(string deviceId)
    {
        // Simple extraction or just return device ID
        if (deviceId.Contains("PCI\\"))
        {
            var parts = deviceId.Split('&');
            if (parts.Length > 0) return parts[0].Replace("PCI\\", "");
        }
        return deviceId;
    }
}

public class BasicRomAnalysisService : IRomAnalysisService
{
    private readonly IHashService _hashService;
    private readonly IProcessRunner _processRunner;

    public Vendor SupportedVendor => Vendor.Unknown;

    public BasicRomAnalysisService(IHashService hashService, IProcessRunner processRunner)
    {
        _hashService = hashService;
        _processRunner = processRunner;
    }

    public async Task<RomFileInfo> AnalyzeRomAsync(string romPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(romPath))
            throw new FileNotFoundException("ROM file not found.", romPath);

        var fileInfo = new FileInfo(romPath);
        var hash = await _hashService.ComputeSha256Async(romPath, cancellationToken);

        Vendor detectedVendor = Vendor.Unknown;
        string version = "Unknown";
        string boardId = "Unknown";

        // Try basic heuristics first
        try
        {
            using var stream = new FileStream(romPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var buffer = new byte[Math.Min(65536, stream.Length)];
            await stream.ReadAsync(buffer, cancellationToken);
            var header = System.Text.Encoding.ASCII.GetString(buffer);
            if (header.Contains("NVIDIA") || header.Contains("NVDA")) detectedVendor = Vendor.Nvidia;
            else if (header.Contains("AMD") || header.Contains("ATOM")) detectedVendor = Vendor.Amd;

            // Simple regex fallback for NV version in ascii
            var nvVerMatch = Regex.Match(header, @"Version\s+(\d+\.\d+\.\d+\.\d+\.\d+)");
            if (nvVerMatch.Success) version = nvVerMatch.Groups[1].Value;
        }
        catch { }

        // If it's NVIDIA, try to use nvflash to parse it
        if (detectedVendor == Vendor.Nvidia || detectedVendor == Vendor.Unknown)
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var nvflashExe = File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe") : 
                             File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe") : null;
                             
            if (nvflashExe != null)
            {
                var (exitCode, stdout, _) = await _processRunner.RunAsync(nvflashExe, $"--version \"{romPath}\"", null, cancellationToken);
                if (exitCode == 0 || !string.IsNullOrEmpty(stdout))
                {
                    if (stdout.Contains("NVIDIA")) detectedVendor = Vendor.Nvidia;
                    
                    var verMatch = Regex.Match(stdout, @"Version\s*:\s*([\d\.]+)");
                    if (verMatch.Success) version = verMatch.Groups[1].Value;

                    var boardMatch = Regex.Match(stdout, @"Board ID\s*:\s*([A-Za-z0-9]+)");
                    if (boardMatch.Success) boardId = boardMatch.Groups[1].Value;

                    var romInfo = new RomFileInfo
                    {
                        Vendor = detectedVendor,
                        FilePath = romPath,
                        FileSizeBytes = fileInfo.Length,
                        Checksum = hash,
                        Version = version,
                        ArchitectureFamily = "Unknown",
                        HasUefi = stdout.Contains("UEFI Version"),
                        SignatureStatus = stdout.Contains("UEFI Signer") ? "Signed" : "Unknown",
                        BoardId = boardId,
                        SubsystemId = Regex.Match(stdout, @"Subsystem ID\s*:\s*([A-Za-z0-9x]+)").Groups[1].Value,
                        BuildGuid = Regex.Match(stdout, @"Build GUID\s*:\s*([A-Za-z0-9]+)").Groups[1].Value,
                        BuildNumber = Regex.Match(stdout, @"Build Number\s*:\s*(\d+)").Groups[1].Value,
                        ProductName = Regex.Match(stdout, @"Product Name\s*:\s*(.+)").Groups[1].Value.Trim(),
                        DeviceNames = Regex.Match(stdout, @"Device Name\(s\)\s*:\s*(.+)").Groups[1].Value.Trim(),
                        VendorId = Regex.Match(stdout, @"Vendor ID\s*:\s*([A-Za-z0-9x]+)").Groups[1].Value,
                        DeviceId = Regex.Match(stdout, @"Device ID\s*:\s*([A-Za-z0-9x]+)").Groups[1].Value,
                        HierarchyId = Regex.Match(stdout, @"Hierarchy ID\s*:\s*(.+)").Groups[1].Value.Trim(),
                        BuildDate = Regex.Match(stdout, @"Build Date\s*:\s*([\d/]+)").Groups[1].Value,
                        ModificationDate = Regex.Match(stdout, @"Modification Date\s*:\s*([\d/]+)").Groups[1].Value,
                        UefiVersion = Regex.Match(stdout, @"UEFI Version\s*:\s*(.+)").Groups[1].Value.Trim(),
                        UefiSigners = Regex.Match(stdout, @"UEFI Signer\(s\)\s*:\s*(.+)").Groups[1].Value.Trim()
                    };
                    return romInfo;
                }
            }
        }
        // Could do the same for AMDVBFlash if it supports checking offline files

        return new RomFileInfo
        {
            Vendor = detectedVendor,
            FilePath = romPath,
            FileSizeBytes = fileInfo.Length,
            Checksum = hash,
            Version = version,
            ArchitectureFamily = "Unknown",
            HasUefi = false,
            SignatureStatus = "Unknown",
            BoardId = boardId,
            SubsystemId = "Unknown"
        };
    }
}

public class RealNvidiaBackupService : IVbiosBackupService
{
    private readonly IProcessRunner _processRunner;
    private readonly IHashService _hashService;
    public Vendor SupportedVendor => Vendor.Nvidia;

    public RealNvidiaBackupService(IProcessRunner processRunner, IHashService hashService)
    {
        _processRunner = processRunner;
        _hashService = hashService;
    }

    public async Task<BackupResult> BackupRomAsync(GpuAdapterInfo targetGpu, string outputPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("Initializing Backup...");
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var nvExe = File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe") :
                    File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe") : null;

        if (nvExe == null)
            return new BackupResult { Success = false, ErrorMessage = "nvflash executable not found in Tools/nvflash directory." };

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        progressCallback("Executing NVFlash to read ROM from adapter...");
        
        // Command is: nvflash64.exe -i <index> -b <outputPath>
        var args = $"-i {targetGpu.Index} -b -y \"{outputPath}\"";
        var (exitCode, stdout, stderr) = await _processRunner.RunAsync(nvExe, args, progressCallback, cancellationToken);

        if (exitCode != 0 || !File.Exists(outputPath))
        {
            return new BackupResult { Success = false, ErrorMessage = $"Exit Code {exitCode}. NVFlash Failed: {stderr}\nOutput: {stdout}\n(You may need to run this app as Administrator)" };
        }

        progressCallback("Computing SHA-256...");
        var sha256 = await _hashService.ComputeSha256Async(outputPath, cancellationToken);

        progressCallback("Completed");

        return new BackupResult 
        { 
            Success = true, 
            FilePath = outputPath, 
            FileSizeBytes = new FileInfo(outputPath).Length, 
            Sha256Hash = sha256,
            Timestamp = DateTime.Now 
        };
    }
}

public class RealAmdBackupService : IVbiosBackupService
{
    private readonly IProcessRunner _processRunner;
    private readonly IHashService _hashService;
    public Vendor SupportedVendor => Vendor.Amd;

    public RealAmdBackupService(IProcessRunner processRunner, IHashService hashService)
    {
        _processRunner = processRunner;
        _hashService = hashService;
    }

    public async Task<BackupResult> BackupRomAsync(GpuAdapterInfo targetGpu, string outputPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("Initializing Backup...");
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var amdExe = Path.Combine(baseDir, @"Tools\amdvbflash\amdvbflash.exe");

        if (!File.Exists(amdExe))
            return new BackupResult { Success = false, ErrorMessage = "AMDVBFlash not found. Please place amdvbflash.exe in Tools/amdvbflash/" };

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        progressCallback("Executing AMDVBFlash to read ROM from adapter...");
        
        // amdvbflash.exe -s <adapterNum> <outputPath>
        var args = $"-s {targetGpu.Index} -y \"{outputPath}\"";
        var (exitCode, stdout, stderr) = await _processRunner.RunAsync(amdExe, args, progressCallback, cancellationToken);

        if (exitCode != 0 || !File.Exists(outputPath))
        {
            return new BackupResult { Success = false, ErrorMessage = $"Exit Code {exitCode}. AMDVBFlash Failed: {stderr}\nOutput: {stdout}\n(You may need to run this app as Administrator)" };
        }

        progressCallback("Computing SHA-256...");
        var sha256 = await _hashService.ComputeSha256Async(outputPath, cancellationToken);

        progressCallback("Completed");

        return new BackupResult 
        { 
            Success = true, 
            FilePath = outputPath, 
            FileSizeBytes = new FileInfo(outputPath).Length, 
            Sha256Hash = sha256, 
            Timestamp = DateTime.Now 
        };
    }
}

public class RealNvidiaFlashService : IVbiosFlashService
{
    private readonly IProcessRunner _processRunner;
    public Vendor SupportedVendor => Vendor.Nvidia;

    public RealNvidiaFlashService(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public async Task<FlashResult> FlashRomAsync(GpuAdapterInfo targetGpu, string romPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("Preflight Validation...");
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var nvExe = File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe") :
                    File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe")) ? Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe") : null;

        if (nvExe == null)
            return new FlashResult { Success = false, ErrorMessage = "nvflash executable not found." };

        progressCallback("Writing ROM (Do not power off)...");
        var args = $"-i {targetGpu.Index} -6 -y \"{romPath}\"";
        var (exitCode, stdout, stderr) = await _processRunner.RunAsync(nvExe, args, progressCallback, cancellationToken);

        if (exitCode != 0)
        {
            return new FlashResult { Success = false, ErrorMessage = $"NVFlash failed (Code {exitCode}):\n{stderr}\n{stdout}\n(Admin rights usually required)" };
        }

        progressCallback("Finalizing...");
        return new FlashResult { Success = true, Log = stdout };
    }
}

public class RealAmdFlashService : IVbiosFlashService
{
    private readonly IProcessRunner _processRunner;
    public Vendor SupportedVendor => Vendor.Amd;

    public RealAmdFlashService(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public async Task<FlashResult> FlashRomAsync(GpuAdapterInfo targetGpu, string romPath, Action<string> progressCallback, CancellationToken cancellationToken = default)
    {
        progressCallback("Preflight Validation...");
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var amdExe = Path.Combine(baseDir, @"Tools\amdvbflash\amdvbflash.exe");

        if (!File.Exists(amdExe))
            return new FlashResult { Success = false, ErrorMessage = "AMDVBFlash not found." };

        progressCallback("Writing ROM (Do not power off)...");
        var args = $"-p {targetGpu.Index} -y -f \"{romPath}\"";
        var (exitCode, stdout, stderr) = await _processRunner.RunAsync(amdExe, args, progressCallback, cancellationToken);

        if (exitCode != 0)
        {
            return new FlashResult { Success = false, ErrorMessage = $"AMDVBFlash failed (Code {exitCode}):\n{stderr}\n{stdout}\n(Admin rights usually required)" };
        }

        progressCallback("Finalizing...");
        return new FlashResult { Success = true, Log = stdout };
    }
}

public class RealHashService : IHashService
{
    public async Task<string> ComputeSha256Async(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
            return "";

        using var sha256 = SHA256.Create();
        await using var stream = File.OpenRead(filePath);
        var hashBytes = await sha256.ComputeHashAsync(stream, cancellationToken);
        return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
    }
}
