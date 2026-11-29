using MechForge.Cad.Properties;
using System.Text;
using System.Text.Json;
using MechForge.Core.Analysis;
using MechForge.Core.Contracts;
using MechForge.Core.Domain;

namespace MechForge.Cad;

/// <summary>
/// Autonomous CAD service enabling complete design, analytical IMassProperty calculation,
/// PNG preview rendering, and portable manifest generation when SolidWorks is not installed.
/// </summary>
public sealed class FakeCadService : ICadService
{
    public string ServiceName => Resources.ServiceName_FakeCad;

    public bool IsCadAvailable() => false;

    public async Task<CadGenerationResult> BuildShaftAsync(
        ShaftPart shaft,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shaft);
        if (shaft.Steps.Count == 0)
        {
            return new CadGenerationResult(
                false, true, Resources.Version_SimulatedCad, Resources.RebuildStatus_Error,
                Resources.Err_ZeroSteps, [], 0, 0, 0, 0, 0);
        }

        var log = new List<string>();
        shaft.ReindexSteps();

        progress?.Report(Resources.Step1_FakeInit);
        await Task.Delay(60, cancellationToken);
        log.Add(string.Format(Resources.LogFmt_FakeCreatedPart, shaft.Name, shaft.Material.DisplayName));

        progress?.Report(Resources.Step2_FakeRevolve);
        await Task.Delay(60, cancellationToken);

        double totalVolMm3 = 0;
        double weightedX = 0;
        double totalInertiaKgM2 = 0;
        double surfaceAreaMm2 = 0;

        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var step = shaft.Steps[i];
            double startX = shaft.GetStepStartXMm(i);
            double rMm = step.DiameterMm / 2.0;
            double lMm = step.LengthMm;

            double stepVolMm3 = Math.PI * rMm * rMm * lMm;
            foreach (var kw in step.Keyways)
                stepVolMm3 -= kw.WidthMm * kw.ShaftDepthMm * kw.LengthMm;
            stepVolMm3 = Math.Max(0, stepVolMm3);

            double stepMassKg = (stepVolMm3 * 1e-9) * shaft.Material.DensityKgPerM3;
            double rMeters = rMm * 1e-3;
            double stepInertia = 0.5 * stepMassKg * rMeters * rMeters;

            totalVolMm3 += stepVolMm3;
            weightedX += stepVolMm3 * (startX + lMm / 2.0);
            totalInertiaKgM2 += stepInertia;
            surfaceAreaMm2 += Math.PI * step.DiameterMm * lMm;

            log.Add(string.Format(Resources.LogFmt_FakeStepRevolve, i + 1, step.DiameterMm, lMm, startX, step.Purpose));
        }

        progress?.Report(Resources.Step3_FakeFeatures);
        await Task.Delay(60, cancellationToken);

        int featureIdx = 1;
        for (int i = 0; i < shaft.Steps.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var step = shaft.Steps[i];
            double startX = shaft.GetStepStartXMm(i);

            foreach (var feature in step.Features)
            {
                string swName = string.Format(Resources.Fmt_FeaturePrefix, feature.FeatureKind, featureIdx++);
                feature.SwFeatureName = swName;
                log.Add(string.Format(Resources.LogFmt_FeatureOp, swName, feature.DescribeCadOperation(step, startX)));
            }
        }

        progress?.Report(Resources.Step4_FakeMass);
        await Task.Delay(50, cancellationToken);

        double massKg = Math.Round((totalVolMm3 * 1e-9) * shaft.Material.DensityKgPerM3, 3);
        double centerOfMassX = totalVolMm3 > 0 ? Math.Round(weightedX / totalVolMm3, 2) : 0;
        byte[] previewPng = ShaftPngRenderer.RenderThumbnailPng(shaft);

        var manifestPayload = JsonSerializer.Serialize(new
        {
            Format = Resources.PayloadFormat,
            Mode = "Simulated",
            shaft.Name,
            shaft.PartNumber,
            Material = shaft.Material.DisplayName,
            shaft.TorqueNm,
            MassKg = massKg,
            Steps = shaft.Steps
        }, new JsonSerializerOptions { WriteIndented = true });

        byte[] payloadBytes = Encoding.UTF8.GetBytes(manifestPayload);
        string fileName = $"{SanitizeFileName(shaft.Name)}.SLDPRT.json";

        return new CadGenerationResult(
            Success: true,
            IsFakeCad: true,
            CadVersion: "Simulated CAD v1.0 (FakeCadService)",
            RebuildStatus: "OK",
            Message: $"Simulated CAD build complete ({massKg:0.###} kg, {shaft.Steps.Count} steps).",
            OperationLog: log,
            MassKg: massKg,
            VolumeMm3: Math.Round(totalVolMm3, 2),
            SurfaceAreaMm2: Math.Round(surfaceAreaMm2, 2),
            CenterOfMassXMm: centerOfMassX,
            AxialMomentOfInertiaKgM2: Math.Round(totalInertiaKgM2, 6),
            PartFileName: fileName,
            PartFileBinary: payloadBytes,
            PreviewImagePng: previewPng);
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
