namespace FixCore.Behavioral;

/// Robust per-sensor baseline: median and median absolute deviation.
/// Robust means a short burst of outliers does not dominate the baseline,
/// the way mean + standard deviation would. Same discipline as
/// FixCore.Core.NetworkFindingEngine: require a meaningful window before
/// judging anything an anomaly.
public static class RobustBaseline
{
    public static (double Median, double Mad, int Count) Compute(ReadOnlySpan<double> values)
    {
        if (values.IsEmpty) return (0, 0, 0);

        Span<double> buffer = values.Length <= 2048
            ? stackalloc double[values.Length]
            : new double[values.Length];
        values.CopyTo(buffer);
        buffer.Sort();

        var median = Percentile(buffer, 0.5);

        Span<double> deviations = buffer.Length <= 2048
            ? stackalloc double[buffer.Length]
            : new double[buffer.Length];
        for (var i = 0; i < buffer.Length; i++)
            deviations[i] = Math.Abs(buffer[i] - median);
        deviations.Sort();
        var mad = Percentile(deviations, 0.5);

        return (median, mad, buffer.Length);
    }

    public static double RobustZ(double value, double median, double mad)
    {
        if (mad <= double.Epsilon) return 0.0;
        return (value - median) / (1.4826 * mad);
    }

    /// Peak normalised autocorrelation of `values` over a small set of lags,
    /// used to detect a rhythmic pattern (periodic bursts) within the
    /// detection window. Returns a value in [0, 1]; 0 means no rhythm, 1 means
    /// perfectly periodic at one of the probed lags.
    ///
    /// The lag set covers 2..N/3 which, at 1 Hz sampling over 30 minutes, lets
    /// us notice beacons from ~2 s up to ~10 min. Short series are safe: fewer
    /// than six samples returns 0.
    public static double AutocorrelationPeak(ReadOnlySpan<double> values)
    {
        if (values.Length < 6) return 0.0;

        double mean = 0;
        for (var i = 0; i < values.Length; i++) mean += values[i];
        mean /= values.Length;

        double variance = 0;
        for (var i = 0; i < values.Length; i++)
        {
            var c = values[i] - mean;
            variance += c * c;
        }
        if (variance <= double.Epsilon) return 0.0;

        var maxLag = Math.Min(values.Length / 3, 64);
        double peak = 0;
        for (var lag = 2; lag <= maxLag; lag++)
        {
            double cov = 0;
            for (var i = 0; i + lag < values.Length; i++)
                cov += (values[i] - mean) * (values[i + lag] - mean);
            var corr = cov / variance;
            if (corr > peak) peak = corr;
        }
        return Math.Clamp(peak, 0, 1);
    }

    private static double Percentile(ReadOnlySpan<double> sorted, double p)
    {
        if (sorted.Length == 1) return sorted[0];
        var rank = p * (sorted.Length - 1);
        var lo = (int)Math.Floor(rank);
        var hi = (int)Math.Ceiling(rank);
        if (lo == hi) return sorted[lo];
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }
}
