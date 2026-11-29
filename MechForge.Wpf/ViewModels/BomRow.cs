namespace MechForge.Wpf.ViewModels;

public sealed record BomRow(
    string Mechanism,
    string Assembly,
    string PartNumber,
    string PartName,
    string Kind,
    int Quantity,
    double UnitMassKg,
    double TotalMassKg);

public sealed record MechanismSummaryRow(
    string MechanismName,
    string Code,
    int AssembliesCount,
    int PartsCount,
    double InputPowerKw,
    double InputTorqueNm,
    double TotalMassKg);
