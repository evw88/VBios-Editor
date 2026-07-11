using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace colats.Services;

public enum GpuArchitecture
{
    Unknown,
    Tesla,
    Fermi,
    Kepler,
    Maxwell,
    Pascal,
    Volta,
    Turing,
    Ampere,
    AdaLovelace,
    Blackwell,
    TeraScale,
    GCN,
    GCN2,
    GCN3,
    GCN4,
    GCN5,
    RDNA1,
    RDNA2,
    RDNA3,
    RDNA4
}

public sealed record GpuDeviceEntry
{
    public string Vid { get; init; } = "";
    public string Did { get; init; } = "";
    public string Chip { get; init; } = "";
    public string Model { get; init; } = "";
}

public sealed class GpuDeviceDatabase
{
    private readonly Dictionary<string, GpuDeviceEntry> _entries = new();
    private int _version;
    private string _lastUpdated = "";

    private static readonly HttpClient _http = new();

    private static readonly Dictionary<string, GpuArchitecture> NvidiaChipPrefix = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NV"]   = GpuArchitecture.Tesla, ["NVxx"] = GpuArchitecture.Tesla,
        ["G80"]  = GpuArchitecture.Tesla, ["G84"]  = GpuArchitecture.Tesla,
        ["G86"]  = GpuArchitecture.Tesla, ["G92"]  = GpuArchitecture.Tesla,
        ["G94"]  = GpuArchitecture.Tesla, ["G96"]  = GpuArchitecture.Tesla,
        ["G98"]  = GpuArchitecture.Tesla, ["GT200"] = GpuArchitecture.Tesla,
        ["GF"]   = GpuArchitecture.Fermi,
        ["GK"]   = GpuArchitecture.Kepler,
        ["GM"]   = GpuArchitecture.Maxwell,
        ["GV100"] = GpuArchitecture.Volta,
        ["GP100"] = GpuArchitecture.Pascal, ["GP"]   = GpuArchitecture.Pascal,
        ["TU"]   = GpuArchitecture.Turing,
        ["GA"]   = GpuArchitecture.Ampere,
        ["AD"]   = GpuArchitecture.AdaLovelace,
        ["GB"]   = GpuArchitecture.Blackwell,
    };

    private static readonly Dictionary<string, GpuArchitecture> AmdChipFamily = new(StringComparer.OrdinalIgnoreCase)
    {
        ["R600"]    = GpuArchitecture.TeraScale,  ["RV770"]   = GpuArchitecture.TeraScale,
        ["Juniper"] = GpuArchitecture.TeraScale,  ["Cypress"] = GpuArchitecture.TeraScale,
        ["Redwood"] = GpuArchitecture.TeraScale,  ["Cedar"]   = GpuArchitecture.TeraScale,
        ["Turks"]   = GpuArchitecture.TeraScale,  ["Caicos"]  = GpuArchitecture.TeraScale,
        ["Barts"]   = GpuArchitecture.TeraScale,  ["Cayman"]  = GpuArchitecture.TeraScale,
        ["Tahiti"]  = GpuArchitecture.GCN,  ["Pitcairn"]  = GpuArchitecture.GCN,
        ["Cape Verde"] = GpuArchitecture.GCN,
        ["Hawaii"]  = GpuArchitecture.GCN2, ["Grenada"]  = GpuArchitecture.GCN2,
        ["Tonga"]   = GpuArchitecture.GCN3, ["Fiji"]     = GpuArchitecture.GCN3,
        ["Antigua"] = GpuArchitecture.GCN3,
        ["Polaris"] = GpuArchitecture.GCN4,
        ["Vega"]    = GpuArchitecture.GCN5,
        ["Navi10"]  = GpuArchitecture.RDNA1, ["Navi12"] = GpuArchitecture.RDNA1, ["Navi14"] = GpuArchitecture.RDNA1,
        ["Navi21"]  = GpuArchitecture.RDNA2, ["Navi22"] = GpuArchitecture.RDNA2, ["Navi23"] = GpuArchitecture.RDNA2,
        ["Navi31"]  = GpuArchitecture.RDNA3, ["Navi32"] = GpuArchitecture.RDNA3, ["Navi33"] = GpuArchitecture.RDNA3,
        ["Navi44"]  = GpuArchitecture.RDNA4, ["Navi48"] = GpuArchitecture.RDNA4,
    };

    public int EntryCount => _entries.Count;
    public string LastUpdated => _lastUpdated;

    public void LoadFromJson(string json)
    {
        _entries.Clear();
        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("version", out var v)) _version = v.GetInt32();
        if (root.TryGetProperty("lastUpdated", out var d)) _lastUpdated = d.GetString() ?? "";
        if (root.TryGetProperty("entries", out var entries))
        {
            foreach (var e in entries.EnumerateArray())
            {
                var vid = e.GetProperty("vid").GetString() ?? "";
                var did = e.GetProperty("did").GetString() ?? "";
                var chip = e.GetProperty("chip").GetString() ?? "";
                var model = e.GetProperty("model").GetString() ?? "";
                var key = $"{vid}:{did}";
                _entries[key] = new GpuDeviceEntry { Vid = vid, Did = did, Chip = chip, Model = model };
            }
        }
    }

    public GpuDeviceEntry? Find(string vendorHex, string deviceHex)
    {
        var key = $"{vendorHex.ToUpperInvariant()}:{deviceHex.ToUpperInvariant()}";
        return _entries.TryGetValue(key, out var entry) ? entry : null;
    }

    public GpuArchitecture DetectArchitecture(string chip)
    {
        if (string.IsNullOrEmpty(chip)) return GpuArchitecture.Unknown;

        if (chip.StartsWith("GA", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Ampere;
        if (chip.StartsWith("AD", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.AdaLovelace;
        if (chip.StartsWith("GB", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Blackwell;
        if (chip.StartsWith("TU", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Turing;
        if (chip.StartsWith("GV", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Volta;
        if (chip.StartsWith("GP", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Pascal;
        if (chip.StartsWith("GM", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Maxwell;
        if (chip.StartsWith("GK", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Kepler;
        if (chip.StartsWith("GF", StringComparison.OrdinalIgnoreCase)) return GpuArchitecture.Fermi;

        foreach (var kv in AmdChipFamily)
        {
            if (chip.StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }

        return GpuArchitecture.Unknown;
    }

    public static string ArchitectureDisplay(GpuArchitecture arch) => arch switch
    {
        GpuArchitecture.Tesla        => "Tesla (G80–GT200)",
        GpuArchitecture.Fermi        => "Fermi (GF100–GF119)",
        GpuArchitecture.Kepler       => "Kepler (GK1xx–GK2xx)",
        GpuArchitecture.Maxwell      => "Maxwell (GM10x–GM20x)",
        GpuArchitecture.Pascal       => "Pascal (GP10x)",
        GpuArchitecture.Volta        => "Volta (GV100)",
        GpuArchitecture.Turing       => "Turing (TU1xx)",
        GpuArchitecture.Ampere       => "Ampere (GA10x)",
        GpuArchitecture.AdaLovelace  => "Ada Lovelace (AD10x)",
        GpuArchitecture.Blackwell    => "Blackwell (GB20x)",
        GpuArchitecture.TeraScale    => "TeraScale",
        GpuArchitecture.GCN          => "GCN 1 (Southern Islands)",
        GpuArchitecture.GCN2         => "GCN 2 (Sea Islands)",
        GpuArchitecture.GCN3         => "GCN 3 (Volcanic Islands)",
        GpuArchitecture.GCN4         => "GCN 4 (Polaris)",
        GpuArchitecture.GCN5         => "GCN 5 (Vega)",
        GpuArchitecture.RDNA1        => "RDNA 1 (Navi 1x)",
        GpuArchitecture.RDNA2        => "RDNA 2 (Navi 2x)",
        GpuArchitecture.RDNA3        => "RDNA 3 (Navi 3x)",
        GpuArchitecture.RDNA4        => "RDNA 4 (Navi 4x)",
        _                             => "Unknown"
    };

    public async Task<int> UpdateFromWebAsync()
    {
        try
        {
            var response = await _http.GetStringAsync("https://pci-ids.ucw.cz/v2.2/pci.ids");
            var added = ParsePciIds(response);
            _lastUpdated = DateTime.UtcNow.ToString("yyyy-MM-dd");
            return added;
        }
        catch
        {
            return 0;
        }
    }

    private int ParsePciIds(string text)
    {
        int added = 0;
        string currentVid = "";

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;

            if (!line.StartsWith('\t'))
            {
                var parts = line.Split(' ', 2);
                if (parts.Length >= 1) currentVid = parts[0].ToUpperInvariant();
            }
            else if (line.StartsWith('\t') && !line.StartsWith("\t\t"))
            {
                var stripped = line.TrimStart('\t');
                var parts = stripped.Split(' ', 2);
                if (parts.Length >= 2 && currentVid == "10DE")
                {
                    var did = parts[0].ToUpperInvariant();
                    var name = parts[1].Trim();
                    var chip = InferNvidiaChipFromDeviceId(did);
                    var key = $"{currentVid}:{did}";
                    if (!_entries.ContainsKey(key))
                    {
                        _entries[key] = new GpuDeviceEntry { Vid = currentVid, Did = did, Chip = chip, Model = $"NVIDIA {name}" };
                        added++;
                    }
                }
                else if (parts.Length >= 2 && currentVid == "1002")
                {
                    var did = parts[0].ToUpperInvariant();
                    var name = parts[1].Trim();
                    var chip = InferAmdChipFromDeviceId(did);
                    var key = $"{currentVid}:{did}";
                    if (!_entries.ContainsKey(key))
                    {
                        _entries[key] = new GpuDeviceEntry { Vid = currentVid, Did = did, Chip = chip, Model = $"AMD {name}" };
                        added++;
                    }
                }
            }
        }
        return added;
    }

    private static string InferNvidiaChipFromDeviceId(string did)
    {
        if (!int.TryParse(did, System.Globalization.NumberStyles.HexNumber, null, out var id)) return "";
        return id switch
        {
            >= 0x0400 and <= 0x04FF => "GF100",
            >= 0x0500 and <= 0x05FF => "GF10x",
            >= 0x0600 and <= 0x063F => "G80",
            >= 0x0640 and <= 0x067F => "G84",
            >= 0x06C0 and <= 0x06FF => "G92",
            >= 0x0840 and <= 0x087F => "G94",
            >= 0x0A20 and <= 0x0A3F => "GT216",
            >= 0x0A60 and <= 0x0A7F => "GT214",
            >= 0x0A90 and <= 0x0A9F => "GT218",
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
            >= 0x1240 and <= 0x127F => "GK208",
            >= 0x1280 and <= 0x12BF => "GK208",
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
            >= 0x2600 and <= 0x267F => "AD102",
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

    private static string InferAmdChipFromDeviceId(string did)
    {
        if (!int.TryParse(did, System.Globalization.NumberStyles.HexNumber, null, out var id)) return "";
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

    public string ToJson()
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        var obj = new
        {
            version = _version,
            lastUpdated = _lastUpdated,
            entries = _entries.Values
        };
        return JsonSerializer.Serialize(obj, options);
    }

    public static GpuDeviceDatabase LoadBundled()
    {
        var db = new GpuDeviceDatabase();
        try
        {
            var assembly = typeof(GpuDeviceDatabase).Assembly;
            using var stream = assembly.GetManifestResourceStream("colats.Data.gpu_device_ids.json");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                db.LoadFromJson(reader.ReadToEnd());
            }
        }
        catch { }
        return db;
    }
}
