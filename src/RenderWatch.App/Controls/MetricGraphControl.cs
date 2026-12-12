using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using RenderWatch.App.ViewModels;

namespace RenderWatch.App.Controls;

public class MetricGraphControl : FrameworkElement
{
    public static readonly DependencyProperty CardBackgroundProperty = DependencyProperty.Register(
        nameof(CardBackground), typeof(Brush), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? CardBackground
    {
        get => (Brush?)GetValue(CardBackgroundProperty);
        set => SetValue(CardBackgroundProperty, value);
    }

    public static readonly DependencyProperty PointsSourceProperty =
        DependencyProperty.Register(
            nameof(PointsSource),
            typeof(IEnumerable<double>),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnPointsSourceChanged));

    public static readonly DependencyProperty ShowMetricDetailsProperty = DependencyProperty.Register(
        nameof(ShowMetricDetails), typeof(bool), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HeaderIconProperty = DependencyProperty.Register(
        nameof(HeaderIcon), typeof(ImageSource), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TemperatureTextProperty = DependencyProperty.Register(
        nameof(TemperatureText), typeof(string), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool ShowMetricDetails
    {
        get => (bool)GetValue(ShowMetricDetailsProperty);
        set => SetValue(ShowMetricDetailsProperty, value);
    }

    public ImageSource? HeaderIcon
    {
        get => (ImageSource?)GetValue(HeaderIconProperty);
        set => SetValue(HeaderIconProperty, value);
    }

    public string? TemperatureText
    {
        get => (string?)GetValue(TemperatureTextProperty);
        set => SetValue(TemperatureTextProperty, value);
    }

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CurrentValueTextProperty =
        DependencyProperty.Register(
            nameof(CurrentValueText),
            typeof(string),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxValueProperty =
        DependencyProperty.Register(
            nameof(MaxValue),
            typeof(double),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(
            nameof(Unit),
            typeof(string),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata("%", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsFlatProperty = DependencyProperty.Register(
        nameof(IsFlat), typeof(bool), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsTransferRateProperty = DependencyProperty.Register(
        nameof(IsTransferRate), typeof(bool), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMiniatureProperty = DependencyProperty.Register(
        nameof(IsMiniature), typeof(bool), typeof(MetricGraphControl),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool IsMiniature
    {
        get => (bool)GetValue(IsMiniatureProperty);
        set => SetValue(IsMiniatureProperty, value);
    }

    public bool IsTransferRate
    {
        get => (bool)GetValue(IsTransferRateProperty);
        set => SetValue(IsTransferRateProperty, value);
    }

    public bool IsFlat
    {
        get => (bool)GetValue(IsFlatProperty);
        set => SetValue(IsFlatProperty, value);
    }

    public IEnumerable<double>? PointsSource
    {
        get => (IEnumerable<double>?)GetValue(PointsSourceProperty);
        set => SetValue(PointsSourceProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string CurrentValueText
    {
        get => (string)GetValue(CurrentValueTextProperty);
        set => SetValue(CurrentValueTextProperty, value);
    }

    public double MaxValue
    {
        get => (double)GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public static readonly DependencyProperty CapacityProperty =
        DependencyProperty.Register(
            nameof(Capacity),
            typeof(int),
            typeof(MetricGraphControl),
            new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    private static void OnPointsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MetricGraphControl ctrl)
        {
            if (e.OldValue is INotifyCollectionChanged oldCol)
            {
                CollectionChangedEventManager.RemoveHandler(oldCol, ctrl.OnCollectionChanged);
            }
            if (e.NewValue is INotifyCollectionChanged newCol)
            {
                CollectionChangedEventManager.AddHandler(newCol, ctrl.OnCollectionChanged);
            }
            ctrl.InvalidateVisual();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        InvalidateVisual();
    }

    // Grid & Axis Boundary Pens
    private static readonly Brush CardBrush = new SolidColorBrush(Color.FromRgb(22, 22, 22));
    private static readonly Brush PlotBrush = new SolidColorBrush(Color.FromRgb(15, 15, 15));
    private static readonly Pen BlackTracePen = new(Brushes.WhiteSmoke, 1.7);
    private static readonly Brush EndpointHaloBrush = new SolidColorBrush(Color.FromArgb(44, 255, 255, 255));
    private static readonly Typeface BlackValueTypeface = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Pen TopBoundaryPen = new Pen(new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)), 1.0);
    private static readonly Pen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)), 1.0);
    private static readonly Pen BasePen = new Pen(new SolidColorBrush(Color.FromArgb(43, 255, 255, 255)), 1.0);
    private static readonly Pen AxisLinePen = new Pen(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)), 1.0);

    private static readonly Pen LinePen = new Pen(Brushes.WhiteSmoke, 1.15);
    private static readonly Brush FillBrush = new LinearGradientBrush
    {
        StartPoint = new Point(0, 0),
        EndPoint = new Point(0, 1),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(64, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(22, 255, 255, 255), 0.65),
            new GradientStop(Colors.Transparent, 1)
        }
    };

    private static readonly Typeface TitleTypeface = new(new FontFamily("Segoe UI Variable Display, Segoe UI, sans-serif"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface ValueTypeface = new(new FontFamily("Segoe UI Variable Display, Segoe UI, sans-serif"), FontStyles.Normal, FontWeights.Light, FontStretches.Normal);
    private static readonly Typeface AxisTypeface = new(new FontFamily("Segoe UI Variable Text, Segoe UI, sans-serif"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private static readonly Brush TextWhiteBrush = new SolidColorBrush(Colors.White);
    private static readonly Brush TextSecondaryBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D0CEC6"));
    static MetricGraphControl()
    {
        CardBrush.Freeze();
        PlotBrush.Freeze();
        BlackTracePen.Freeze();
        EndpointHaloBrush.Freeze();
        TopBoundaryPen.Freeze();
        GridPen.Freeze();
        BasePen.Freeze();
        AxisLinePen.Freeze();
        LinePen.Freeze();
        FillBrush.Freeze();
        TextWhiteBrush.Freeze();
        TextSecondaryBrush.Freeze();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 60 || h < 60) return;

        bool mini = IsMiniature;
        bool flatChart = IsFlat && !mini;
        bool showDetails = !mini && ShowMetricDetails;
        if (!IsFlat)
            dc.DrawRoundedRectangle(CardBackground ?? CardBrush, null, new Rect(0, 0, w, h), mini ? 4 : 8, mini ? 4 : 8);

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var pointsList = PointsSource as IList<double> ?? PointsSource?.ToList();
        int count = pointsList?.Count ?? 0;
        var continuousHistory = pointsList as ContinuousChartHistory;
        double latest = count > 0 ? pointsList![count - 1] : double.NaN;
        if (!double.IsFinite(latest) && continuousHistory != null)
            latest = continuousHistory.LastSampleBefore(count);
        int cap = Math.Max(2, Capacity);
        int startIndex = Math.Max(0, count - cap);
        double paddingH = mini ? 8 : IsFlat ? 0 : 14;
        double paddingTop = mini ? 5 : IsFlat ? 4 : 12;
        double scaleMax = Math.Max(1.0, MaxValue);
        var (divisor, unit) = !IsTransferRate ? (1.0, Unit) : scaleMax switch
        {
            >= 1073741824 => (1073741824.0, " ГБ/с"),
            >= 1048576 => (1048576.0, " МБ/с"),
            _ => (1024.0, " КБ/с")
        };

        FormattedText FormatText(string value, double size, Brush brush, Typeface typeface) =>
            new(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, brush, dpi);

        string reading = CurrentValueText;
        if (string.IsNullOrWhiteSpace(reading))
            reading = double.IsFinite(latest) ? $"{latest / divisor:F1} {unit.Trim()}" : "—";
        double valueFontSize = mini ? 12 : flatChart ? (IsTransferRate ? 17 : 21) : IsTransferRate ? 16 : 20;
        var valueTypeface = IsFlat ? ValueTypeface : BlackValueTypeface;
        var value = FormatText(reading, valueFontSize, TextWhiteBrush, valueTypeface);
        double valueX = w - paddingH - value.Width;

        double titleX = paddingH;
        if (showDetails && HeaderIcon is { } icon)
        {
            dc.DrawImage(icon, new Rect(paddingH, paddingTop + 2, 19, 19));
            titleX += 30;
        }
        double titleFontSize = showDetails ? (flatChart ? 20 : 18) : flatChart ? 16 : 11;
        var title = FormatText(showDetails || flatChart ? Title : Title.ToUpperInvariant(), titleFontSize,
            showDetails || flatChart ? TextWhiteBrush : TextSecondaryBrush, flatChart ? ValueTypeface : TitleTypeface);
        if ((showDetails || flatChart) && title.Width + 10 > valueX - titleX)
        {
            title.SetFontSize(16);
            title.MaxTextWidth = Math.Max(1, valueX - titleX - 10);
            title.MaxLineCount = 1;
            title.Trimming = TextTrimming.CharacterEllipsis;
        }
        dc.DrawText(title, new Point(titleX, paddingTop));

        string stats = "МОНИТОРИНГ...";
        if (count > 0 && !mini)
        {
            int firstStatSample = showDetails ? startIndex : 0;
            double minimum = double.PositiveInfinity;
            double maximum = double.NegativeInfinity;
            double total = 0;
            int measured = 0;
            for (int i = firstStatSample; i < count; i++)
            {
                double sample = pointsList![i];
                if (!double.IsFinite(sample)) continue;
                minimum = Math.Min(minimum, sample);
                maximum = Math.Max(maximum, sample);
                total += sample;
                measured++;
            }
            if (measured > 0)
            {
                double average = total / measured;
                stats = IsTransferRate
                    ? $"МИН: {minimum / divisor:0.#}   МАКС: {maximum / divisor:0.#}   СРЕДН: {average / divisor:0.#}{unit}"
                    : $"МИН: {minimum:F0}{unit}   МАКС: {maximum:F0}{unit}   СРЕДН: {average:F0}{unit}";
            }
        }

        dc.DrawText(value, new Point(valueX, paddingTop + (showDetails ? 0 : 2)));

        double graphLeft = paddingH + (mini ? 54 : 72);
        double graphRight = w - paddingH - 4;
        double graphWidth = graphRight - graphLeft;
        if (graphWidth <= 20) return;
        var footer = FormatText(stats, w < 310 ? 10.5 : 11.5, TextSecondaryBrush, AxisTypeface);
        footer.MaxTextWidth = Math.Max(1, graphRight - paddingH);
        footer.MaxLineCount = 1;
        footer.Trimming = TextTrimming.CharacterEllipsis;
        var temperature = showDetails && TemperatureText is { Length: > 0 } text
            ? FormatText(text == "Недоступно" ? "— °C" : text, 18, TextWhiteBrush, TitleTypeface)
            : null;
        bool wrapFooter = temperature != null && footer.Width + temperature.Width + 14 > graphWidth;
        double graphTop = paddingTop + (mini ? 19 : showDetails || flatChart ? 32 : 36);
        double footerHeight = mini ? 10 : showDetails ? (wrapFooter ? 55 : 39) : flatChart ? 34 : 14;
        double graphBottom = h - footerHeight;
        double graphHeight = graphBottom - graphTop;
        if (graphWidth <= 20 || graphHeight <= 20) return;

        if (showDetails)
        {
            double footerX = paddingH;
            if (temperature != null)
            {
                dc.DrawText(temperature, new Point(graphLeft, graphBottom + 8));
                if (!wrapFooter) footerX = graphRight - footer.Width;
            }
            dc.DrawText(footer, new Point(footerX, graphBottom + (wrapFooter ? 29 : flatChart ? 10 : 14)));
        }
        else if (flatChart)
        {
            dc.DrawText(footer, new Point(paddingH, graphBottom + 10));
        }
        else if (!mini)
        {
            dc.DrawText(footer, new Point(paddingH, paddingTop + 16));
        }

        if (!IsFlat)
        {
            dc.DrawRectangle(PlotBrush, null, new Rect(graphLeft, graphTop, graphWidth, graphHeight));
            dc.DrawLine(AxisLinePen, new Point(graphRight, graphTop), new Point(graphRight, graphBottom));
        }

        dc.DrawLine(AxisLinePen, new Point(graphLeft, graphTop), new Point(graphLeft, graphBottom));

        for (int i = 1; i <= 3; i++)
        {
            double x = graphLeft + graphWidth * i / 4;
            dc.DrawLine(GridPen, new Point(x, graphTop), new Point(x, graphBottom));
        }

        for (int tick = 0; tick <= 2; tick++)
        {
            double fraction = tick / 2.0;
            double y = graphBottom - fraction * graphHeight;
            dc.DrawLine(AxisLinePen, new Point(graphLeft - 3, y), new Point(graphLeft, y));
            var pen = tick == 0 ? BasePen : tick == 2 ? TopBoundaryPen : GridPen;
            dc.DrawLine(pen, new Point(graphLeft, y), new Point(graphRight, y));
            var tickText = IsTransferRate ? $"{scaleMax * fraction / divisor:0.#}{unit}" : $"{scaleMax * fraction:F0}{unit}";
            var label = new FormattedText(tickText, CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, AxisTypeface, mini ? 8 : 10.5,
                TextSecondaryBrush, dpi);
            dc.DrawText(label, new Point(graphLeft - label.Width - 6, y - label.Height / 2));
        }

        if (count == 0) return;

        double stepX = graphWidth / (cap - 1);


        var lineGeom = new StreamGeometry();
        var fillGeom = new StreamGeometry();

        // Continue the trace across missing readings without counting them in the statistics.
        double lastSample = continuousHistory?.LastSampleBefore(startIndex) ?? double.NaN;
        Point lastPoint = default;
        using (var lineCtx = lineGeom.Open())
        using (var fillCtx = fillGeom.Open())
        {
            bool segmentOpen = false;
            for (int i = startIndex; i < count; i++)
            {
                double sample = pointsList![i];
                if (double.IsFinite(sample))
                {
                    if (continuousHistory != null) lastSample = sample;
                }
                else
                {
                    sample = lastSample;
                }
                if (!double.IsFinite(sample))
                {
                    if (segmentOpen) fillCtx.LineTo(new Point(lastPoint.X, graphBottom), false, false);
                    segmentOpen = false;
                    continue;
                }

                double px = graphRight - ((count - 1 - i) * stepX);
                double py = graphBottom - Math.Clamp(sample / scaleMax, 0.0, 1.0) * graphHeight;
                lastPoint = new Point(px, py);
                if (!segmentOpen)
                {
                    lineCtx.BeginFigure(lastPoint, isFilled: false, isClosed: false);
                    fillCtx.BeginFigure(new Point(px, graphBottom), isFilled: true, isClosed: true);
                }
                else
                {
                    lineCtx.LineTo(lastPoint, isStroked: true, isSmoothJoin: true);
                }
                fillCtx.LineTo(lastPoint, false, segmentOpen);
                segmentOpen = true;
            }
            if (segmentOpen) fillCtx.LineTo(new Point(lastPoint.X, graphBottom), false, false);
        }

        lineGeom.Freeze();
        fillGeom.Freeze();

        // Clip to graph area to avoid drawing outside boundaries
        dc.PushClip(new RectangleGeometry(new Rect(graphLeft - 1, graphTop - 2, graphWidth + 6, graphHeight + 4)));

        dc.DrawGeometry(FillBrush, null, fillGeom);
        dc.DrawGeometry(null, IsFlat ? LinePen : BlackTracePen, lineGeom);
        dc.Pop();

        if (!double.IsFinite(latest)) return;
        if (!IsFlat)
            dc.DrawEllipse(EndpointHaloBrush, null, lastPoint, mini ? 3 : 4.6, mini ? 3 : 4.6);

        dc.DrawEllipse(TextWhiteBrush, null, lastPoint, mini ? 1.4 : 1.8, mini ? 1.4 : 1.8);
    }
}
