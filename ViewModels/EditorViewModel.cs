using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using colats.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace colats.ViewModels;

public partial class EditorViewModel : ViewModelBase
{
    private readonly IVbiosEditorService _editorService;
    private readonly IOperationLogService _log;

    private EditableRomDocument? _document;

    [ObservableProperty] private bool _hasDocument;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _gpuTitle = "";
    [ObservableProperty] private string _gpuArch = "";
    [ObservableProperty] private string _romVersion = "";
    [ObservableProperty] private string _gpuModel = "";
    [ObservableProperty] private int _selectedTab;
    [ObservableProperty] private string _hexEditorText = "";

    private byte[] _romBytes = Array.Empty<byte>();

    public ObservableCollection<PowerLimitEntry> PowerLimits { get; } = new();
    public ObservableCollection<PStateEntry> PStates { get; } = new();
    public ObservableCollection<VoltageEntry> Voltages { get; } = new();
    public ObservableCollection<ThermalEntry> Thermals { get; } = new();
    public ObservableCollection<MemoryStrapEntry> MemoryStraps { get; } = new();

    public EditorViewModel(IVbiosEditorService editorService, IOperationLogService log)
    {
        _editorService = editorService;
        _log = log;
    }

    [RelayCommand]
    private async Task OpenRomAsync()
    {
        var window = GetMainWindow();
        if (window is null) return;

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open vBIOS ROM for Editing",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("ROM / BIN files") { Patterns = new[] { "*.rom", "*.bin", "*.vbios" } },
                new FilePickerFileType("All files"){ Patterns = new[] { "*" } }
            }
        });

        if (files is null || files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        IsLoading = true;
        HasDocument = false;
        ErrorMessage = "";
        ClearData();

        try
        {
            _document = await _editorService.OpenAsync(path);
            _romBytes = _document.RawBytes;
            var profile = _editorService.Inspect(_document);
            var power = _editorService.ParsePower(_document);

            GpuTitle = profile.GpuModel ?? Path.GetFileName(path);
            GpuArch = profile.ArchitectureName;
            RomVersion = Path.GetFileName(path);
            GpuModel = profile.ChipCode;

            PowerLimits.Clear();
            foreach (var p in power.PowerLimits) PowerLimits.Add(p);

            PStates.Clear();
            foreach (var p in power.PStates) PStates.Add(p);

            Voltages.Clear();
            foreach (var v in power.Voltages) Voltages.Add(v);

            Thermals.Clear();
            foreach (var t in power.Thermals) Thermals.Add(t);

            HasDocument = true;
            HexEditorText = FormatHexDump(_romBytes);
            StatusText = $"Loaded: {Path.GetFileName(path)} — {power.PowerLimits.Count} power entries, {PStates.Count} P-states";
            _log.LogInfo($"[Editor] Loaded {Path.GetFileName(path)} for editing");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load ROM: {ex.Message}";
            _log.LogError($"[Editor] Open failed: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_document is null) return;

        try
        {
            ApplyHexEdits();
            _editorService.ApplyPowerLimits(_document, PowerLimits.ToList());
            _editorService.ApplyPStates(_document, PStates.ToList());
            _editorService.ApplyVoltages(_document, Voltages.ToList());
            _editorService.ApplyThermals(_document, Thermals.ToList());
            _editorService.FixChecksum(_document.RawBytes);

            var window = GetMainWindow();
            if (window is null) return;

            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Modified vBIOS ROM",
                DefaultExtension = "rom",
                SuggestedFileName = $"edited_{Path.GetFileNameWithoutExtension(_document.Metadata.FilePath)}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("ROM files") { Patterns = new[] { "*.rom", "*.bin" } }
                }
            });

            if (file is null) return;
            var savePath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(savePath)) return;

            var success = await _editorService.SaveAsync(_document, savePath);
            StatusText = success
                ? $"Saved to: {Path.GetFileName(savePath)} (checksum fixed)"
                : "Save failed";
            _log.LogInfo($"[Editor] Saved to {savePath}");
        }
        catch (Exception ex)
        {
            StatusText = $"Save error: {ex.Message}";
            _log.LogError($"[Editor] Save failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ResetToDefaults()
    {
        foreach (var p in PowerLimits)
            p.Watts = p.Default;
        foreach (var v in Voltages)
            v.MvValue = v.Default;
        StatusText = "Reset to default values";
    }

    private void ClearData()
    {
        PowerLimits.Clear();
        PStates.Clear();
        Voltages.Clear();
        Thermals.Clear();
        MemoryStraps.Clear();
    }

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }

    private void ApplyHexEdits()
    {
        if (_document is null) return;
        var parsed = ParseHexDump(HexEditorText);
        if (parsed is not null && parsed.Length > 0)
        {
            int copyLen = Math.Min(parsed.Length, _document.RawBytes.Length);
            Array.Copy(parsed, _document.RawBytes, copyLen);
            _romBytes = _document.RawBytes;
        }
    }

    private static string FormatHexDump(byte[] data)
    {
        int max = Math.Min(data.Length, 65536);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < max; i += 16)
        {
            sb.Append($"{i:X8}  ");
            for (int j = 0; j < 16; j++)
            {
                if (i + j < max)
                    sb.Append($"{data[i + j]:X2} ");
                else
                    sb.Append("   ");
                if (j == 7) sb.Append(" ");
            }
            sb.Append("  ");
            for (int j = 0; j < 16 && i + j < max; j++)
            {
                char c = (char)data[i + j];
                sb.Append(c >= 32 && c < 127 ? c : '.');
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static byte[]? ParseHexDump(string hexText)
    {
        var lines = hexText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var bytes = new List<byte>();
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length < 10) continue;
            var hexPart = trimmed[10..];
            if (hexPart.Length < 2) continue;
            var parts = hexPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                if (part.Length == 2 && byte.TryParse(part, System.Globalization.NumberStyles.HexNumber, null, out var b))
                    bytes.Add(b);
                else if (part.Length > 2)
                    break;
            }
        }
        return bytes.Count > 0 ? bytes.ToArray() : null;
    }
}
