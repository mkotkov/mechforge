using MechForge.Core.Contracts;
using MechForge.Core.Domain;

namespace MechForge.Core.Analysis;

public sealed class ShaftCalculator(ShaftPart shaft) : ICalculatable<ShaftAnalysisResult>
{
    private readonly ShaftPart _shaft = shaft ?? throw new ArgumentNullException(nameof(shaft));

    public static double RequiredDiameterMm(double torqueNm, double allowableShearStressMpa)
    {
        if (torqueNm < 0) throw new ArgumentOutOfRangeException(nameof(torqueNm));
        if (allowableShearStressMpa <= 0) throw new ArgumentOutOfRangeException(nameof(allowableShearStressMpa));
        return Math.Cbrt(16.0 * torqueNm * 1000.0 / (Math.PI * allowableShearStressMpa));
    }

    internal static double CalculateMinimumTorsionalDiameterMm(double torqueNm, double allowableShearStressMpa)
    {
        if (torqueNm <= 0 || allowableShearStressMpa <= 0)
        {
            return 0;
        }

        return Math.Cbrt(16.0 * torqueNm * 1000.0 / (Math.PI * allowableShearStressMpa));
    }

    public ShaftAnalysisResult Calculate()
    {
        double tauAllow = _shaft.Material.AllowableShearStressMpa;
        double dRequired = RequiredDiameterMm(_shaft.TorqueNm, tauAllow);
        double tNmm = _shaft.TorqueNm * 1000.0;
        double mbNmm = _shaft.BendingMomentNm * 1000.0;

        var rows = _shaft.Steps.Select(s =>
        {
            double d = Math.Max(0.001, s.DiameterMm);
            double tau = _shaft.TorqueNm == 0 ? 0 : (16.0 * tNmm) / (Math.PI * Math.Pow(d, 3));
            // Combined bending + torsion equivalent stress (Von Mises)
            double equivMoment = Math.Sqrt(mbNmm * mbNmm + 0.75 * tNmm * tNmm);
            double sigmaEq = equivMoment == 0 ? 0 : (32.0 * equivMoment) / (Math.PI * Math.Pow(d, 3));
            double sf = tau == 0 ? double.PositiveInfinity : tauAllow / tau;

            return new SegmentResult(
                s.Id,
                s.Name,
                s.DiameterMm,
                Math.Round(tau, 2),
                Math.Round(sigmaEq, 2),
                double.IsPositiveInfinity(sf) ? sf : Math.Round(sf, 2),
                Math.Round(dRequired, 2),
                s.DiameterMm + 1e-9 >= dRequired);
        }).ToArray();

        double massKg = _shaft.EstimateAnalyticalMassKg();

        return new ShaftAnalysisResult(
            _shaft.TorqueNm,
            _shaft.BendingMomentNm,
            tauAllow,
            Math.Round(dRequired, 2),
            _shaft.TotalLengthMm,
            massKg,
            rows,
            DateTimeOffset.UtcNow);
    }
}
