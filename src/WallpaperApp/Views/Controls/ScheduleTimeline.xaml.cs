using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WallpaperApp.Views.Controls;

/// <summary>
/// 24 小时定时时间轴：参照主流深色模式软件，直观显示浅色/深色时段边界、
/// 太阳与月亮图标、0–24 时刻刻度。纯自绘，颜色由依赖属性注入，随主题动态刷新。
/// </summary>
public sealed partial class ScheduleTimeline : UserControl
{
    public static readonly DependencyProperty DarkStartProperty = DependencyProperty.Register(
        nameof(DarkStart), typeof(TimeOnly), typeof(ScheduleTimeline),
        new PropertyMetadata(new TimeOnly(18, 0), OnVisualChanged));

    public static readonly DependencyProperty LightStartProperty = DependencyProperty.Register(
        nameof(LightStart), typeof(TimeOnly), typeof(ScheduleTimeline),
        new PropertyMetadata(new TimeOnly(6, 0), OnVisualChanged));

    public static readonly DependencyProperty DarkLabelProperty = DependencyProperty.Register(
        nameof(DarkLabel), typeof(string), typeof(ScheduleTimeline),
        new PropertyMetadata("18:00", OnVisualChanged));

    public static readonly DependencyProperty LightLabelProperty = DependencyProperty.Register(
        nameof(LightLabel), typeof(string), typeof(ScheduleTimeline),
        new PropertyMetadata("6:00", OnVisualChanged));

    public static readonly DependencyProperty SunMarkersProperty = DependencyProperty.Register(
        nameof(SunMarkers), typeof(bool), typeof(ScheduleTimeline),
        new PropertyMetadata(false, OnVisualChanged));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(ScheduleTimeline),
        new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(ScheduleTimeline),
        new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        nameof(TextBrush), typeof(Brush), typeof(ScheduleTimeline),
        new PropertyMetadata(null, OnVisualChanged));

    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(
        nameof(IconBrush), typeof(Brush), typeof(ScheduleTimeline),
        new PropertyMetadata(null, OnVisualChanged));

    public TimeOnly DarkStart { get => (TimeOnly)GetValue(DarkStartProperty); set => SetValue(DarkStartProperty, value); }
    public TimeOnly LightStart { get => (TimeOnly)GetValue(LightStartProperty); set => SetValue(LightStartProperty, value); }
    public string DarkLabel { get => (string)GetValue(DarkLabelProperty); set => SetValue(DarkLabelProperty, value); }
    public string LightLabel { get => (string)GetValue(LightLabelProperty); set => SetValue(LightLabelProperty, value); }
    public bool SunMarkers { get => (bool)GetValue(SunMarkersProperty); set => SetValue(SunMarkersProperty, value); }
    public Brush? BarBrush { get => (Brush?)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush? TextBrush { get => (Brush?)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }
    public Brush? IconBrush { get => (Brush?)GetValue(IconBrushProperty); set => SetValue(IconBrushProperty, value); }

    public ScheduleTimeline()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Render();
        Loaded += (_, _) => Render();
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((ScheduleTimeline)d).Render();

    private void Render()
    {
        var canvas = TimelineCanvas;
        if (canvas is null || canvas.ActualWidth <= 0) return;
        canvas.Children.Clear();

        var w = canvas.ActualWidth;
        const double barY = 34, barH = 30, tickY = 70;
        var bar = BarBrush ?? Brushes.SteelBlue;
        var track = TrackBrush ?? Brushes.Gray;
        var text = TextBrush ?? Brushes.Gray;
        var icon = IconBrush ?? Brushes.White;

        var darkMin = DarkStart.Hour * 60 + DarkStart.Minute;
        var lightMin = LightStart.Hour * 60 + LightStart.Minute;
        var segments = BuildSegments(darkMin, lightMin); // 深色段（分钟），可跨午夜拆两段

        // 底条（浅色时段）
        AddRect(canvas, 0, barY, w, barH, track, 4);

        // 深色时段
        foreach (var (from, to) in segments)
        {
            var left = from / 1440.0 * w;
            var width = (to - from) / 1440.0 * w;
            AddRect(canvas, left, barY, width, barH, bar, 4);
            AddMoonIcon(canvas, left + width / 2, barY + barH / 2, icon);
        }

        // 浅色时段中央的太阳图标（深色段的补集）
        foreach (var (from, to) in Complement(segments))
        {
            if (to - from < 100) continue;
            var center = (from + to) / 2.0 / 1440.0 * w;
            AddSunIcon(canvas, center, barY + barH / 2, icon);
        }

        // 边界时间标签（条上方），靠边时夹取避免被裁切
        AddCenteredText(canvas, DarkLabel, darkMin / 1440.0 * w, 12, 11, text, true, w);
        AddCenteredText(canvas, LightLabel, lightMin / 1440.0 * w, 12, 11, text, true, w);

        // 刻度 0:00 6:00 12:00 18:00 0:00
        for (var h = 0; h <= 24; h += 6)
        {
            var x = Math.Max(0, Math.Min(w - 1, h / 24.0 * w));
            AddRect(canvas, x, tickY - 6, 1, 5, text);
            AddCenteredText(canvas, h == 24 ? "0:00" : $"{h}:00", x, tickY + 1, 10, text, false, w);
        }

        // 日出日落模式：在 6/18 点刻度下方再标太阳图标
        if (SunMarkers)
        {
            AddSunIcon(canvas, 6 / 24.0 * w, tickY + 26, text, 4);
            AddSunIcon(canvas, 18 / 24.0 * w, tickY + 26, text, 4);
        }
    }

    private static List<(int From, int To)> BuildSegments(int darkMin, int lightMin)
    {
        if (darkMin == lightMin) return new List<(int, int)>();
        return darkMin < lightMin
            ? new List<(int, int)> { (darkMin, lightMin) }
            : new List<(int, int)> { (darkMin, 1440), (0, lightMin) };
    }

    private static List<(int From, int To)> Complement(List<(int From, int To)> segments)
    {
        var result = new List<(int, int)>();
        var cursor = 0;
        foreach (var (from, to) in segments)
        {
            if (from > cursor) result.Add((cursor, from));
            cursor = to;
        }
        if (cursor < 1440) result.Add((cursor, 1440));
        return result;
    }

    private static void AddRect(Canvas canvas, double x, double y, double width, double height, Brush brush, double radius = 0)
    {
        var rect = new Rectangle { Width = width, Height = height, Fill = brush };
        if (radius > 0) { rect.RadiusX = radius; rect.RadiusY = radius; }
        Canvas.SetLeft(rect, x);
        Canvas.SetTop(rect, y);
        canvas.Children.Add(rect);
    }

    /// <summary>矢量太阳：圆 + 8 条射线，不依赖字体字形。</summary>
    private static void AddSunIcon(Canvas canvas, double centerX, double centerY, Brush brush, double radius = 6)
    {
        var g = new GeometryGroup();
        g.Children.Add(new EllipseGeometry(new Point(0, 0), radius * 0.6, radius * 0.6));
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4;
            g.Children.Add(new LineGeometry(
                new Point(Math.Cos(angle) * radius * 0.85, Math.Sin(angle) * radius * 0.85),
                new Point(Math.Cos(angle) * radius * 1.25, Math.Sin(angle) * radius * 1.25)));
        }
        var path = new System.Windows.Shapes.Path
        {
            Data = g, Stroke = brush, StrokeThickness = 1.4, Fill = Brushes.Transparent
        };
        Canvas.SetLeft(path, centerX - radius * 1.25);
        Canvas.SetTop(path, centerY - radius * 1.25);
        canvas.Children.Add(path);
    }

    /// <summary>矢量月亮：大圆减去偏移小圆形成月牙，不依赖字体字形。</summary>
    private static void AddMoonIcon(Canvas canvas, double centerX, double centerY, Brush brush, double radius = 7)
    {
        var outer = new EllipseGeometry(new Point(0, 0), radius, radius);
        var inner = new EllipseGeometry(new Point(radius * 0.5, -radius * 0.28), radius * 0.9, radius * 0.9);
        var geom = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
        var path = new System.Windows.Shapes.Path { Data = geom, Fill = brush };
        Canvas.SetLeft(path, centerX - radius);
        Canvas.SetTop(path, centerY - radius);
        canvas.Children.Add(path);
    }

    private static void AddCenteredText(Canvas canvas, string content, double centerX, double top,
        double fontSize, Brush brush, bool bold, double totalWidth)
    {
        var ft = new FormattedText(content, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal,
                bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            fontSize, brush, 1.0);
        var tb = new TextBlock
        {
            Text = content,
            FontSize = fontSize,
            Foreground = brush,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            FontFamily = new FontFamily("Segoe UI")
        };
        // 夹取到画布范围内，避免最左/最右刻度被裁切
        var left = Math.Max(0, Math.Min(totalWidth - ft.Width, centerX - ft.Width / 2));
        Canvas.SetLeft(tb, left);
        Canvas.SetTop(tb, top);
        canvas.Children.Add(tb);
    }
}
