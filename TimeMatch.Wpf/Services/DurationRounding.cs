namespace TimeMatch.Wpf.Services;

public static class DurationRounding
{
    /// <summary>
    /// 按视觉习惯取整：小数部分 >= 0.7 向上进一，否则向下舍去。
    /// </summary>
    public static double Round(double seconds)
    {
        if (seconds <= 0)
            return 0;

        var integerPart = (int)seconds;
        var fractionalPart = seconds - integerPart;

        return fractionalPart >= 0.7 ? integerPart + 1 : integerPart;
    }
}
