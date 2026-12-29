using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Globalization;
using AmberToolbox.Core;

namespace AmberToolbox.App;

// One drawing per metric, with no per-point controls. A gap denotes an unavailable value.
internal sealed class SignalPlot : FrameworkElement
{
    private readonly bool _mini;
    private readonly Brush _line;
    private readonly Pen _grid = new(new SolidColorBrush(Color.FromArgb(36, 224, 234, 232)), 1);
    private Sample[] _samples = [];
    private string _key = "";
    private int _hover = -1;
    private double _maximum;

    public SignalPlot(Brush line, bool mini)
    {
        _mini = mini; _line = line;
        IsHitTestVisible = !mini;
        ClipToBounds = true;
        if (!mini)
        {
            MouseMove += (_, e) =>
            {
                var k = (int)Math.Round((e.GetPosition(this).X - 43) / Math.Max(1, ActualWidth - 53) * (_samples.Length - 1));
                _hover = Math.Clamp(k, 0, Math.Max(0, _samples.Length - 1)); InvalidateVisual();
            };
            MouseLeave += (_, _) => { _hover = -1; InvalidateVisual(); };
            Cursor = Cursors.Cross;
        }
    }
    public void Update(Sample[] samples, string key)
    {
        _samples = samples; _key = key;
        double hi = 0;
        foreach (var point in samples)
            if (point.Values.GetValueOrDefault(key) is double v) hi = Math.Max(hi, v);
        _maximum = hi > 0 ? hi * 1.13 : 1;
        if (Telemetry.Metrics[key].Unit == "%") _maximum = Math.Min(100, Math.Max(10, _maximum));
        var step = _maximum > 1000 ? 500 : _maximum > 100 ? 25 : _maximum > 20 ? 10 : _maximum > 5 ? 2 : _maximum > 1 ? 1 : 0.25;
        _maximum = Math.Ceiling(_maximum / step) * step;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w < 8 || h < 6 || _key.Length == 0) return;
        var left = _mini ? 1 : 43; var right = w - (_mini ? 2 : 10);
        var top = _mini ? 3 : 10; var bottom = h - (_mini ? 2 : 24);
        if (right <= left || bottom <= top) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        FormattedText Text(string value, Brush brush, int size = 11) => new(value, CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Consolas"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double X(int i) => _samples.Length <= 1 ? right : left + (right - left) * i / (_samples.Length - 1);
        double Y(double v) => bottom - (bottom - top) * Math.Clamp(v / _maximum, 0, 1);
        var muted = new SolidColorBrush(Color.FromRgb(172, 184, 184));
        if (!_mini)
        {
            for (int i = 0; i <= 4; i++)
            {
                var y = top + (bottom - top) * i / 4;
                var n = _maximum * (4 - i) / 4;
                string shortValue = n >= 10000 ? $"{n / 1000:0.#}k" : $"{n:0.##}";
                dc.DrawText(Text(shortValue, muted), new Point(1, y - 6));
                dc.DrawLine(_grid, new Point(left, y), new Point(right, y));
            }
            int divisions = Math.Clamp((int)(w / 90), 2, 8);
            for (int j = 0; j <= divisions; j++)
            {
                double f = (double)j / divisions;
                double x = left + (right - left) * f;
                dc.DrawLine(_grid, new Point(x, top), new Point(x, bottom));
                if (_samples.Length < 2 || (j > 0 && j < divisions && _samples.Length < divisions + 1)) continue;
                var i = (int)Math.Round(f * (_samples.Length - 1));
                var tick = Text(_samples[i].At.ToString("HH:mm:ss"), muted);
                dc.DrawText(tick, new Point(Math.Clamp(x - tick.Width / 2, 0, w - tick.Width), bottom + 8));
            }
        }
        var shade = new LinearGradientBrush(((SolidColorBrush)_line).Color, Colors.Transparent, 90) { Opacity = _mini ? .18 : .32 };
        var pen = new Pen(_line, _mini ? 1.4 : 2) { LineJoin = PenLineJoin.Round };
        var points = new List<Point>();
        void Segment()
        {
            if (points.Count > 1)
            {
                var geometry = new StreamGeometry();
                using (var c = geometry.Open())
                {
                    c.BeginFigure(new Point(points[0].X, bottom), true, true);
                    c.PolyLineTo(points, false, false);
                    c.LineTo(new Point(points[^1].X, bottom), false, false);
                }
                dc.DrawGeometry(shade, null, geometry);
                for (int i = 1; i < points.Count; i++) dc.DrawLine(pen, points[i - 1], points[i]);
            }
            else if (points.Count == 1) dc.DrawEllipse(_line, null, points[0], 2, 2);
            points.Clear();
        }
        bool any = false;
        for (int i = 0; i < _samples.Length; i++)
        {
            if (_samples[i].Values.GetValueOrDefault(_key) is double v)
            {
                var p = new Point(X(i), Y(v)); points.Add(p); any = true;
                if (!_mini && i == _samples.Length - 1) dc.DrawEllipse(_line, null, p, 3.5, 3.5);
            }
            else Segment();
        }
        Segment();
        if (_mini) return;
        if (!any)
        {
            var unavailable = new FormattedText(_samples.Length == 0 ? "等待读数" : "当前指标暂无读数", CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 13, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(unavailable, new Point((w - unavailable.Width) / 2, h / 2 - 12));
        }
        if (_hover >= 0 && _hover < _samples.Length)
        {
            var x = X(_hover);
            var v = _samples[_hover].Values.GetValueOrDefault(_key);
            dc.DrawLine(new Pen(Brushes.White, .8), new Point(x, top), new Point(x, bottom));
            if (v != null) dc.DrawEllipse(Brushes.White, null, new Point(x, Y(v.Value)), 4, 4);
            string value = v?.ToString("0.##") ?? "—";
            var text = Text($"{_samples[_hover].At:HH:mm:ss}   {value} {Telemetry.Metrics[_key].Unit}", Brushes.Black, 12);
            var origin = new Point(Math.Clamp(x + 10, 0, Math.Max(0, w - text.Width - 19)), 6);
            dc.DrawRectangle(Brushes.White, null, new Rect(origin, new Size(text.Width + 16, 24)));
            dc.DrawText(text, new Point(origin.X + 8, origin.Y + 5));
        }
    }
}
