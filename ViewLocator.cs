using System;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using colats.ViewModels;

namespace colats;

/// <summary>
/// Given a view model, returns the corresponding view if possible.
/// Hardened against reflection failures — returns an error TextBlock
/// instead of crashing the app.
/// </summary>
[RequiresUnreferencedCode(
    "Default implementation of ViewLocator involves reflection which may be trimmed away.",
    Url = "https://docs.avaloniaui.net/docs/concepts/view-locator")]
public class ViewLocator : IDataTemplate
{
    public Control? Build(object? param)
    {
        if (param is null)
            return null;

        try
        {
            var fullName = param.GetType().FullName;
            if (string.IsNullOrEmpty(fullName))
                return new TextBlock { Text = "Error: ViewModel type has no FullName." };

            var name = fullName.Replace("ViewModel", "View", StringComparison.Ordinal);
            var type = Type.GetType(name);

            if (type is null)
                return new TextBlock { Text = $"View not found: {name}" };

            var instance = Activator.CreateInstance(type);
            if (instance is Control control)
                return control;

            return new TextBlock { Text = $"Type is not a Control: {name}" };
        }
        catch (Exception ex)
        {
            // Reflection or constructor failure — show the error inline
            // instead of crashing the entire application.
            System.Diagnostics.Debug.WriteLine($"[ViewLocator] Failed to create view for {param.GetType().Name}: {ex.Message}");
            return new TextBlock { Text = $"View creation failed: {ex.Message}" };
        }
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}
