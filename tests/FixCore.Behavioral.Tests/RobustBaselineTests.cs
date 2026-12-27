using FixCore.Behavioral;

namespace FixCore.Behavioral.Tests;

public class RobustBaselineTests
{
    [Fact]
    public void Median_and_mad_on_quiet_series_are_stable()
    {
        double[] values = { 10, 10, 11, 10, 9, 10, 10, 11, 10, 10 };
        var (median, mad, count) = RobustBaseline.Compute(values);

        Assert.Equal(10, median, precision: 6);
        Assert.InRange(mad, 0, 1);
        Assert.Equal(values.Length, count);
    }

    [Fact]
    public void Single_outlier_does_not_dominate_median()
    {
        double[] values = { 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 5000 };
        var (median, _, _) = RobustBaseline.Compute(values);
        Assert.Equal(10, median, precision: 6);
    }

    [Fact]
    public void Flat_baseline_returns_zero_z_so_sensor_does_not_self_trigger()
    {
        double[] values = { 7, 7, 7, 7, 7, 7 };
        var (median, mad, _) = RobustBaseline.Compute(values);
        var z = RobustBaseline.RobustZ(7.0001, median, mad);
        Assert.Equal(0.0, z);
    }

    [Fact]
    public void Robust_z_respects_direction()
    {
        double[] values = { 8, 9, 10, 10, 10, 10, 11, 12, 9, 11 };
        var (median, mad, _) = RobustBaseline.Compute(values);
        Assert.True(mad > 0, $"test data should have non-zero MAD, got {mad}");
        var high = RobustBaseline.RobustZ(20, median, mad);
        var low = RobustBaseline.RobustZ(0, median, mad);
        Assert.True(high > 0, $"expected positive z for value above median, got {high}");
        Assert.True(low < 0, $"expected negative z for value below median, got {low}");
    }

    [Fact]
    public void Empty_input_is_safe()
    {
        var (median, mad, count) = RobustBaseline.Compute(ReadOnlySpan<double>.Empty);
        Assert.Equal(0, median);
        Assert.Equal(0, mad);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Autocorrelation_on_white_noise_is_low()
    {
        var rng = new Random(7);
        var samples = new double[300];
        for (var i = 0; i < samples.Length; i++) samples[i] = rng.NextDouble();
        var peak = RobustBaseline.AutocorrelationPeak(samples);
        Assert.InRange(peak, 0, 0.3);
    }

    [Fact]
    public void Autocorrelation_on_periodic_signal_is_high()
    {
        var samples = new double[300];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = Math.Sin(2 * Math.PI * i / 30.0); // period 30 samples
        var peak = RobustBaseline.AutocorrelationPeak(samples);
        Assert.True(peak > 0.8, $"expected strong rhythm, got {peak}");
    }

    [Fact]
    public void Autocorrelation_on_short_series_returns_zero()
    {
        double[] samples = { 1, 2, 3 };
        var peak = RobustBaseline.AutocorrelationPeak(samples);
        Assert.Equal(0.0, peak);
    }
}
