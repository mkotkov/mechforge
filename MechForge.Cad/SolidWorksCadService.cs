using MechForge.Cad.Properties;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MechForge.Core.Analysis;
using MechForge.Core.Contracts;
using MechForge.Core.Domain;

namespace MechForge.Cad;

/// <summary>
/// Real SolidWorks COM API adapter using late-binding (no version-locked Interop DLL required).
/// Builds a stepped shaft .SLDPRT, sets material density, extracts IMassProperty, and saves .SLDPRT + .PNG.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SolidWorksCadService : ICadService
{
    public string ServiceName => Resources.ServiceName_SwCom;

    public bool IsCadAvailable()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        return Type.GetTypeFromProgID(Resources.ProgId_SwApp) is not null;
    }

    public async Task<CadGenerationResult> BuildShaftAsync(
        ShaftPart shaft,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shaft);
        if (!OperatingSystem.IsWindows() || !IsCadAvailable())
        {
            return new CadGenerationResult(
                false, false, Resources.Status_Unavailable, "Error",
                string.Format(Resources.ErrFmt_SwProgIdNotRegistered, Resources.ProgId_SwApp),
                [], 0, 0, 0, 0, 0);
        }

        if (shaft.Steps.Count == 0)
        {
            return new CadGenerationResult(
                false, false, Resources.ServiceName_SwComShort, "Error",
                "Cannot generate CAD model for a shaft with zero steps.",
                [], 0, 0, 0, 0, 0);
        }

        return await Task.Run(() => BuildOnComThread(shaft, progress, cancellationToken), cancellationToken);
    }

    private static CadGenerationResult BuildOnComThread(
        ShaftPart shaft,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var log = new List<string>();
        object? swApp = null;
        string currentStage = Resources.Stage_ConnectSw;

        try
        {
            progress?.Report(Resources.Step1_SwConnect);
            var swType = Type.GetTypeFromProgID(Resources.ProgId_SwApp)!;
            swApp = TryGetRunningSolidWorks("SldWorks.Application")
                ?? Activator.CreateInstance(swType)
                ?? throw new InvalidOperationException(Resources.Err_SwInstantiateFailed);

            SetProperty(swApp, Resources.Prop_Visible, true);
            string revision = Invoke(swApp, Resources.Method_RevisionNumber)?.ToString() ?? Resources.Product_SolidWorks;
            log.Add(string.Format(Resources.LogFmt_SwConnected, revision));

            cancellationToken.ThrowIfCancellationRequested();
            currentStage = Resources.Stage_CreatePart;
            progress?.Report(Resources.Step2_SwCreatePart);

            object? modelDoc = Invoke(swApp, Resources.Method_NewPart)
                ?? throw new InvalidOperationException(Resources.Err_SwNewPartNull);

            // Set document units to MMGS (75 = swUnitSystem, 1 = swUnitSystem_MMGS) and material density (31 = swMaterialPropertyDensity)
            TryInvoke(() => Invoke(modelDoc, Resources.Method_SetUserPrefInt, 75, 0, 1));
            TryInvoke(() => Invoke(modelDoc, Resources.Method_SetUserPrefDouble, 31, shaft.Material.DensityKgPerM3));

            object sketchMgr = GetProperty(modelDoc, Resources.Prop_SketchManager)
                ?? throw new InvalidOperationException("ModelDoc2.SketchManager returned null.");
            object featureMgr = GetProperty(modelDoc, Resources.Method_FeatureManager)
                ?? throw new InvalidOperationException("ModelDoc2.FeatureManager returned null.");
            object ext = GetProperty(modelDoc, Resources.Prop_Extension)
                ?? throw new InvalidOperationException("ModelDoc2.Extension returned null.");

            // Select the first reference plane (Front Plane) regardless of SolidWorks UI language
            currentStage = "Selecting Front reference plane";
            if (!SelectFirstReferencePlane(modelDoc))
            {
                Invoke(ext, "SelectByID2", "Front Plane", "PLANE", 0.0, 0.0, 0.0, false, 0, null, 0);
            }

            currentStage = "Inserting 2D revolve sketch";
            Invoke(sketchMgr, "InsertSketch", true);
            TryInvoke(() => SetProperty(sketchMgr, "AddToDB", true));

            // Draw centerline along X axis (meters in SolidWorks API)
            double totalLengthM = shaft.TotalLengthMm / 1000.0;
            Invoke(sketchMgr, "CreateCenterLine", 0.0, 0.0, 0.0, totalLengthM, 0.0, 0.0);

            // Draw closed stepped upper profile
            currentStage = "Sketching stepped shaft profile";
            shaft.ReindexSteps();
            double curXM = 0.0;
            double prevRM = 0.0;
            for (int i = 0; i < shaft.Steps.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var step = shaft.Steps[i];
                double rM = (step.DiameterMm / 2.0) / 1000.0;
                double lM = step.LengthMm / 1000.0;

                // Vertical riser from previous radius
                Invoke(sketchMgr, "CreateLine", curXM, prevRM, 0.0, curXM, rM, 0.0);
                // Horizontal step segment
                Invoke(sketchMgr, "CreateLine", curXM, rM, 0.0, curXM + lM, rM, 0.0);

                curXM += lM;
                prevRM = rM;
                log.Add($"Sketched Step #{i + 1}: Ø{step.DiameterMm:0.#}×{step.LengthMm:0.#} mm");
            }

            // Close right end back to centerline and bottom edge along axis
            Invoke(sketchMgr, "CreateLine", curXM, prevRM, 0.0, curXM, 0.0, 0.0);
            Invoke(sketchMgr, "CreateLine", curXM, 0.0, 0.0, 0.0, 0.0, 0.0);
            TryInvoke(() => SetProperty(sketchMgr, "AddToDB", false));

            // Execute 360-degree boss revolve (all 20 parameters of IFeatureManager::FeatureRevolve2)
            currentStage = Resources.Stage_Revolve360;
            Invoke(featureMgr, Resources.Method_FeatureRevolve2,
                true,           // 1: SingleDir
                true,           // 2: IsSolid
                false,          // 3: IsThin
                false,          // 4: IsCut
                false,          // 5: ReverseDir
                false,          // 6: BothDirectionUpToSameEntity
                0,              // 7: Dir1Type (swEndCondBlind)
                0,              // 8: Dir2Type (swEndCondBlind)
                2.0 * Math.PI,  // 9: Dir1Angle (360 deg)
                0.0,            // 10: Dir2Angle
                false,          // 11: OffsetReverse1
                false,          // 12: OffsetReverse2
                0.0,            // 13: OffsetDistance1
                0.0,            // 14: OffsetDistance2
                0,              // 15: ThinType (swThinWallOneDirection)
                0.0,            // 16: ThinThickness1
                0.0,            // 17: ThinThickness2
                true,           // 18: Merge
                false,          // 19: UseFeatScope
                true);          // 20: UseAutoSelect
            log.Add(Resources.Log_RevolveExecuted);

            currentStage = "Rebuilding model and reading IMassProperty";
            progress?.Report("3/4: Rebuilding model & reading IMassProperty...");
            Invoke(modelDoc, "ForceRebuild3", false);
            TryInvoke(() => Invoke(modelDoc, "ViewZoomtofit2"));

            object massProp = Invoke(ext, "CreateMassProperty")
                ?? throw new InvalidOperationException("CreateMassProperty() returned null.");
            // Force MKS units (kg, m^3, m^2, m, kg*m^2) regardless of IPS/MMGS template defaults
            TryInvoke(() => SetProperty(massProp, "UseSystemUnits", false));

            double massKg = Convert.ToDouble(GetProperty(massProp, "Mass"));
            double volM3 = Convert.ToDouble(GetProperty(massProp, "Volume"));
            double areaM2 = Convert.ToDouble(GetProperty(massProp, "SurfaceArea"));
            double[] com = (double[])GetProperty(massProp, "CenterOfMass")!;
            double[] inertia = (double[])Invoke(massProp, "GetMomentOfInertia", 0)!;

            currentStage = "Saving .SLDPRT and PNG preview";
            progress?.Report("4/4: Saving .SLDPRT and PNG preview...");
            string tempDir = Path.Combine(Path.GetTempPath(), "MechForge_SW");
            Directory.CreateDirectory(tempDir);
            string safeName = SanitizeFileName(shaft.Name);
            string uniqueStamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            string partPath = Path.Combine(tempDir, $"{safeName}_{uniqueStamp}.SLDPRT");
            string pngPath = Path.Combine(tempDir, $"{safeName}_{uniqueStamp}.PNG");

            // IModelDoc2.SaveAs3(Name, Version=0 [Current], Options=1 [Silent])
            Invoke(modelDoc, "SaveAs3", partPath, 0, 1);
            TryInvoke(() => Invoke(modelDoc, "SaveAs3", pngPath, 0, 1));

            // Close the saved SolidWorks document so the file lock on .SLDPRT is released before reading bytes
            string docTitle = Invoke(modelDoc, "GetTitle")?.ToString() ?? Path.GetFileName(partPath);
            TryInvoke(() => Invoke(swApp, "CloseDoc", docTitle));

            byte[]? sldprtBytes = ReadFileWithRetry(partPath);
            byte[] pngBytes = ReadFileWithRetry(pngPath) ?? ShaftPngRenderer.RenderThumbnailPng(shaft);
            log.Add($"Saved CAD model '{safeName}.SLDPRT' ({sldprtBytes?.Length ?? 0} bytes).");

            return new CadGenerationResult(
                Success: true,
                IsFakeCad: false,
                CadVersion: $"SolidWorks {revision}",
                RebuildStatus: "OK",
                Message: $"SolidWorks model built successfully ({massKg:0.###} kg).",
                OperationLog: log,
                MassKg: Math.Round(massKg, 3),
                VolumeMm3: Math.Round(volM3 * 1e9, 2),
                SurfaceAreaMm2: Math.Round(areaM2 * 1e6, 2),
                CenterOfMassXMm: Math.Round(com[0] * 1000.0, 2),
                AxialMomentOfInertiaKgM2: Math.Round(inertia[0], 6),
                PartFileName: $"{safeName}.SLDPRT",
                PartFileBinary: sldprtBytes,
                PreviewImagePng: pngBytes);
        }
        catch (Exception ex)
        {
            var root = ex is TargetInvocationException tie && tie.InnerException is not null
                ? tie.InnerException
                : ex;
            log.Add($"FAILED at [{currentStage}]: {root.Message}");
            return new CadGenerationResult(
                false, false, Resources.ServiceName_SwComShort, "Error",
                $"SolidWorks API error at '{currentStage}': {root.Message}",
                log, 0, 0, 0, 0, 0);
        }
        finally
        {
            if (swApp is not null && OperatingSystem.IsWindows())
                Marshal.ReleaseComObject(swApp);
        }
    }

    private static bool SelectFirstReferencePlane(object modelDoc)
    {
        try
        {
            object? feat = Invoke(modelDoc, "FirstFeature");
            while (feat is not null)
            {
                string? typeName = Invoke(feat, "GetTypeName2")?.ToString();
                if (string.Equals(typeName, "RefPlane", StringComparison.OrdinalIgnoreCase))
                {
                    object? selected = Invoke(feat, "Select2", false, 0);
                    return selected is bool b ? b : true;
                }
                feat = Invoke(feat, "GetNextFeature");
            }
        }
        catch
        {
            // Fall back to SelectByID2
        }
        return false;
    }

    private static object? Invoke(object target, string memberName, params object?[] args)
        => target.GetType().InvokeMember(
            memberName,
            BindingFlags.InvokeMethod | BindingFlags.GetProperty,
            null,
            target,
            args.Length == 0 ? null : args);

    private static object? GetProperty(object target, string propertyName)
        => target.GetType().InvokeMember(
            propertyName,
            BindingFlags.GetProperty,
            null,
            target,
            null);

    private static void SetProperty(object target, string propertyName, object value)
        => target.GetType().InvokeMember(
            propertyName,
            BindingFlags.SetProperty,
            null,
            target,
            [value]);

    private static void TryInvoke(Action action)
    {
        try { action(); } catch { /* Ignore optional preference calls */ }
    }

    private static byte[]? ReadFileWithRetry(string path, int retries = 6, int delayMs = 150)
    {
        if (!File.Exists(path))
            return null;

        for (int attempt = 0; attempt < retries; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                return ms.ToArray();
            }
            catch (IOException) when (attempt < retries - 1)
            {
                Thread.Sleep(delayMs);
            }
        }

        return null;
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }

    private static object? TryGetRunningSolidWorks(string progId)
    {
        try
        {
            if (CLSIDFromProgID(progId, out Guid clsid) == 0 &&
                GetActiveObject(ref clsid, IntPtr.Zero, out object obj) == 0)
            {
                return obj;
            }
        }
        catch
        {
            // Not running yet; caller will instantiate a new SolidWorks session
        }
        return null;
    }

    [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
    private static extern int CLSIDFromProgID(string lpszProgID, out Guid pclsid);

    [DllImport("oleaut32.dll")]
    private static extern int GetActiveObject(ref Guid rclsid, IntPtr pvReserved, [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);
}
