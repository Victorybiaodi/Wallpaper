namespace WallpaperApp.Services;

/// <summary>
/// 按经纬度估算当地日出/日落时刻（NOAA 太阳位置近似公式，结果按本地时区返回）。
///  pure calculation，无网络依赖；极昼/极夜地区退化为 06:00 / 18:00。
/// </summary>
public static class SunriseSunsetCalculator
{
    private const double Zenith = 90.833; // 太阳上缘，含大气折射修正

    /// <summary>计算指定日期、指定地点的日出与日落本地时间。</summary>
    public static (TimeOnly Sunrise, TimeOnly Sunset) Calculate(DateOnly date, double latitude, double longitude)
    {
        var lat = Math.Clamp(latitude, -89.8, 89.8);
        var lng = Math.Clamp(longitude, -180.0, 180.0);

        // 以当地正午 12:00 为基准的太阳时角计算（NOAA 常用简化式）
        var dayOfYear = date.DayOfYear;
        var gamma = 2.0 * Math.PI / 365.0 * (dayOfYear - 1);
        var eqTime = 229.18 * (
            0.000075
            + 0.001868 * Math.Cos(gamma)
            - 0.032077 * Math.Sin(gamma)
            - 0.014615 * Math.Cos(2 * gamma)
            - 0.040849 * Math.Sin(2 * gamma));
        var declination = 0.006918
            - 0.399912 * Math.Cos(gamma)
            + 0.070257 * Math.Sin(gamma)
            - 0.006758 * Math.Cos(2 * gamma)
            + 0.000907 * Math.Sin(2 * gamma)
            - 0.002697 * Math.Cos(3 * gamma)
            + 0.00148 * Math.Sin(3 * gamma);

        var latRad = lat * Math.PI / 180.0;
        var cosHourAngle = Math.Cos(Zenith * Math.PI / 180.0)
            / (Math.Cos(latRad) * Math.Cos(declination))
            - Math.Tan(latRad) * Math.Tan(declination);

        // 极昼或极夜：没有正常的日出/日落，给一个稳定的兜底值
        if (cosHourAngle is < -1.0 or > 1.0 || double.IsNaN(cosHourAngle))
        {
            return (new TimeOnly(6, 0), new TimeOnly(18, 0));
        }

        var hourAngle = Math.Acos(cosHourAngle) * 180.0 / Math.PI;
        var sunriseUtcMinutes = 720.0 - 4.0 * (lng + hourAngle) - eqTime;
        var sunsetUtcMinutes = 720.0 - 4.0 * (lng - hourAngle) - eqTime;

        var utcMidnight = new DateTime(date.Year, date.Month, date.Day, 0, 0, 0, DateTimeKind.Utc);
        var sunriseLocal = utcMidnight.AddMinutes(sunriseUtcMinutes).ToLocalTime();
        var sunsetLocal = utcMidnight.AddMinutes(sunsetUtcMinutes).ToLocalTime();

        return (TimeOnly.FromDateTime(sunriseLocal), TimeOnly.FromDateTime(sunsetLocal));
    }
}
