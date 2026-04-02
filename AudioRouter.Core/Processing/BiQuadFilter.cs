namespace AudioRouter.Core.Processing;

public readonly record struct BiQuadCoefficients(double B0, double B1, double B2, double A1, double A2)
{
    public static BiQuadCoefficients Identity => new(1, 0, 0, 0, 0);
}

public sealed class BiQuadFilter
{
    private BiQuadCoefficients _coefficients;
    private double _x1;
    private double _x2;
    private double _y1;
    private double _y2;

    public BiQuadFilter()
        : this(BiQuadCoefficients.Identity)
    {
    }

    public BiQuadFilter(BiQuadCoefficients coefficients)
    {
        _coefficients = coefficients;
    }

    public BiQuadCoefficients Coefficients => _coefficients;

    public void UpdateCoefficients(BiQuadCoefficients coefficients)
    {
        _coefficients = coefficients;
    }

    public void Reset()
    {
        _x1 = 0;
        _x2 = 0;
        _y1 = 0;
        _y2 = 0;
    }

    public float Transform(float sample)
    {
        var output =
            (_coefficients.B0 * sample) +
            (_coefficients.B1 * _x1) +
            (_coefficients.B2 * _x2) -
            (_coefficients.A1 * _y1) -
            (_coefficients.A2 * _y2);

        _x2 = _x1;
        _x1 = sample;
        _y2 = _y1;
        _y1 = output;

        return (float)output;
    }
}
