using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using TimeMatch.Wpf.Models;

namespace TimeMatch.Wpf.Converters;

public class EnumDescriptionConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value switch
        {
            WatermarkPosition.Center => "居中（防盗录）",
            WatermarkPosition.BottomRight => "右下角",
            WatermarkPosition.TopLeft => "左上角",
            WatermarkPosition.Tile => "全屏平铺",
            WatermarkPosition.Drift => "随机漂移",
            VideoOutputMode.Watermark => "视频水印",
            VideoOutputMode.Transcode => "MOV 转 MP4 压缩",
            VideoOutputMode.ExcelBatch => "表格批量处理",
            VideoOutputMode.Merge => "视频合并",
            VideoOutputMode.Split => "视频拆分",
            _ => value?.ToString() ?? string.Empty
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

[ValueConversion(typeof(bool), typeof(Visibility))]
public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool b && b)
            return Visibility.Visible;
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is Visibility visibility && visibility == Visibility.Visible;
    }
}

[ValueConversion(typeof(bool), typeof(string))]
public class BoolToYesNoConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? "是" : "否";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value as string == "是";
    }
}

public class ProcessingModeDescriptionConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is ProcessingMode mode)
        {
            return mode switch
            {
                ProcessingMode.VideoOnly => "仅视频统计",
                ProcessingMode.TableOnly => "仅表格分类",
                ProcessingMode.VideoAndTable => "视频 + 表格对照",
                _ => mode.ToString()
            };
        }
        return value?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class PlatformDescriptionConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Platform platform)
        {
            return platform switch
            {
                Platform.DeepSeek => "DeepSeek",
                Platform.Yunwu => "云雾",
                _ => platform.ToString()
            };
        }
        return value?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

[ValueConversion(typeof(System.Collections.IEnumerable), typeof(string))]
public class StringListJoinConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is System.Collections.IEnumerable enumerable)
        {
            var items = new List<string>();
            foreach (var item in enumerable)
            {
                items.Add(item?.ToString() ?? string.Empty);
            }
            return string.Join(", ", items);
        }
        return value?.ToString() ?? string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
