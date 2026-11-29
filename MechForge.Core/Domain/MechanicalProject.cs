using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Top-level engineering project containing mechanisms, kinematic links, sub-assemblies, and parts.
/// </summary>
public sealed class MechanicalProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = Resources.DefaultProjectName;
    public string Author { get; set; } = Resources.DefaultProjectAuthor;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<Mechanism> Mechanisms { get; set; } = [];
    public List<MechanismConnection> Connections { get; set; } = [];

    public event EventHandler? Changed;

    public double TotalProjectMassKg => Math.Round(Mechanisms.Sum(m => m.TotalMassKg), 3);

    public void Touch()
    {
        ModifiedAt = DateTimeOffset.UtcNow;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Propagates torque from driving mechanisms along MechanismConnections to target mechanisms' input shafts.
    /// </summary>
    public int PropagateKinematicTorques()
    {
        int updatedShafts = 0;
        var mechById = Mechanisms.ToDictionary(m => m.Id);

        foreach (var conn in Connections)
        {
            if (!mechById.TryGetValue(conn.SourceMechanismId, out var source) ||
                !mechById.TryGetValue(conn.TargetMechanismId, out var target))
            {
                continue;
            }

            var sourceTorque = source.CalculateInputTorque();
            if (sourceTorque.NewtonMeters <= 0)
            {
                var sourceShaft = source.Assemblies.SelectMany(a => a.Parts).OfType<ShaftPart>().FirstOrDefault();
                if (sourceShaft is not null)
                    sourceTorque = sourceShaft.GetTorqueLoad();
            }

            if (sourceTorque.NewtonMeters <= 0)
                continue;

            var transmitted = conn.TransmitTorque(sourceTorque);
            var targetInputShaft = target.Assemblies
                .SelectMany(a => a.Parts)
                .OfType<ShaftPart>()
                .FirstOrDefault();

            if (targetInputShaft is not null)
            {
                targetInputShaft.TorqueNm = Math.Round(transmitted.NewtonMeters, 2);
                updatedShafts++;
            }
        }

        if (updatedShafts > 0)
            Touch();

        return updatedShafts;
    }

    public static MechanicalProject CreateDemo()
    {
        var project = new MechanicalProject
        {
            Name = Resources.DefaultProjectName,
            Author = Resources.DefaultProjectAuthor
        };

        var motorMech = new Mechanism
        {
            Name = Resources.DemoMech1_Name,
            Code = Resources.DemoMech1_Code,
            Description = Resources.DemoMech1_Desc,
            InputPowerKw = 15.0,
            InputRpm = 1450.0
        };

        var motorNode = new SubAssembly { Name = Resources.DemoAsm1_Name, Code = Resources.DemoAsm1_Code };
        var motorShaft = new ShaftPart
        {
            Name = Resources.DemoShaft1_Name,
            PartNumber = Resources.DemoShaft1_PartNo,
            Material = MaterialSpec.Steel45,
            TorqueNm = motorMech.CalculateInputTorque().NewtonMeters,
            BendingMomentNm = 42.0,
            Steps =
            [
                new ShaftStep { OrderIndex = 0, Name = Resources.DemoStep_BearingDE, DiameterMm = 40.0, LengthMm = 55.0, Purpose = StepPurpose.Bearing },
                new ShaftStep { OrderIndex = 1, Name = Resources.DemoStep_RotorCore, DiameterMm = 55.0, LengthMm = 140.0, Purpose = StepPurpose.Other },
                new ShaftStep { OrderIndex = 2, Name = Resources.DemoStep_CouplingEnd, DiameterMm = 38.0, LengthMm = 65.0, Purpose = StepPurpose.Coupling }
            ]
        };
        motorShaft.ReindexSteps();
        motorNode.AddPart(motorShaft);
        motorMech.Assemblies.Add(motorNode);

        var gearboxMech = new Mechanism
        {
            Name = Resources.DemoMech2_Name,
            Code = Resources.DemoMech2_Code,
            Description = Resources.DemoMech2_Desc,
            InputPowerKw = 14.6,
            InputRpm = 1450.0
        };

        var inputNode = new SubAssembly { Name = Resources.DemoAsm2_Name, Code = Resources.DemoAsm2_Code };
        var inputShaft = ShaftTemplates.CreateInputShaftTemplate();
        inputShaft.TorqueNm = motorMech.CalculateInputTorque().NewtonMeters;

        var bearing1 = new StandardPart
        {
            Name = Resources.DemoBearing1_Name,
            PartNumber = Resources.DemoBearing1_PartNo,
            ComponentKind = PartKind.Bearing,
            Quantity = 2,
            UnitMassKg = 0.49,
            MatingBoreDiameterMm = 35.0,
            MatingWidthMm = 21.0
        };

        var gear1 = new StandardPart
        {
            Name = Resources.DemoGear1_Name,
            PartNumber = Resources.DemoGear1_PartNo,
            ComponentKind = PartKind.Gear,
            Quantity = 1,
            UnitMassKg = 3.6,
            MatingBoreDiameterMm = 40.0,
            MatingWidthMm = 45.0
        };

        inputNode.AddPart(inputShaft);
        inputNode.AddPart(bearing1);
        inputNode.AddPart(gear1);

        var outputNode = new SubAssembly { Name = Resources.DemoAsm3_Name, Code = Resources.DemoAsm3_Code };
        var outputShaft = ShaftTemplates.CreateOutputShaftTemplate();
        outputShaft.TorqueNm = inputShaft.TorqueNm * 8.0 * 0.96;

        var bearing2 = new StandardPart
        {
            Name = Resources.DemoBearing2_Name,
            PartNumber = Resources.DemoBearing2_PartNo,
            ComponentKind = PartKind.Bearing,
            Quantity = 2,
            UnitMassKg = 1.05,
            MatingBoreDiameterMm = 60.0,
            MatingWidthMm = 22.0
        };

        outputNode.AddPart(outputShaft);
        outputNode.AddPart(bearing2);

        gearboxMech.Assemblies.Add(inputNode);
        gearboxMech.Assemblies.Add(outputNode);

        project.Mechanisms.Add(motorMech);
        project.Mechanisms.Add(gearboxMech);

        project.Connections.Add(new MechanismConnection
        {
            SourceMechanismId = motorMech.Id,
            TargetMechanismId = gearboxMech.Id,
            Type = ConnectionType.BeltDrive,
            GearRatio = 1.8,
            Efficiency = 0.99
        });

        return project;
    }
}
