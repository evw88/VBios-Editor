using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace colats.Converters;

public class WidthToColumnsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double width)
        {
            double minWidth = 260;
            int maxColumns = 4;
            if (parameter is string s)
            {
                var parts = s.Split(',');
                if (parts.Length > 0 && double.TryParse(parts[0], out var mw))
                    minWidth = mw;
                if (parts.Length > 1 && int.TryParse(parts[1], out var mx))
                    maxColumns = mx;
            }
            return Math.Max(1, Math.Min(maxColumns, (int)(width / minWidth)));
        }
        return 1;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
