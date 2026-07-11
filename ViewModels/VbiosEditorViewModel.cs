using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using colats.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace colats.ViewModels;

public partial class VbiosEditorViewModel : ViewModelBase
{
    private readonly IVbiosEditorService _editorService;
    private readonly IOperationLogService _log;
    private readonly GpuDeviceDatabase? _deviceDb;

    private EditableRomDocument? _document;
    private RomSupportProfile _currentProfile;

    [ObservableProperty] private string _filePath = "";
    [ObservableProperty] private string _fileSizeDisplay = "";
    [ObservableProperty] private string _sha256 = "";
    [ObservableProperty] private string _vendorDisplay = "";
    [ObservableProperty] private string _modeLabel = "Inspector Only";
    [ObservableProperty] private string _architectureDisplay = "";
    [ObservableProperty] private string _chipDisplay = "";
    [ObservableProperty] private string _gpuModelDisplay = "";

    [ObservableProperty] private string _readableDisplay = "—";
    [ObservableProperty] private string _parsableDisplay = "—";
    [ObservableProperty] private string _checksumDisplay = "—";
    [ObservableProperty] private string _protectionDisplay = "—";
    [ObservableProperty] private string _exportableDisplay = "—";

    [ObservableProperty] private string _badgeText = "Load a ROM to begin";

    [ObservableProperty] private bool _hasDocument = false;
    [ObservableProperty] private bool _isLoading = false;
    [ObservableProperty] private bool _isEditMode = false;
    [ObservableProperty] private bool _editEnabled = false;
    [ObservableProperty] private bool _canSave = false;
    [ObservableProperty] private string _errorMessage = "";
    [ObservableProperty] private string _saveStatusMessage = "";
    [ObservableProperty] private string _previewText = "";
    [ObservableProperty] private string _deviceDbStatus = "";

    public ObservableCollection<ParsedParameter> ParsedParameters { get; } = new();
    public ObservableCollection<string> ValidationErrors { get; } = new();
    public ObservableCollection<string> ValidationWarnings { get; } = new();

    public VbiosEditorViewModel(IVbiosEditorService editorService, IOperationLogService log, GpuDeviceDatabase? deviceDb = null)
    {
        _editorService = editorService;
        _log = log;
        _deviceDb = deviceDb;
        _currentProfile = new RomSupportProfile(RomVendor.Unknown, GpuArchitecture.Unknown, "", "", "",
            false, false, false, false, ChecksumStatus.NotEvaluated, ProtectionStatus.Unknown,
            FlashLikelihood.Unknown, "");
        _deviceDbStatus = $"Device DB: {_deviceDb?.EntryCount ?? 0} entries";
    }

    [RelayCommand]
    private async Task OpenRomAsync()
    {
        var window = GetMainWindow();
        if (window is null) { ErrorMessage = "Cannot open file dialog."; return; }

        try
        {
            var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open ROM / vBIOS File",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("ROM / BIN files") { Patterns = new[] { "*.rom", "*.bin", "*.vbios" } },
                    new FilePickerFileType("All files") { Patterns = new[] { "*" } }
                }
            });

            if (files is null || files.Count == 0) return;
            var path = files[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;

            IsLoading = true;
            HasDocument = false;
            ErrorMessage = "";
            SaveStatusMessage = "";
            ResetDisplays();

            _document = await _editorService.OpenAsync(path);
            _currentProfile = _editorService.Inspect(_document);
            PopulateMetadata(_document);
            RunValidate(_document);
            ParseParams(_document, _currentProfile);

            HasDocument = true;
            EditEnabled = true;
            IsEditMode = false;
            CanSave = false;

            _log.LogInfo($"[VbiosEditor] Loaded: {Path.GetFileName(path)} — {_currentProfile.ArchitectureName}");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to open ROM: {ex.Message}";
            _log.LogError($"[VbiosEditor] OpenRomAsync failed: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void Edit()
    {
        if (_document is null) return;
        IsEditMode = !IsEditMode;
        CanSave = IsEditMode;
        SaveStatusMessage = IsEditMode ? "Edit mode — modify values below, then save" : "";
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_document is null || _currentProfile is null) return;

        var validation = _editorService.Validate(_document.RawBytes, _document.Metadata.Vendor);
        ValidationErrors.Clear();
        ValidationWarnings.Clear();
        foreach (var e in validation.Errors) ValidationErrors.Add(e);
        foreach (var w in validation.Warnings) ValidationWarnings.Add(w);

        if (!validation.IsValid)
        {
            SaveStatusMessage = $"Save blocked: {validation.Errors.Count} error(s)";
            return;
        }

        var window = GetMainWindow();
        if (window is null) return;

        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Modified ROM",
                DefaultExtension = "rom",
                SuggestedFileName = $"modified_{Path.GetFileNameWithoutExtension(_document.Metadata.FilePath)}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("ROM files") { Patterns = new[] { "*.rom", "*.bin" } }
                }
            });

            if (file is null) return;
            var savePath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(savePath)) return;

            var success = await _editorService.SaveAsync(_document, savePath);
            if (success)
            {
                SaveStatusMessage = $"Saved to: {Path.GetFileName(savePath)}";
                IsEditMode = false;
                CanSave = false;
                _log.LogInfo($"[VbiosEditor] ROM saved to: {savePath}");
            }
            else
            {
                SaveStatusMessage = "Save failed — validation errors";
            }
        }
        catch (Exception ex)
        {
            SaveStatusMessage = $"Save failed: {ex.Message}";
            _log.LogError($"[VbiosEditor] SaveAsync failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private void Validate()
    {
        if (_document is null) { ErrorMessage = "No ROM loaded."; return; }
        RunValidate(_document);
    }

    [RelayCommand]
    private async Task UpdateDeviceDatabaseAsync()
    {
        if (_deviceDb is null) { DeviceDbStatus = "Device DB not available"; return; }

        DeviceDbStatus = "Updating from PCI ID database...";
        try
        {
            var added = await _deviceDb.UpdateFromWebAsync();
            DeviceDbStatus = $"Updated: {_deviceDb.EntryCount} entries (+{added} new)";
            _log.LogInfo($"[VbiosEditor] Device database updated: +{added} entries");
        }
        catch (Exception ex)
        {
            DeviceDbStatus = $"Update failed: {ex.Message}";
            _log.LogError($"[VbiosEditor] Device database update failed: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ExportReportAsync()
    {
        if (_document is null) { ErrorMessage = "No ROM loaded."; return; }

        var window = GetMainWindow();
        if (window is null) return;

        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Inspector Report",
                DefaultExtension = "json",
                SuggestedFileName = $"inspector_{Path.GetFileNameWithoutExtension(_document.Metadata.FilePath)}",
                FileTypeChoices = new[]
                {
                    new FilePickerFileType("JSON report") { Patterns = new[] { "*.json" } },
                    new FilePickerFileType("Text report") { Patterns = new[] { "*.txt" } }
                }
            });

            if (file is null) return;
            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrEmpty(localPath)) return;

            var profile = _editorService.Inspect(_document);
            var parameters = _editorService.ParseParameters(_document, profile);

            if (localPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var report = new
                {
                    GeneratedUtc = DateTime.UtcNow,
                    File = _document.Metadata.FilePath,
                    SizeBytes = _document.Metadata.FileSizeBytes,
                    Sha256 = _document.Metadata.Sha256,
                    Vendor = _document.Metadata.Vendor.ToString(),
                    Architecture = profile.ArchitectureName,
                    ChipCode = profile.ChipCode,
                    GpuModel = profile.GpuModel,
                    ParsedParameters = parameters.Select(p => new { p.Category, p.Name, p.DisplayValue, Offset = $"0x{p.Offset:X}" }),
                    Capability = new { profile.Readable, profile.Parsable, profile.Editable, profile.Exportable, Checksum = profile.Checksum.ToString(), profile.Reason }
                };
                await File.WriteAllTextAsync(localPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                var sb = new StringBuilder();
                sb.AppendLine("vBIOS Inspector Report");
                sb.AppendLine($"Generated: {DateTime.UtcNow:O}");
                sb.AppendLine($"File: {_document.Metadata.FilePath}");
                sb.AppendLine($"Vendor: {profile.Vendor}");
                sb.AppendLine($"Architecture: {profile.ArchitectureName}");
                sb.AppendLine($"Chip: {profile.ChipCode}");
                sb.AppendLine($"Model: {profile.GpuModel}");
                sb.AppendLine();
                foreach (var p in parameters)
                    sb.AppendLine($"[{p.Category}] {p.Name}: {p.DisplayValue}");
                await File.WriteAllTextAsync(localPath, sb.ToString());
            }

            _log.LogInfo($"[VbiosEditor] Report exported: {localPath}");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Export failed: {ex.Message}";
        }
    }

    private void PopulateMetadata(EditableRomDocument doc)
    {
        FilePath = doc.Metadata.FilePath;
        FileSizeDisplay = $"{doc.Metadata.FileSizeBytes:N0} bytes";
        Sha256 = doc.Metadata.Sha256;
        VendorDisplay = _currentProfile.Vendor.ToString();
        ModeLabel = _currentProfile.Parsable ? "Editable" : "Binary Inspector";
        ArchitectureDisplay = _currentProfile.ArchitectureName;
        ChipDisplay = _currentProfile.ChipCode;
        GpuModelDisplay = _currentProfile.GpuModel;

        var preview = new StringBuilder();
        int previewLen = Math.Min(512, doc.RawBytes.Length);
        for (int i = 0; i < previewLen; i += 16)
        {
            int end = Math.Min(i + 16, previewLen);
            preview.Append($"{i:X4}  ");
            for (int j = i; j < end; j++)
                preview.Append($"{doc.RawBytes[j]:X2} ");
            for (int j = end; j < i + 16; j++)
                preview.Append("   ");
            preview.Append(" |");
            for (int j = i; j < end; j++)
            {
                char c = (char)doc.RawBytes[j];
                preview.Append(c >= 0x20 && c < 0x7F ? c : '.');
            }
            preview.AppendLine("|");
        }
        if (doc.RawBytes.Length > 512)
            preview.AppendLine($"... ({doc.RawBytes.Length - 512:N0} more bytes)");
        PreviewText = preview.ToString();
    }

    private void RunValidate(EditableRomDocument doc)
    {
        var p = _editorService.Inspect(doc);
        var validation = _editorService.Validate(doc.RawBytes, p.Vendor);

        ReadableDisplay = p.Readable ? "Loaded OK" : "Read failed";
        ParsableDisplay = p.Parsable ? "Header valid" : "Not recognized";
        ChecksumDisplay = p.Checksum == ChecksumStatus.Verified ? "Verified" :
                          p.Checksum == ChecksumStatus.Mismatch ? "Mismatch" : "N/A";
        ProtectionDisplay = p.Protection == ProtectionStatus.NotDetected ? "None detected" : "Unknown";
        ExportableDisplay = p.Exportable ? "Ready" : $"Blocked — {p.Reason}";

        BadgeText = p.Parsable
            ? $"{p.ArchitectureName} — {p.ChipCode} — {p.Reason}"
            : "Binary inspector — no architecture detected";

        ModeLabel = p.Parsable ? "Editable" : "Inspector Only";
    }

    private void ParseParams(EditableRomDocument doc, RomSupportProfile profile)
    {
        ParsedParameters.Clear();
        var parameters = _editorService.ParseParameters(doc, profile);
        foreach (var p in parameters)
            ParsedParameters.Add(p);
    }

    private void ResetDisplays()
    {
        FilePath = FileSizeDisplay = Sha256 = VendorDisplay = PreviewText = "";
        ArchitectureDisplay = ChipDisplay = GpuModelDisplay = "";
        ReadableDisplay = ParsableDisplay = ChecksumDisplay = ProtectionDisplay = ExportableDisplay = "—";
        BadgeText = "Load a ROM to begin";
        ModeLabel = "Inspector Only";
        ParsedParameters.Clear();
        ValidationErrors.Clear();
        ValidationWarnings.Clear();
    }

    private static Window? GetMainWindow()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }
}
