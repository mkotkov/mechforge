using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MechForge.Core.Domain;
using WpfRes = MechForge.Wpf.Properties.Resources;

namespace MechForge.Wpf.Controls;

/// <summary>
/// Custom 2D engineering blueprint renderer for stepped shafts with metallic shading,
/// centerlines, keyway slots, chamfers, fillets, dimension chains, and mounted bearing overlays.
/// </summary>
public sealed class ShaftPreview : FrameworkElement
{
    public static readonly DependencyProperty StepsProperty = DependencyProperty.Register(
        nameof(Steps),
        typeof(IEnumerable<ShaftStep>),
        typeof(ShaftPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MatingPartsProperty = DependencyProperty.Register(
        nameof(MatingParts),
        typeof(IEnumerable<StandardPart>),
        typeof(ShaftPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ZoomFactorProperty = DependencyProperty.Register(
        nameof(ZoomFactor),
        typeof(double),
        typeof(ShaftPreview),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RenderTickProperty = DependencyProperty.Register(
        nameof(RenderTick),
        typeof(int),
        typeof(ShaftPreview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable<ShaftStep>? Steps
    {
        get => (IEnumerable<ShaftStep>?)GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public IEnumerable<StandardPart>? MatingParts
    {
        get => (IEnumerable<StandardPart>?)GetValue(MatingPartsProperty);
        set => SetValue(MatingPartsProperty, value);
    }

    public double ZoomFactor
    {
        get => (double)GetValue(ZoomFactorProperty);
        set => SetValue(ZoomFactorProperty, value);
    }

    public int RenderTick
    {
        get => (int)GetValue(RenderTickProperty);
        set => SetValue(RenderTickProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;

        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(248, 250, 252)), null, new Rect(0, 0, w, h));

        // Subtle blueprint grid
        var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(226, 232, 240)), 0.7);
        for (double gx = 0; gx < w; gx += 24)
            dc.DrawLine(gridPen, new Point(gx, 0), new Point(gx, h));
        for (double gy = 0; gy < h; gy += 24)
            dc.DrawLine(gridPen, new Point(0, gy), new Point(w, gy));

        var steps = Steps?.ToList();
        if (steps is null || steps.Count == 0)
        {
            DrawText(dc, WpfRes.Blueprint_EmptyPrompt, 13, 24, h / 2 - 10, Brushes.SlateGray);
            return;
        }

        double totalLength = steps.Sum(s => Math.Max(1.0, s.LengthMm));
        double maxDiameter = steps.Max(s => Math.Max(1.0, s.DiameterMm));

        double zoom = Math.Clamp(ZoomFactor, 0.5, 2.5);
        double padX = 56.0;
        double padY = 58.0;
        double scaleX = Math.Max(0.4, ((w - 2 * padX) / totalLength) * zoom);
        double scaleY = Math.Max(0.4, ((h - 2 * padY) / maxDiameter) * zoom);

        double drawnTotalW = totalLength * scaleX;
        double startX = Math.Max(36.0, (w - drawnTotalW) / 2.0);
        double centerY = h / 2.0;

        var outlinePen = new Pen(new SolidColorBrush(Color.FromRgb(15, 23, 42)), 1.6);
        var dimPen = new Pen(new SolidColorBrush(Color.FromRgb(71, 85, 105)), 1.0);
        var keywayBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
        var bearingPen = new Pen(new SolidColorBrush(Color.FromRgb(37, 99, 235)), 1.3);
        var bearingFill = new SolidColorBrush(Color.FromArgb(40, 37, 99, 235));

        var gradientBrush = new LinearGradientBrush(
            new GradientStopCollection
            {
                new(Color.FromRgb(186, 198, 214), 0.0),
                new(Color.FromRgb(241, 245, 249), 0.35),
                new(Color.FromRgb(203, 213, 225), 0.75),
                new(Color.FromRgb(148, 163, 184), 1.0)
            },
            new Point(0, 0),
            new Point(0, 1));

        var bearings = MatingParts?
            .Where(p => p.ComponentKind == PartKind.Bearing && p.MatingBoreDiameterMm.HasValue)
            .ToList() ?? [];

        double x = startX;
        double maxHalfH = 0;

        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            double sw = Math.Max(8, step.LengthMm * scaleX);
            double sh = Math.Max(10, step.DiameterMm * scaleY);
            maxHalfH = Math.Max(maxHalfH, sh / 2.0);

            var rect = new Rect(x, centerY - sh / 2.0, sw, sh);
            dc.DrawRectangle(gradientBrush, outlinePen, rect);

            // Draw keyways on this step
            foreach (var kw in step.Keyways)
            {
                double kx = x + kw.OffsetFromStepStartMm * scaleX;
                double kwW = Math.Max(6, kw.LengthMm * scaleX);
                double kwH = Math.Max(6, kw.WidthMm * scaleY * 0.7);
                var kwRect = new Rect(kx, centerY - kwH / 2.0, Math.Min(kwW, sw - 2), kwH);
                dc.DrawRoundedRectangle(keywayBrush, outlinePen, kwRect, kwH / 2.0, kwH / 2.0);
            }

            // Draw bearing cross-section overlay if this is a Bearing seat matching a SubAssembly bearing
            if (step.Purpose == StepPurpose.Bearing)
            {
                var matchedBearing = bearings.FirstOrDefault(b => Math.Abs(b.MatingBoreDiameterMm!.Value - step.DiameterMm) <= 1e-3);
                if (matchedBearing is not null)
                {
                    double bw = matchedBearing.MatingWidthMm.HasValue
                        ? Math.Min(sw, matchedBearing.MatingWidthMm.Value * scaleX)
                        : Math.Min(sw, 22 * scaleX);
                    double ringH = sh * 0.38;

                    var topRing = new Rect(x, centerY - sh / 2.0 - ringH, bw, ringH);
                    var botRing = new Rect(x, centerY + sh / 2.0, bw, ringH);
                    dc.DrawRectangle(bearingFill, bearingPen, topRing);
                    dc.DrawRectangle(bearingFill, bearingPen, botRing);
                    // Cross-hatch X inside bearing rings
                    dc.DrawLine(bearingPen, topRing.TopLeft, topRing.BottomRight);
                    dc.DrawLine(bearingPen, topRing.BottomLeft, topRing.TopRight);
                    dc.DrawLine(bearingPen, botRing.TopLeft, botRing.BottomRight);
                    dc.DrawLine(bearingPen, botRing.BottomLeft, botRing.TopRight);

                    DrawText(dc, matchedBearing.PartNumber, 10, x, topRing.Top - 15, Brushes.RoyalBlue, bold: true);
                }
            }

            // Step header label & diameter badge
            DrawText(dc, string.Format(WpfRes.Fmt_BlueprintStepLabel, i + 1, step.DiameterMm), 10.5, x + 3, centerY - sh / 2.0 - 16, Brushes.DarkSlateGray, bold: true);

            // Bottom step length dimension line
            double dimY = centerY + Math.Max(sh / 2.0 + 16, 48);
            dc.DrawLine(dimPen, new Point(x, centerY + sh / 2.0 + 2), new Point(x, dimY + 4));
            dc.DrawLine(dimPen, new Point(x + sw, centerY + sh / 2.0 + 2), new Point(x + sw, dimY + 4));
            dc.DrawLine(dimPen, new Point(x, dimY), new Point(x + sw, dimY));
            DrawText(dc, string.Format(WpfRes.Fmt_BlueprintStepLength, step.LengthMm), 10, x + sw / 2.0 - 10, dimY + 2, Brushes.DimGray);

            x += sw;
        }

        // Overall total length dimension bar at bottom
        double totalDimY = centerY + maxHalfH + 38;
        if (totalDimY < h - 18)
        {
            dc.DrawLine(dimPen, new Point(startX, totalDimY), new Point(x, totalDimY));
            DrawText(dc, string.Format(WpfRes.Fmt_BlueprintTotalLength, totalLength), 11, startX + (x - startX) / 2.0 - 42, totalDimY + 3, Brushes.Black, bold: true);
        }

        // Red dash-dot axis centerline
        var axisPen = new Pen(new SolidColorBrush(Color.FromRgb(220, 38, 38)), 1.0)
        {
            DashStyle = new DashStyle([10, 4, 2, 4], 0)
        };
        dc.DrawLine(axisPen, new Point(startX - 18, centerY), new Point(x + 18, centerY));
    }

    private static void DrawText(DrawingContext dc, string text, double size, double x, double y, Brush brush, bool bold = false)
    {
        var typeface = new Typeface(new FontFamily(WpfRes.Font_BlueprintFamily), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            size,
            brush,
            VisualTreeHelper.GetDpi(new DrawingVisual()).PixelsPerDip);
        dc.DrawText(ft, new Point(x, y));
    }
}
