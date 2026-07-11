using Avalonia.Data.Converters;
using System;
using System.Globalization;

namespace colats.Converters;

public class BooleanToWidthConverter : IValueConverter
{
    public double TrueValue { get; set; } = 220;
    public double FalseValue { get; set; } = 56;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool b)
            return b ? TrueValue : FalseValue;
        return FalseValue;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
