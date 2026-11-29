using MechForge.Core.Properties;
using MechForge.Core.ValueObjects;

namespace MechForge.Core.Domain;

/// <summary>
/// Represents a functional mechanical subsystem (such as a motor drive or reducer)
/// containing sub-assemblies and operating parameters.
/// </summary>
public sealed class Mechanism
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Resources.DefaultMechanismName;
    public string Code { get; set; } = Resources.DefaultMechanismCode;
    public string Description { get; set; } = string.Empty;
    public double InputPowerKw { get; set; } = 15.0;
    public double InputRpm { get; set; } = 1450.0;
    public List<SubAssembly> Assemblies { get; set; } = [];

    public double TotalMassKg => Math.Round(Assemblies.Sum(a => a.TotalMassKg), 3);

    public TorqueLoad CalculateInputTorque()
    {
        if (InputPowerKw <= 0 || InputRpm <= 0)
            return TorqueLoad.Zero;

        double nm = 9549.29658551372 * InputPowerKw / InputRpm;
        return TorqueLoad.FromNewtonMeters(nm);
    }
}
