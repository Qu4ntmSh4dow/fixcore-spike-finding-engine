namespace FixCore.Behavioral;

/// Robust per-sensor baseline: median and median absolute deviation.
/// Robust means a short burst of outliers does not dominate the baseline,
/// the way mean + standard deviation would. This matches how
/// NetworkFindingEngine already describes its own baseline discipline:
/// require a meaningful window before judging anything an anomaly.
public static class RobustBaseline
{
    /// Returns (median, mad, sampleCount). If sampleCount is below the
    /// detection minimum the caller must treat the baseline as unlearned.
    public static (double Median, double Mad, int Count) Compute(ReadOnlySpan<double> values)
    {
        if (values.IsEmpty) return (0, 0, 0);

        Span<double> buffer = values.Length <= 2048
            ? stackalloc double[values.Length]
            : new double[values.Length];
        values.CopyTo(buffer);
        buffer.Sort();

        var median = Percentile(buffer, 0.5);

        // median absolute deviation from the median
        Span<double> deviations = buffer.Length <= 2048
            ? stackalloc double[buffer.Length]
            : new double[buffer.Length];
        for (var i = 0; i < buffer.Length; i++)
            deviations[i] = Math.Abs(buffer[i] - median);
        deviations.Sort();
        var mad = Percentile(deviations, 0.5);

        return (median, mad, buffer.Length);
    }

    /// Robust Z-score using MAD. Scale factor 1.4826 makes it comparable
    /// with the classical Z for a normal distribution.
    /// Returns 0 when the baseline is degenerate (flat line), rather than
    /// infinity, so a motionless sensor never trips a finding on its own.
    public static double RobustZ(double value, double median, double mad)
    {
        if (mad <= double.Epsilon) return 0.0;
        return (value - median) / (1.4826 * mad);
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
