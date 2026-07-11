using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using colats.Models;

namespace colats.Services;

public interface IHardwareSnapshotService
{
    Task<(PcConfigurationSnapshot Snapshot, List<DetectionLogEntry> Logs)> CaptureSnapshotAsync(CancellationToken cancellationToken = default);
}

public class WindowsHardwareSnapshotService : IHardwareSnapshotService
{
    public async Task<(PcConfigurationSnapshot Snapshot, List<DetectionLogEntry> Logs)> CaptureSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = new PcConfigurationSnapshot();
        var logs = new List<DetectionLogEntry>();
        var totalSw = Stopwatch.StartNew();

        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            logs.Add(new DetectionLogEntry { Status = "Error", Step = "Initialization", Message = "Hardware detection is currently only supported on Windows.", Duration = TimeSpan.Zero });
            return (snapshot, logs);
        }

        // System Identity
        await RunWmiQueryAsync("Win32_ComputerSystem", logs, "System Identity", obj =>
        {
            snapshot.System.ComputerName = obj["Name"]?.ToString() ?? "Unknown";
            snapshot.System.CurrentUser = obj["UserName"]?.ToString() ?? "Unknown";
        });

        await RunWmiQueryAsync("Win32_OperatingSystem", logs, "Operating System", obj =>
        {
            snapshot.System.OsName = obj["Caption"]?.ToString() ?? "Unknown";
            snapshot.System.OsVersion = obj["Version"]?.ToString() ?? "Unknown";
            snapshot.System.OsBuild = obj["BuildNumber"]?.ToString() ?? "Unknown";
            snapshot.System.OsArchitecture = obj["OSArchitecture"]?.ToString() ?? "Unknown";
        });

        // Motherboard
        await RunWmiQueryAsync("Win32_BaseBoard", logs, "Motherboard", obj =>
        {
            snapshot.Motherboard.Vendor = obj["Manufacturer"]?.ToString() ?? "Unknown";
            snapshot.Motherboard.ProductName = obj["Product"]?.ToString() ?? "Unknown";
        });

        // BIOS
        await RunWmiQueryAsync("Win32_BIOS", logs, "BIOS", obj =>
        {
            snapshot.Bios.Vendor = obj["Manufacturer"]?.ToString() ?? "Unknown";
            snapshot.Bios.Version = obj["SMBIOSBIOSVersion"]?.ToString() ?? "Unknown";
            snapshot.Bios.ReleaseDate = obj["ReleaseDate"]?.ToString() ?? "Unknown";
        });

        // CPU
        await RunWmiQueryAsync("Win32_Processor", logs, "CPU", obj =>
        {
            snapshot.Cpu.Model = obj["Name"]?.ToString() ?? "Unknown";
            if (uint.TryParse(obj["NumberOfCores"]?.ToString(), out var cores)) snapshot.Cpu.CoreCount = cores;
            if (uint.TryParse(obj["NumberOfLogicalProcessors"]?.ToString(), out var threads)) snapshot.Cpu.ThreadCount = threads;
            if (uint.TryParse(obj["MaxClockSpeed"]?.ToString(), out var clock)) snapshot.Cpu.BaseClockMHz = clock;
        });

        // Memory
        await RunWmiQueryAsync("Win32_PhysicalMemory", logs, "Memory", obj =>
        {
            var mem = new MemoryModuleInfo();
            mem.BankLabel = obj["BankLabel"]?.ToString() ?? "Unknown";
            if (ulong.TryParse(obj["Capacity"]?.ToString(), out var cap)) mem.CapacityBytes = cap;
            if (uint.TryParse(obj["Speed"]?.ToString(), out var speed)) mem.SpeedMHz = speed;
            snapshot.MemoryModules.Add(mem);
        });

        // GPUs
        await RunWmiQueryAsync("Win32_VideoController", logs, "GPUs", obj =>
        {
            var gpu = new Models.GpuInfo();
            gpu.ModelName = obj["Name"]?.ToString() ?? "Unknown";
            gpu.DeviceId = obj["PNPDeviceID"]?.ToString() ?? "Unknown";
            
            string vendorStr = obj["AdapterCompatibility"]?.ToString() ?? "";
            if (vendorStr.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)) gpu.Vendor = "NVIDIA";
            else if (vendorStr.Contains("AMD", StringComparison.OrdinalIgnoreCase) || vendorStr.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase)) gpu.Vendor = "AMD";
            else if (vendorStr.Contains("Intel", StringComparison.OrdinalIgnoreCase)) gpu.Vendor = "Intel";

            if (ulong.TryParse(obj["AdapterRAM"]?.ToString(), out var vram)) gpu.VRamBytes = vram;
            
            // Basic heuristics
            gpu.IsDiscrete = (gpu.Vendor == "NVIDIA" || gpu.Vendor == "AMD") && !gpu.ModelName.Contains("Integrated", StringComparison.OrdinalIgnoreCase);
            gpu.IsFlashCapable = gpu.IsDiscrete;

            snapshot.Gpus.Add(gpu);
        });

        // Storage
        await RunWmiQueryAsync("Win32_DiskDrive", logs, "Storage", obj =>
        {
            var disk = new StorageDeviceInfo();
            disk.Model = obj["Model"]?.ToString() ?? "Unknown";
            disk.InterfaceType = obj["InterfaceType"]?.ToString() ?? "Unknown";
            if (ulong.TryParse(obj["Size"]?.ToString(), out var size)) disk.CapacityBytes = size;
            snapshot.StorageDevices.Add(disk);
        });

        // Network
        await RunWmiQueryAsync("Win32_NetworkAdapter", logs, "Network Adapters", obj =>
        {
            var net = new NetworkAdapterInfo();
            net.Name = obj["Name"]?.ToString() ?? "Unknown";
            net.MacAddress = obj["MACAddress"]?.ToString() ?? "Unknown";
            if (!string.IsNullOrEmpty(net.MacAddress)) // only add physical/active-ish adapters
            {
                snapshot.NetworkAdapters.Add(net);
            }
        });

        totalSw.Stop();
        snapshot.ScanTime = DateTime.Now;
        snapshot.ScanDuration = totalSw.Elapsed;
        logs.Add(new DetectionLogEntry { Step = "Total Scan", Status = "Success", Message = $"Completed in {totalSw.ElapsedMilliseconds}ms", Duration = totalSw.Elapsed });

        return (snapshot, logs);
    }

#pragma warning disable CA1416 // Validate platform compatibility
    private async Task RunWmiQueryAsync(string query, List<DetectionLogEntry> logs, string stepName, Action<ManagementObject> parseAction)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await Task.Run(() =>
            {
                using var searcher = new ManagementObjectSearcher($"SELECT * FROM {query}");
                using var collection = searcher.Get();
                foreach (var item in collection)
                {
                    if (item is ManagementObject mObj)
                    {
                        parseAction(mObj);
                    }
                }
            });
            sw.Stop();
            logs.Add(new DetectionLogEntry { Step = stepName, Status = "Success", Message = $"Queried {query}", Duration = sw.Elapsed });
        }
        catch (Exception ex)
        {
            sw.Stop();
            logs.Add(new DetectionLogEntry { Step = stepName, Status = "Warning", Message = $"Failed query {query}: {ex.Message}", Duration = sw.Elapsed });
        }
    }
#pragma warning restore CA1416
}
