using AudioRouter.Core.Models;

namespace AudioRouter.Core.Processing;

public static class FilterDesign
{
    public static BiQuadCoefficients Create(
        FilterType filterType,
        double sampleRate,
        double frequency,
        double q,
        double gainDb)
    {
        var clampedFrequency = Math.Clamp(frequency, 10, (sampleRate * 0.5) - 10);
        var clampedQ = Math.Max(0.001, q);
        var a = Math.Pow(10.0, gainDb / 40.0);
        var omega = 2.0 * Math.PI * clampedFrequency / sampleRate;
        var sinOmega = Math.Sin(omega);
        var cosOmega = Math.Cos(omega);
        var alpha = sinOmega / (2.0 * clampedQ);
        var sqrtA = Math.Sqrt(a);

        double b0;
        double b1;
        double b2;
        double a0;
        double a1;
        double a2;

        switch (filterType)
        {
            case FilterType.LowPass:
                b0 = (1.0 - cosOmega) * 0.5;
                b1 = 1.0 - cosOmega;
                b2 = (1.0 - cosOmega) * 0.5;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cosOmega;
                a2 = 1.0 - alpha;
                break;

            case FilterType.HighPass:
                b0 = (1.0 + cosOmega) * 0.5;
                b1 = -(1.0 + cosOmega);
                b2 = (1.0 + cosOmega) * 0.5;
                a0 = 1.0 + alpha;
                a1 = -2.0 * cosOmega;
                a2 = 1.0 - alpha;
                break;

            case FilterType.LowShelf:
                b0 = a * ((a + 1.0) - ((a - 1.0) * cosOmega) + (2.0 * sqrtA * alpha));
                b1 = 2.0 * a * ((a - 1.0) - ((a + 1.0) * cosOmega));
                b2 = a * ((a + 1.0) - ((a - 1.0) * cosOmega) - (2.0 * sqrtA * alpha));
                a0 = (a + 1.0) + ((a - 1.0) * cosOmega) + (2.0 * sqrtA * alpha);
                a1 = -2.0 * ((a - 1.0) + ((a + 1.0) * cosOmega));
                a2 = (a + 1.0) + ((a - 1.0) * cosOmega) - (2.0 * sqrtA * alpha);
                break;

            case FilterType.HighShelf:
                b0 = a * ((a + 1.0) + ((a - 1.0) * cosOmega) + (2.0 * sqrtA * alpha));
                b1 = -2.0 * a * ((a - 1.0) + ((a + 1.0) * cosOmega));
                b2 = a * ((a + 1.0) + ((a - 1.0) * cosOmega) - (2.0 * sqrtA * alpha));
                a0 = (a + 1.0) - ((a - 1.0) * cosOmega) + (2.0 * sqrtA * alpha);
                a1 = 2.0 * ((a - 1.0) - ((a + 1.0) * cosOmega));
                a2 = (a + 1.0) - ((a - 1.0) * cosOmega) - (2.0 * sqrtA * alpha);
                break;

            default:
                b0 = 1.0 + (alpha * a);
                b1 = -2.0 * cosOmega;
                b2 = 1.0 - (alpha * a);
                a0 = 1.0 + (alpha / a);
                a1 = -2.0 * cosOmega;
                a2 = 1.0 - (alpha / a);
                break;
        }

        return Normalize(b0, b1, b2, a0, a1, a2);
    }

    private static BiQuadCoefficients Normalize(
        double b0,
        double b1,
        double b2,
        double a0,
        double a1,
        double a2) =>
        new(
            b0 / a0,
            b1 / a0,
            b2 / a0,
            a1 / a0,
            a2 / a0);
}
