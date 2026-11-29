using MechForge.Core.Domain;
using MechForge.Core.Properties;

namespace MechForge.Core.Analysis;

public sealed record ShaftCalculationSnapshot(
    Guid ShaftId,
    string ShaftName,
    double TorqueNm,
    double BendingMomentNm,
    double DensityKgPerM3,
    double AllowableShearStressMpa,
    IReadOnlyList<ShaftStep> Steps);

public sealed record ShaftAnalysisBatchResult(
    string Mode,
    TimeSpan Duration,
    IReadOnlyList<SegmentResult> Results);

/// <summary>
/// Executes synchronous and parallel shaft stress and safety factor calculations
/// with progress reporting and cancellation support.
/// </summary>
public sealed class AnalysisRunner
{
    public async Task<ShaftAnalysisBatchResult> RunSequentialAsync(
        IReadOnlyList<ShaftCalculationSnapshot> snapshots,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        var allResults = new List<SegmentResult>();

        for (int i = 0; i < snapshots.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(25, cancellationToken);

            var snap = snapshots[i];
            var part = BuildTransientShaft(snap);
            var calc = new ShaftCalculator(part).Calculate();
            allResults.AddRange(calc.Steps);

            progress?.Report(((i + 1.0) / Math.Max(1, snapshots.Count)) * 50.0);
        }

        return new ShaftAnalysisBatchResult(
            Resources.AnalysisModeSequential,
            DateTime.UtcNow - started,
            allResults);
    }

    public async Task<ShaftAnalysisBatchResult> RunParallelAsync(
        IReadOnlyList<ShaftCalculationSnapshot> snapshots,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var started = DateTime.UtcNow;
        int completed = 0;

        var tasks = snapshots.Select(async snap =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(25, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var part = BuildTransientShaft(snap);
            var calc = new ShaftCalculator(part).Calculate();

            int done = Interlocked.Increment(ref completed);
            progress?.Report(50.0 + (done / (double)Math.Max(1, snapshots.Count)) * 50.0);

            return calc.Steps;
        });

        var batch = await Task.WhenAll(tasks);
        var flattened = batch.SelectMany(x => x).ToList();

        return new ShaftAnalysisBatchResult(
            Resources.AnalysisModeParallel,
            DateTime.UtcNow - started,
            flattened);
    }

    private static ShaftPart BuildTransientShaft(ShaftCalculationSnapshot snap)
    {
        var mat = new MaterialSpec(
            snap.ShaftName,
            snap.ShaftName,
            snap.AllowableShearStressMpa,
            snap.AllowableShearStressMpa * 1.8,
            snap.DensityKgPerM3);

        var shaft = new ShaftPart
        {
            Id = snap.ShaftId,
            Name = snap.ShaftName,
            TorqueNm = snap.TorqueNm,
            BendingMomentNm = snap.BendingMomentNm,
            Material = mat,
            Steps = snap.Steps.Select(s => new ShaftStep
            {
                Id = s.Id,
                OrderIndex = s.OrderIndex,
                Name = s.Name,
                DiameterMm = s.DiameterMm,
                LengthMm = s.LengthMm,
                Purpose = s.Purpose
            }).ToList()
        };

        shaft.ReindexSteps();
        return shaft;
    }
}
