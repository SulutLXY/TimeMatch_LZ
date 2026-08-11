using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace TimeMatch.Wpf.Converters;

/// <summary>
/// 将枚举值与参数比较，匹配时返回 Visible，否则返回 Collapsed。
/// 专门用于根据枚举状态切换界面面板显示。
/// </summary>
[ValueConversion(typeof(Enum), typeof(Visibility))]
public class EnumToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value == null || parameter == null)
            return Visibility.Collapsed;

        var valueString = value.ToString();
        var parameterString = parameter.ToString();

        return string.Equals(valueString, parameterString, StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
