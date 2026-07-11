using System;
using System.Collections.Generic;

namespace colats.Models;

public class SystemIdentityInfo
{
    public string ComputerName { get; set; } = "Unknown";
    public string CurrentUser { get; set; } = "Unknown";
    public string OsName { get; set; } = "Unknown";
    public string OsVersion { get; set; } = "Unknown";
    public string OsBuild { get; set; } = "Unknown";
    public string OsArchitecture { get; set; } = "Unknown";
    public string SystemUuid { get; set; } = "Unknown";
}

public class BiosInfo
{
    public string Vendor { get; set; } = "Unknown";
    public string Version { get; set; } = "Unknown";
    public string ReleaseDate { get; set; } = "Unknown";
    public string FirmwareMode { get; set; } = "Unknown";
}

public class MotherboardInfo
{
    public string Vendor { get; set; } = "Unknown";
    public string ProductName { get; set; } = "Unknown";
    public string Chipset { get; set; } = "Unknown";
}

public class CpuInfo
{
    public string Model { get; set; } = "Unknown";
    public uint CoreCount { get; set; }
    public uint ThreadCount { get; set; }
    public uint BaseClockMHz { get; set; }
}

public class MemoryModuleInfo
{
    public string BankLabel { get; set; } = "Unknown";
    public ulong CapacityBytes { get; set; }
    public uint SpeedMHz { get; set; }
    public string MemoryType { get; set; } = "Unknown";
}

public class GpuInfo
{
    public string Vendor { get; set; } = "Unknown";
    public string ModelName { get; set; } = "Unknown";
    public ulong VRamBytes { get; set; }
    public string PciBus { get; set; } = "Unknown";
    public string DeviceId { get; set; } = "Unknown";
    public string SubsystemId { get; set; } = "Unknown";
    public bool IsDiscrete { get; set; }
    public bool IsFlashCapable { get; set; }
}

public class StorageDeviceInfo
{
    public string Model { get; set; } = "Unknown";
    public string InterfaceType { get; set; } = "Unknown";
    public ulong CapacityBytes { get; set; }
}

public class NetworkAdapterInfo
{
    public string Name { get; set; } = "Unknown";
    public string MacAddress { get; set; } = "Unknown";
    public string Ipv4 { get; set; } = "Unknown";
}

public class PcConfigurationSnapshot
{
    public SystemIdentityInfo System { get; set; } = new();
    public BiosInfo Bios { get; set; } = new();
    public MotherboardInfo Motherboard { get; set; } = new();
    public CpuInfo Cpu { get; set; } = new();
    public List<MemoryModuleInfo> MemoryModules { get; set; } = new();
    public List<GpuInfo> Gpus { get; set; } = new();
    public List<StorageDeviceInfo> StorageDevices { get; set; } = new();
    public List<NetworkAdapterInfo> NetworkAdapters { get; set; } = new();
    public DateTime ScanTime { get; set; }
    public TimeSpan ScanDuration { get; set; }
}

public class DetectionLogEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Step { get; set; } = "";
    public string Status { get; set; } = "Info"; // Success, Warning, Error
    public string Message { get; set; } = "";
    public TimeSpan Duration { get; set; }
}
