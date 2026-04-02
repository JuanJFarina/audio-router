using AudioRouter.Core.Engine;
using AudioRouter.Core.Models;

namespace AudioRouter.Core.Processing;

public sealed class ParametricEQ
{
    private readonly int _channelCount;
    private readonly double _sampleRate;
    private readonly List<BandState> _bands = [];

    public ParametricEQ(int channelCount, IEnumerable<EqBandConfiguration>? bands = null, double sampleRate = AudioFormat.SampleRate)
    {
        if (channelCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channelCount));
        }

        _channelCount = channelCount;
        _sampleRate = sampleRate;
        UpdateBands(bands ?? []);
    }

    public void UpdateBands(IEnumerable<EqBandConfiguration> bands)
    {
        _bands.Clear();

        foreach (var band in bands)
        {
            var coefficients = band.IsEnabled
                ? FilterDesign.Create(band.Type, _sampleRate, band.Frequency, band.Q, band.GainDb)
                : BiQuadCoefficients.Identity;

            var filters = new BiQuadFilter[_channelCount];
            for (var channel = 0; channel < _channelCount; channel++)
            {
                filters[channel] = new BiQuadFilter(coefficients);
            }

            _bands.Add(new BandState(band, filters));
        }
    }

    public void Reset()
    {
        foreach (var band in _bands)
        {
            foreach (var filter in band.Filters)
            {
                filter.Reset();
            }
        }
    }

    public void ProcessFrame(Span<float> frame)
    {
        for (var channel = 0; channel < _channelCount; channel++)
        {
            var sample = frame[channel];
            foreach (var band in _bands)
            {
                sample = band.Filters[channel].Transform(sample);
            }

            frame[channel] = sample;
        }
    }

    private sealed record BandState(EqBandConfiguration Configuration, BiQuadFilter[] Filters);
}
