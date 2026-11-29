using MechForge.Core.ValueObjects;

namespace MechForge.Core.Domain;

/// <summary>
/// Directed kinematic link transmitting power and torque between two mechanisms.
/// </summary>
public sealed class MechanismConnection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SourceMechanismId { get; set; }
    public Guid TargetMechanismId { get; set; }
    public ConnectionType Type { get; set; } = ConnectionType.Coupling;
    public double GearRatio { get; set; } = 1.0;
    public double Efficiency { get; set; } = 0.98;

    public TorqueLoad TransmitTorque(TorqueLoad inputTorque)
    {
        double ratio = GearRatio > 0 ? GearRatio : 1.0;
        double eta = Efficiency is > 0 and <= 1.0 ? Efficiency : 0.98;
        return new TorqueLoad(inputTorque.NewtonMeters * ratio * eta);
    }
}
