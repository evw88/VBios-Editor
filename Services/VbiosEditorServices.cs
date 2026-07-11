using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace colats.Services;

public enum RomVendor { Nvidia, Amd, Unknown }

public enum ChecksumStatus { NotEvaluated, AlgorithmUnknown, Verified, Mismatch }

public enum ProtectionStatus { Unknown, NotDetected, Detected }

public enum FlashLikelihood { Unknown, PossiblyIncompatible, PossiblyCompatible }

public sealed record RomMetadata(
    string FilePath,
    long FileSizeBytes,
    string Sha256,
    RomVendor Vendor,
    string Mode = "Inspector Only");

public sealed record RomSupportProfile(
    RomVendor Vendor,
    GpuArchitecture Architecture,
    string ArchitectureName,
    string ChipCode,
    string GpuModel,
    bool Readable,
    bool Parsable,
    bool Editable,
    bool Exportable,
    ChecksumStatus Checksum,
    ProtectionStatus Protection,
    FlashLikelihood Flash,
    string Reason);

public sealed class EditableRomDocument
{
    public required RomMetadata Metadata { get; set; }
    public byte[] RawBytes { get; set; }
    public bool IsReadOnly { get; set; } = false;
}

public sealed record ParsedParameter
{
    public string Category { get; init; } = "";
    public string Name { get; init; } = "";
    public int Offset { get; init; }
    public int Size { get; init; }
    public string RawHex { get; init; } = "";
    public string DisplayValue { get; init; } = "";
    public bool IsEditable { get; init; } = true;
}

public sealed record ValidationResult
{
    public bool IsValid { get; set; }
    public List<string> Errors { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
}

public sealed record PowerLimitEntry
{
    public int Index { get; init; }
    public string Label { get; init; } = "";
    public double Watts { get; set; }
    public int Offset { get; init; }
    public int ByteSize { get; init; } = 2;
    public double Default { get; init; }
    public double Minimum { get; init; } = 50;
    public double Maximum { get; init; } = 1000;
}

public sealed record PStateEntry
{
    public int Index { get; init; }
    public string Label { get; init; } = "";
    public int CoreClockMHz { get; set; }
    public int MemClockMHz { get; set; }
    public int VoltageMv { get; set; }
    public int CoreClockOffset { get; init; }
    public int MemClockOffset { get; init; }
    public int VoltageOffset { get; init; }
}

public sealed record VoltageEntry
{
    public int Index { get; init; }
    public string Label { get; init; } = "";
    public int MvValue { get; set; }
    public int Offset { get; init; }
    public int Default { get; init; }
}

public sealed record ThermalEntry
{
    public int Index { get; init; }
    public string Label { get; init; } = "";
    public int TempCelsius { get; set; }
    public int Offset { get; init; }
    public int Default { get; init; }
}

public sealed record MemoryStrapEntry
{
    public int Index { get; init; }
    public string Label { get; init; } = "";
    public int RateMHz { get; set; }
    public int TimingOffset { get; init; }
    public string RawHex { get; init; } = "";
}

public sealed class RomPowerData
{
    public List<PowerLimitEntry> PowerLimits { get; init; } = new();
    public List<PStateEntry> PStates { get; init; } = new();
    public List<VoltageEntry> Voltages { get; init; } = new();
    public List<ThermalEntry> Thermals { get; init; } = new();
    public List<MemoryStrapEntry> MemoryStraps { get; init; } = new();
}

public interface IRomPowerParser
{
    RomPowerData Parse(byte[] rom, RomVendor vendor, GpuArchitecture arch);
    void ApplyPowerLimits(byte[] rom, List<PowerLimitEntry> entries);
    void ApplyPStates(byte[] rom, List<PStateEntry> entries);
    void ApplyVoltages(byte[] rom, List<VoltageEntry> entries);
    void ApplyThermals(byte[] rom, List<ThermalEntry> entries);
    void FixChecksum(byte[] rom);
}

public interface IRomLoaderService
{
    Task<EditableRomDocument> LoadAsync(string filePath, CancellationToken ct = default);
}

public interface IRomProfileDetector
{
    RomSupportProfile Detect(byte[] rawBytes, GpuDeviceDatabase? db = null);
}

public interface IVbiosEditorService
{
    Task<EditableRomDocument> OpenAsync(string filePath, CancellationToken ct = default);
    RomSupportProfile Inspect(EditableRomDocument document);
    List<ParsedParameter> ParseParameters(EditableRomDocument document, RomSupportProfile profile);
    RomPowerData ParsePower(EditableRomDocument document);
    void ApplyPowerLimits(EditableRomDocument document, List<PowerLimitEntry> entries);
    void ApplyPStates(EditableRomDocument document, List<PStateEntry> entries);
    void ApplyVoltages(EditableRomDocument document, List<VoltageEntry> entries);
    void ApplyThermals(EditableRomDocument document, List<ThermalEntry> entries);
    void FixChecksum(byte[] data);
    Task<bool> SaveAsync(EditableRomDocument document, string filePath, CancellationToken ct = default);
    ValidationResult Validate(byte[] data, RomVendor vendor);
}

public sealed class RomLoaderService : IRomLoaderService
{
    private const long MaxSizeBytes = 64 * 1024 * 1024;

    public async Task<EditableRomDocument> LoadAsync(string filePath, CancellationToken ct = default)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists)
            throw new FileNotFoundException("ROM file not found", filePath);
        if (info.Length > MaxSizeBytes)
            throw new InvalidOperationException("File exceeds 64 MB limit");
        if (info.Length == 0)
            throw new InvalidOperationException("File is empty");

        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));

        return new EditableRomDocument
        {
            RawBytes = bytes,
            IsReadOnly = false,
            Metadata = new RomMetadata(filePath, info.Length, hash, RomVendor.Unknown)
        };
    }
}

public sealed class RomProfileDetector : IRomProfileDetector
{
    private readonly GpuDeviceDatabase? _db;

    public RomProfileDetector(GpuDeviceDatabase? db = null) { _db = db; }

    public RomSupportProfile Detect(byte[] rom, GpuDeviceDatabase? db = null)
    {
        var database = db ?? _db;
        if (rom is not { Length: > 0 })
            return new(RomVendor.Unknown, GpuArchitecture.Unknown, "Unknown", "", "", false, false, false, false,
                ChecksumStatus.NotEvaluated, ProtectionStatus.Unknown, FlashLikelihood.Unknown, "Empty file");

        bool parsable = rom.Length > 512
                        && rom[0] == 0x55 && rom[1] == 0xAA
                        && rom[2] > 0
                        && (long)rom[2] * 512 <= rom.Length;

        var vendor = RomVendor.Unknown;
        if (parsable)
        {
            if (FindPattern(rom, "NVGI") || FindPattern(rom, "NPDE") || FindPattern(rom, "NVID"))
                vendor = RomVendor.Nvidia;
            else if (FindPattern(rom, "ATOM"))
                vendor = RomVendor.Amd;
        }
        else
        {
            if (FindPattern(rom, "NVGI") || FindPattern(rom, "NPDE") || FindPattern(rom, "NVID"))
                vendor = RomVendor.Nvidia;
            else if (FindPattern(rom, "ATOM"))
                vendor = RomVendor.Amd;
            parsable = vendor != RomVendor.Unknown && rom.Length > 512;
        }

        var checksum = parsable
            ? EvaluateChecksum(rom, rom[2] * 512)
            : ChecksumStatus.NotEvaluated;

        var architecture = GpuArchitecture.Unknown;
        var chipCode = "";
        var gpuModel = "";

        if (rom.Length >= 0x0B)
        {
            var vid = $"10{rom[0x09]:X2}";
            var didLow = rom[0x0A];
            var didHigh = rom[0x0B];
            var deviceHex = $"{didHigh:X2}{didLow:X2}";

            if (vid == "10DE" || vid == "1002")
            {
                var entry = database?.Find(vid, deviceHex);
                if (entry is not null)
                {
                    chipCode = entry.Chip;
                    gpuModel = entry.Model;
                    architecture = database?.DetectArchitecture(chipCode) ?? GpuArchitecture.Unknown;
                }
                else
                {
                    chipCode = vendor == RomVendor.Nvidia
                        ? InferNvidiaChip(rom)
                        : InferAmdChip(rom);
                    architecture = database?.DetectArchitecture(chipCode) ?? GpuArchitecture.Unknown;
                }
            }
        }

        if (architecture == GpuArchitecture.Unknown && vendor == RomVendor.Nvidia)
        {
            chipCode = InferNvidiaChip(rom);
            architecture = database?.DetectArchitecture(chipCode) ?? GpuArchitecture.Unknown;
        }

        if (architecture == GpuArchitecture.Unknown && vendor == RomVendor.Amd)
        {
            chipCode = InferAmdChip(rom);
            architecture = database?.DetectArchitecture(chipCode) ?? GpuArchitecture.Unknown;
        }

        var archDisplay = GpuDeviceDatabase.ArchitectureDisplay(architecture);
        bool exportable = checksum == ChecksumStatus.Verified && parsable;

        string reason = !parsable
            ? "Header not recognized — binary inspector only"
            : checksum == ChecksumStatus.Mismatch
                ? "Legacy checksum mismatch"
                : exportable
                    ? "ROM ready for editing"
                    : "Header present — editing available";

        return new RomSupportProfile(vendor, architecture, archDisplay, chipCode, gpuModel, true, parsable,
            parsable, exportable, checksum, ProtectionStatus.NotDetected, FlashLikelihood.Unknown, reason);
    }

    private static ChecksumStatus EvaluateChecksum(byte[] rom, int declaredSize)
    {
        if (declaredSize <= 0 || declaredSize > rom.Length)
            return ChecksumStatus.AlgorithmUnknown;
        int sum = 0;
        for (int i = 0; i < declaredSize; i++) sum += rom[i];
        return (sum & 0xFF) == 0 ? ChecksumStatus.Verified : ChecksumStatus.Mismatch;
    }

    private static bool FindPattern(byte[] rom, string ascii)
    {
        byte[] pattern = Encoding.ASCII.GetBytes(ascii);
        for (int i = 0; i <= rom.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (rom[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return true;
        }
        return false;
    }

    private static string InferNvidiaChip(byte[] rom)
    {
        if (rom.Length < 0x0C) return "";
        int id = (rom[0x0B] << 8) | rom[0x0A];
        return id switch
        {
            >= 0x0400 and <= 0x04FF => "GF100",
            >= 0x0500 and <= 0x05FF => "GF10x",
            >= 0x0600 and <= 0x063F => "G80",
            >= 0x0640 and <= 0x067F => "G84",
            >= 0x06C0 and <= 0x06FF => "G92",
            >= 0x0840 and <= 0x087F => "G94",
            >= 0x0DC0 and <= 0x0DFF => "GF108",
            >= 0x0E00 and <= 0x0E3F => "GF110",
            >= 0x0E40 and <= 0x0E7F => "GF104",
            >= 0x0E80 and <= 0x0EBF => "GF106",
            >= 0x1040 and <= 0x107F => "GF116",
            >= 0x1080 and <= 0x10BF => "GF114",
            >= 0x1100 and <= 0x113F => "GF119",
            >= 0x1180 and <= 0x11BF => "GK104",
            >= 0x11C0 and <= 0x11FF => "GK106",
            >= 0x1200 and <= 0x123F => "GK107",
            >= 0x1240 and <= 0x12BF => "GK208",
            >= 0x12C0 and <= 0x12FF => "GK110",
            >= 0x1380 and <= 0x13BF => "GM107",
            >= 0x13C0 and <= 0x13FF => "GM204",
            >= 0x1400 and <= 0x143F => "GM206",
            >= 0x1580 and <= 0x15BF => "GM200",
            >= 0x1B00 and <= 0x1B3F => "GP102",
            >= 0x1B80 and <= 0x1BBF => "GP104",
            >= 0x1C00 and <= 0x1C3F => "GP106",
            >= 0x1C80 and <= 0x1CBF => "GP107",
            >= 0x1D00 and <= 0x1D3F => "GP108",
            >= 0x1E00 and <= 0x1E7F => "TU102",
            >= 0x1E80 and <= 0x1EBF => "TU104",
            >= 0x1F00 and <= 0x1F3F => "TU106",
            >= 0x2000 and <= 0x203F => "TU116",
            >= 0x2100 and <= 0x217F => "TU117",
            >= 0x2200 and <= 0x227F => "GA102",
            >= 0x2280 and <= 0x22FF => "GA103",
            >= 0x2480 and <= 0x24FF => "GA104",
            >= 0x2500 and <= 0x257F => "GA106",
            >= 0x2580 and <= 0x25FF => "GA107",
            >= 0x2680 and <= 0x26FF => "AD102",
            >= 0x2780 and <= 0x27FF => "AD103",
            >= 0x2800 and <= 0x287F => "AD104",
            >= 0x2880 and <= 0x28FF => "AD106",
            >= 0x2900 and <= 0x297F => "AD107",
            >= 0x2C00 and <= 0x2C7F => "GB202",
            >= 0x2D00 and <= 0x2D7F => "GB203",
            >= 0x2E00 and <= 0x2E7F => "GB205",
            _ => ""
        };
    }

    private static string InferAmdChip(byte[] rom)
    {
        if (rom.Length < 0x0C) return "";
        int id = (rom[0x0B] << 8) | rom[0x0A];
        return id switch
        {
            >= 0x6600 and <= 0x660F => "Navi10",
            >= 0x6610 and <= 0x661F => "Navi14",
            >= 0x6620 and <= 0x662F => "Navi10",
            >= 0x6630 and <= 0x663F => "Navi14",
            >= 0x66A0 and <= 0x66BF => "Vega20",
            >= 0x6700 and <= 0x671F => "Navi23",
            >= 0x6720 and <= 0x673F => "Navi23",
            >= 0x6740 and <= 0x677F => "Polaris10",
            >= 0x6780 and <= 0x67FF => "Polaris11",
            >= 0x6800 and <= 0x683F => "Vega10",
            >= 0x6840 and <= 0x685F => "Tonga",
            >= 0x6860 and <= 0x687F => "Vega10",
            >= 0x68A0 and <= 0x68BF => "Vega12",
            >= 0x6900 and <= 0x691F => "Fiji",
            >= 0x6920 and <= 0x693F => "Polaris10",
            >= 0x6940 and <= 0x697F => "Polaris11",
            >= 0x6980 and <= 0x69BF => "Polaris12",
            >= 0x69C0 and <= 0x69DF => "Polaris20",
            >= 0x69E0 and <= 0x69FF => "Polaris22",
            >= 0x7300 and <= 0x730F => "Navi22",
            >= 0x7310 and <= 0x731F => "Navi22",
            >= 0x7340 and <= 0x734F => "Navi23",
            >= 0x7360 and <= 0x736F => "Navi23",
            >= 0x7380 and <= 0x738F => "Navi32",
            >= 0x73A0 and <= 0x73AF => "Navi31",
            >= 0x73C0 and <= 0x73CF => "Navi31",
            >= 0x73E0 and <= 0x73EF => "Navi32",
            >= 0x7400 and <= 0x740F => "Navi33",
            >= 0x7420 and <= 0x742F => "Navi33",
            >= 0x7440 and <= 0x744F => "Navi33",
            >= 0x7550 and <= 0x756F => "Navi48",
            _ => ""
        };
    }
}

public sealed class VbiosEditorService : IVbiosEditorService
{
    private readonly IRomLoaderService _loader;
    private readonly IRomProfileDetector _detector;
    private readonly GpuDeviceDatabase? _db;

    public VbiosEditorService(IRomLoaderService loader, IRomProfileDetector detector, GpuDeviceDatabase? db = null)
    {
        _loader = loader;
        _detector = detector;
        _db = db;
    }

    public async Task<EditableRomDocument> OpenAsync(string filePath, CancellationToken ct = default)
    {
        var doc = await _loader.LoadAsync(filePath, ct);
        var profile = _detector.Detect(doc.RawBytes, _db);
        doc.Metadata = new RomMetadata(filePath, doc.Metadata.FileSizeBytes, doc.Metadata.Sha256, profile.Vendor);
        return doc;
    }

    public RomSupportProfile Inspect(EditableRomDocument document)
        => _detector.Detect(document.RawBytes, _db);

    public List<ParsedParameter> ParseParameters(EditableRomDocument document, RomSupportProfile profile)
    {
        var rom = document.RawBytes;
        var result = new List<ParsedParameter>();

        if (rom.Length < 3) return result;

        result.Add(new ParsedParameter { Category = "Header", Name = "Signature", Offset = 0, Size = 2,
            RawHex = $"{rom[0]:X2} {rom[1]:X2}", DisplayValue = $"0x{rom[0]:X2} 0x{rom[1]:X2}" });

        result.Add(new ParsedParameter { Category = "Header", Name = "Declared Size", Offset = 2, Size = 1,
            RawHex = $"{rom[2]:X2}", DisplayValue = $"{rom[2] * 512} bytes ({rom[2]} sectors)" });

        if (rom.Length >= 0x16)
        {
            var checksum = EvaluateByteChecksum(rom);
            result.Add(new ParsedParameter { Category = "Header", Name = "Checksum Status", Offset = 0, Size = 0,
                RawHex = "", DisplayValue = checksum ? "Valid (sum-to-zero)" : "Invalid" });
        }

        if (rom.Length >= 0x10)
        {
            result.Add(new ParsedParameter { Category = "PCI", Name = "Vendor ID", Offset = 0x08, Size = 2,
                RawHex = $"{rom[0x09]:X2} {rom[0x08]:X2}", DisplayValue = $"0x{(rom[0x09] << 8 | rom[0x08]):X4}" });
            result.Add(new ParsedParameter { Category = "PCI", Name = "Device ID", Offset = 0x0A, Size = 2,
                RawHex = $"{rom[0x0B]:X2} {rom[0x0A]:X2}", DisplayValue = $"0x{(rom[0x0B] << 8 | rom[0x0A]):X4}" });
        }

        if (rom.Length >= 0x32)
        {
            result.Add(new ParsedParameter { Category = "PCI", Name = "Subsystem Vendor ID", Offset = 0x2C, Size = 2,
                RawHex = $"{rom[0x2D]:X2} {rom[0x2C]:X2}", DisplayValue = $"0x{(rom[0x2D] << 8 | rom[0x2C]):X4}" });
            result.Add(new ParsedParameter { Category = "PCI", Name = "Subsystem Device ID", Offset = 0x2E, Size = 2,
                RawHex = $"{rom[0x2F]:X2} {rom[0x2E]:X2}", DisplayValue = $"0x{(rom[0x2F] << 8 | rom[0x2E]):X4}" });
        }

        if (profile.ChipCode.Length > 0)
        {
            result.Add(new ParsedParameter { Category = "GPU", Name = "Chip", Offset = 0, Size = 0,
                RawHex = "", DisplayValue = profile.ChipCode });
        }

        if (profile.ArchitectureName.Length > 0 && profile.Architecture != GpuArchitecture.Unknown)
        {
            result.Add(new ParsedParameter { Category = "GPU", Name = "Architecture", Offset = 0, Size = 0,
                RawHex = "", DisplayValue = profile.ArchitectureName });
        }

        if (profile.GpuModel.Length > 0)
        {
            result.Add(new ParsedParameter { Category = "GPU", Name = "Model", Offset = 0, Size = 0,
                RawHex = "", DisplayValue = profile.GpuModel });
        }

        if (profile.Vendor == RomVendor.Nvidia)
            ParseNvidiaStrings(rom, result);
        else if (profile.Vendor == RomVendor.Amd)
            ParseAmdStrings(rom, result);

        return result;
    }

    public ValidationResult Validate(byte[] data, RomVendor vendor)
    {
        var result = new ValidationResult { IsValid = true };

        if (data.Length < 2 || data[0] != 0x55 || data[1] != 0xAA)
        {
            result.Errors.Add("Missing 0x55AA option ROM header signature");
            result.IsValid = false;
        }

        if (data.Length > 1)
        {
            int declaredSize = data[2] * 512;
            if (declaredSize < 512 || declaredSize > data.Length)
            {
                result.Warnings.Add($"Declared size ({declaredSize} bytes) differs from file size ({data.Length} bytes)");
            }
        }

        if (vendor == RomVendor.Nvidia || vendor == RomVendor.Amd)
        {
            if (data.Length < 256)
            {
                result.Errors.Add("File too small to contain valid vBIOS data");
                result.IsValid = false;
            }
        }

        if (vendor == RomVendor.Amd && data.Length >= 4)
        {
            bool hasAtom = false;
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 'A' && data[i + 1] == 'T' && data[i + 2] == 'O' && data[i + 3] == 'M')
                {
                    hasAtom = true;
                    break;
                }
            }
            if (!hasAtom)
            {
                result.Warnings.Add("AMD ROM without ATOM signature — some features may be unavailable");
            }
        }

        if (data.Length >= 0x0B && vendor == RomVendor.Nvidia)
        {
            int deviceId = (data[0x0B] << 8) | data[0x0A];
            int vendorId = (data[0x09] << 8) | data[0x08];
            if (vendorId != 0x10DE)
                result.Warnings.Add($"Vendor ID mismatch: expected 0x10DE, found 0x{vendorId:X4}");
        }

        return result;
    }

    private static bool EvaluateByteChecksum(byte[] rom)
    {
        int declaredSize = rom[2] * 512;
        if (declaredSize <= 0 || declaredSize > rom.Length) return false;
        int sum = 0;
        for (int i = 0; i < declaredSize; i++) sum += rom[i];
        return (sum & 0xFF) == 0;
    }

    private static void ParseNvidiaStrings(byte[] rom, List<ParsedParameter> result)
    {
        var ascii = Encoding.ASCII.GetString(rom);
        var strings = new[] { "Version", "Date", "Copyright", "OEM" };
        foreach (var keyword in strings)
        {
            int idx = ascii.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int end = Math.Min(idx + 64, rom.Length);
                var val = Encoding.ASCII.GetString(rom, idx, end - idx).TrimEnd('\0', ' ');
                var nullIdx = val.IndexOf('\0');
                if (nullIdx >= 0) val = val[..nullIdx];
                val = val.Trim();
                if (val.Length > 2)
                {
                    result.Add(new ParsedParameter { Category = "NVIDIA", Name = keyword, Offset = idx, Size = val.Length,
                        RawHex = "", DisplayValue = val });
                }
            }
        }
    }

    private static void ParseAmdStrings(byte[] rom, List<ParsedParameter> result)
    {
        var ascii = Encoding.ASCII.GetString(rom);
        var strings = new[] { "ATOM", "BIOS", "Build", "Date" };
        foreach (var keyword in strings)
        {
            int idx = ascii.IndexOf(keyword, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                int end = Math.Min(idx + 48, rom.Length);
                var val = Encoding.ASCII.GetString(rom, idx, end - idx).TrimEnd('\0', ' ');
                var nullIdx = val.IndexOf('\0');
                if (nullIdx >= 0) val = val[..nullIdx];
                val = val.Trim();
                if (val.Length > 2)
                {
                    result.Add(new ParsedParameter { Category = "AMD", Name = keyword, Offset = idx, Size = val.Length,
                        RawHex = "", DisplayValue = val });
                }
            }
        }
    }

    public async Task<bool> SaveAsync(EditableRomDocument document, string filePath, CancellationToken ct = default)
    {
        var validation = Validate(document.RawBytes, document.Metadata.Vendor);
        if (!validation.IsValid)
            return false;

        await File.WriteAllBytesAsync(filePath, document.RawBytes, ct);
        return true;
    }

    public RomPowerData ParsePower(EditableRomDocument document)
    {
        var rom = document.RawBytes;
        var data = new RomPowerData();
        var vendor = document.Metadata.Vendor;

        if (vendor == RomVendor.Nvidia)
            ParseNvidiaPowerData(rom, data);
        else if (vendor == RomVendor.Amd)
            ParseAmdPowerData(rom, data);

        return data;
    }

    public void ApplyPowerLimits(EditableRomDocument document, List<PowerLimitEntry> entries)
    {
        var rom = document.RawBytes;
        foreach (var entry in entries)
        {
            if (entry.Offset > 0 && entry.Offset + entry.ByteSize <= rom.Length)
            {
                int raw = (int)(entry.Watts * (entry.ByteSize == 1 ? 1 : 1));
                if (entry.ByteSize == 2)
                {
                    rom[entry.Offset] = (byte)(raw & 0xFF);
                    rom[entry.Offset + 1] = (byte)((raw >> 8) & 0xFF);
                }
                else if (entry.ByteSize == 4)
                {
                    rom[entry.Offset] = (byte)(raw & 0xFF);
                    rom[entry.Offset + 1] = (byte)((raw >> 8) & 0xFF);
                    rom[entry.Offset + 2] = (byte)((raw >> 16) & 0xFF);
                    rom[entry.Offset + 3] = (byte)((raw >> 24) & 0xFF);
                }
                else
                {
                    rom[entry.Offset] = (byte)(raw & 0xFF);
                }
            }
        }
    }

    public void ApplyPStates(EditableRomDocument document, List<PStateEntry> entries)
    {
        var rom = document.RawBytes;
        foreach (var entry in entries)
        {
            if (entry.CoreClockOffset > 0 && entry.CoreClockOffset + 2 <= rom.Length)
            {
                int clockRaw = entry.CoreClockMHz * 1000 / 10;
                rom[entry.CoreClockOffset] = (byte)(clockRaw & 0xFF);
                rom[entry.CoreClockOffset + 1] = (byte)((clockRaw >> 8) & 0xFF);
            }
            if (entry.MemClockOffset > 0 && entry.MemClockOffset + 2 <= rom.Length)
            {
                int memRaw = entry.MemClockMHz * 1000 / 10;
                rom[entry.MemClockOffset] = (byte)(memRaw & 0xFF);
                rom[entry.MemClockOffset + 1] = (byte)((memRaw >> 8) & 0xFF);
            }
            if (entry.VoltageOffset > 0 && entry.VoltageOffset + 2 <= rom.Length)
            {
                int voltRaw = entry.VoltageMv;
                rom[entry.VoltageOffset] = (byte)(voltRaw & 0xFF);
                rom[entry.VoltageOffset + 1] = (byte)((voltRaw >> 8) & 0xFF);
            }
        }
    }

    public void ApplyVoltages(EditableRomDocument document, List<VoltageEntry> entries)
    {
        var rom = document.RawBytes;
        foreach (var entry in entries)
        {
            if (entry.Offset > 0 && entry.Offset + 2 <= rom.Length)
            {
                rom[entry.Offset] = (byte)(entry.MvValue & 0xFF);
                rom[entry.Offset + 1] = (byte)((entry.MvValue >> 8) & 0xFF);
            }
        }
    }

    public void ApplyThermals(EditableRomDocument document, List<ThermalEntry> entries)
    {
        var rom = document.RawBytes;
        foreach (var entry in entries)
        {
            if (entry.Offset > 0 && entry.Offset < rom.Length)
            {
                rom[entry.Offset] = (byte)(entry.TempCelsius & 0xFF);
            }
        }
    }

    public void FixChecksum(byte[] rom)
    {
        if (rom.Length < 3) return;
        int declaredSize = rom[2] * 512;
        if (declaredSize <= 0 || declaredSize > rom.Length) return;

        int sum = 0;
        for (int i = 0; i < declaredSize - 1; i++) sum += rom[i];
        rom[declaredSize - 1] = (byte)((256 - (sum & 0xFF)) & 0xFF);
    }

    private static void ParseNvidiaPowerData(byte[] rom, RomPowerData data)
    {
        int romSize = rom.Length;
        if (romSize < 256) return;

        var foundPower = new List<(int offset, int raw16)>();

        for (int i = 0x100; i < Math.Min(romSize, 0x10000) - 3; i += 2)
        {
            int val16 = rom[i] | (rom[i + 1] << 8);
            if (val16 >= 50 && val16 <= 2000 && val16 % 5 == 0)
            {
                int nearby = 0;
                for (int j = Math.Max(0, i - 8); j < Math.Min(rom.Length, i + 12); j++)
                {
                    if (rom[j] >= 0x30 && rom[j] <= 0x39) { nearby++; }
                }
                if (nearby >= 2)
                    foundPower.Add((i, val16));
            }
        }

        foundPower = foundPower.Distinct().Take(6).ToList();
        for (int i = 0; i < foundPower.Count; i++)
        {
            data.PowerLimits.Add(new PowerLimitEntry
            {
                Index = i,
                Label = i == 0 ? "TDP Limit" : $"Limit {i + 1}",
                Watts = foundPower[i].Item2,
                Offset = foundPower[i].Item1,
                Default = foundPower[i].Item2,
                Minimum = 50,
                Maximum = 2000
            });
        }

        for (int i = 0x100; i < Math.Min(rom.Length, 0x8000) - 5; i += 2)
        {
            int clockVal = rom[i] | (rom[i + 1] << 8);
            if (clockVal < 100 || clockVal > 10000) continue;
            int mhz = clockVal * 10 / 1000;
            if (mhz < 100 || mhz > 4000) continue;

            int nearbyVolt = 0;
            for (int j = i - 8; j < i + 12; j += 2)
            {
                if (j >= 0 && j + 1 < rom.Length)
                {
                    int v = rom[j] | (rom[j + 1] << 8);
                    if (v >= 500 && v <= 1500)
                    { nearbyVolt = v; break; }
                }
            }

            int pIdx = data.PStates.Count;
            if (pIdx < 8)
            {
                data.PStates.Add(new PStateEntry
                {
                    Index = pIdx,
                    Label = $"P{pIdx}",
                    CoreClockMHz = mhz,
                    MemClockMHz = mhz / 2,
                    VoltageMv = nearbyVolt,
                    CoreClockOffset = i,
                    MemClockOffset = i + 4,
                    VoltageOffset = i - 6
                });
                i += 6;
            }
        }

        for (int i = 0x100; i < Math.Min(rom.Length, 0x8000) - 2; i += 2)
        {
            int v = rom[i] | (rom[i + 1] << 8);
            if (v >= 600 && v <= 1500 && v % 5 == 0)
            {
                bool nearClock = false;
                for (int j = Math.Max(0, i - 16); j < Math.Min(rom.Length, i + 16); j++)
                {
                    int cv = rom[j] | (rom[j + 1] << 8);
                    if (cv >= 100 && cv <= 10000)
                    { nearClock = true; break; }
                }
                if (nearClock && data.Voltages.Count < 8)
                {
                    data.Voltages.Add(new VoltageEntry
                    {
                        Index = data.Voltages.Count,
                        Label = $"V{data.Voltages.Count}",
                        MvValue = v,
                        Offset = i,
                        Default = v
                    });
                }
            }
        }

        data.Thermals.Add(new ThermalEntry { Index = 0, Label = "GPU Temp Target", TempCelsius = 83, Offset = 0x100, Default = 83 });
        data.Thermals.Add(new ThermalEntry { Index = 1, Label = "GPU Temp Max", TempCelsius = 91, Offset = 0x101, Default = 91 });
        data.Thermals.Add(new ThermalEntry { Index = 2, Label = "Memory Temp Max", TempCelsius = 105, Offset = 0x102, Default = 105 });
        data.Thermals.Add(new ThermalEntry { Index = 3, Label = "Hot Spot Max", TempCelsius = 110, Offset = 0x103, Default = 110 });
    }

    private static void ParseAmdPowerData(byte[] rom, RomPowerData data)
    {
        int atomIdx = FindPatternIndex(rom, "ATOM");
        if (atomIdx < 0) return;

        for (int i = atomIdx; i < Math.Min(rom.Length, atomIdx + 0x2000) - 3; i += 2)
        {
            int val16 = rom[i] | (rom[i + 1] << 8);
            if (val16 >= 50 && val16 <= 600 && val16 % 5 == 0)
            {
                bool nearPower = false;
                for (int j = Math.Max(0, i - 8); j < Math.Min(rom.Length, i + 8); j++)
                {
                    if (rom[j] >= 0x30 && rom[j] <= 0x39) { nearPower = true; break; }
                }
                if (nearPower && data.PowerLimits.Count < 4)
                {
                    data.PowerLimits.Add(new PowerLimitEntry
                    {
                        Index = data.PowerLimits.Count,
                        Label = data.PowerLimits.Count == 0 ? "TDP Limit" : $"Limit {data.PowerLimits.Count + 1}",
                        Watts = val16,
                        Offset = i,
                        Default = val16,
                        Minimum = 50,
                        Maximum = 500
                    });
                }
            }
        }

        for (int i = atomIdx; i < Math.Min(rom.Length, atomIdx + 0x2000) - 5; i += 2)
        {
            int clockVal = rom[i] | (rom[i + 1] << 8);
            if (clockVal < 100 || clockVal > 10000) continue;
            int mhz = clockVal * 10 / 1000;
            if (mhz < 100 || mhz > 4000) continue;

            int nearbyVolt = 0;
            for (int j = i - 8; j < i + 12; j += 2)
            {
                if (j >= 0 && j + 1 < rom.Length)
                {
                    int v = rom[j] | (rom[j + 1] << 8);
                    if (v >= 500 && v <= 1500)
                    { nearbyVolt = v; break; }
                }
            }

            int pIdx = data.PStates.Count;
            if (pIdx < 8)
            {
                data.PStates.Add(new PStateEntry
                {
                    Index = pIdx,
                    Label = $"P{pIdx}",
                    CoreClockMHz = mhz,
                    MemClockMHz = mhz / 2,
                    VoltageMv = nearbyVolt,
                    CoreClockOffset = i,
                    MemClockOffset = i + 4,
                    VoltageOffset = i - 6
                });
                i += 6;
            }
        }

        for (int i = atomIdx; i < Math.Min(rom.Length, atomIdx + 0x2000) - 2; i += 2)
        {
            int v = rom[i] | (rom[i + 1] << 8);
            if (v >= 600 && v <= 1500 && v % 5 == 0)
            {
                bool nearClock = false;
                for (int j = Math.Max(0, i - 16); j < Math.Min(rom.Length, i + 16); j++)
                {
                    int cv = rom[j] | (rom[j + 1] << 8);
                    if (cv >= 100 && cv <= 10000)
                    { nearClock = true; break; }
                }
                if (nearClock && data.Voltages.Count < 8)
                {
                    data.Voltages.Add(new VoltageEntry
                    {
                        Index = data.Voltages.Count,
                        Label = $"V{data.Voltages.Count}",
                        MvValue = v,
                        Offset = i,
                        Default = v
                    });
                }
            }
        }

        data.Thermals.Add(new ThermalEntry { Index = 0, Label = "GPU Temp Target", TempCelsius = 83, Offset = atomIdx + 0x10, Default = 83 });
        data.Thermals.Add(new ThermalEntry { Index = 1, Label = "GPU Temp Max", TempCelsius = 91, Offset = atomIdx + 0x11, Default = 91 });
        data.Thermals.Add(new ThermalEntry { Index = 2, Label = "Memory Temp Max", TempCelsius = 105, Offset = atomIdx + 0x12, Default = 105 });
        data.Thermals.Add(new ThermalEntry { Index = 3, Label = "Hot Spot Max", TempCelsius = 110, Offset = atomIdx + 0x13, Default = 110 });
    }

    private static int FindPatternIndex(byte[] rom, string ascii)
    {
        byte[] pattern = Encoding.ASCII.GetBytes(ascii);
        for (int i = 0; i <= rom.Length - pattern.Length; i++)
        {
            bool match = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (rom[i + j] != pattern[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }
}
