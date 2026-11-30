namespace NetworkTester.Domain.Statistics;

/// <summary>Ordinary least squares through (T, X) points; one point (or no spread in T) gives a flat line through it.</summary>
internal static class LinearFit
{
    public static (double Slope, double Intercept) LeastSquares(IReadOnlyList<(double T, double X)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            throw new ArgumentException("At least one point is needed.", nameof(points));
        }

        if (points.Count == 1)
        {
            return (0, points[0].X);
        }

        double meanT = 0, meanX = 0;
        foreach (var (pt, px) in points)
        {
            meanT += pt;
            meanX += px;
        }

        meanT /= points.Count;
        meanX /= points.Count;
        double sxx = 0, sxy = 0;
        foreach (var (pt, px) in points)
        {
            sxx += (pt - meanT) * (pt - meanT);
            sxy += (pt - meanT) * (px - meanX);
        }

        var slope = sxx == 0 ? 0 : sxy / sxx;
        return (slope, meanX - (slope * meanT));
    }
}
