using MechForge.Core.Analysis;
using MechForge.Core.Domain;
using MechForge.Core.Domain.Features;
using MechForge.Core.ValueObjects;
using MechForge.Tests.Properties;
using Xunit;
using FilletSide = MechForge.Core.Domain.Features.FilletSide;
using ValidationSeverity = MechForge.Core.Analysis.ValidationSeverity;
namespace MechForge.Tests;

public sealed class EngineeringAndValidationTests
{
    private readonly ShaftValidationEngine _validator = new();

    [Fact]
    public void RequiredDiameter_MatchesBriefExample()
    {
        // T = 200 N*m, [tau] = 25 MPa => d >= cbrt(16*200000 / (pi*25)) = 34.41 mm
        double dMin = new TorqueLoad(200).CalculateMinDiameterMm(25.0);
        Assert.InRange(dMin, 34.35, 34.45);
    }

    [Fact]
    public void PositiveDimension_ThrowsOnZeroOrNegative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PositiveDimension(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PositiveDimension(-12));
    }

    [Fact]
    public void PropagateKinematicTorques_UpdatesTargetMechanismShaft()
    {
        var project = MechanicalProject.CreateDemo();
        int updated = project.PropagateKinematicTorques();

        Assert.Equal(1, updated);
        var reducerInputShaft = project.Mechanisms[1].Assemblies[0].Parts.OfType<ShaftPart>().First();
        Assert.True(reducerInputShaft.TorqueNm > 170 && reducerInputShaft.TorqueNm < 185);
    }

    [Fact]
    public void Validate_DetectsAllKeyErrors_TorqueDiameter_Keyway_Fillet_UnmountableBearing()
    {
        var assembly = new SubAssembly { Name = Resources.TestAsm_GearboxNode };
        var s1 = new ShaftStep { OrderIndex = 0, Name = Resources.TestStep_LargeShoulder, DiameterMm = 45, LengthMm = 30, Purpose = StepPurpose.Shoulder };
        var s2 = new ShaftStep { OrderIndex = 1, Name = Resources.TestStep_TrappedBearing, DiameterMm = 30, LengthMm = 25, Purpose = StepPurpose.Bearing };
        var s3 = new ShaftStep { OrderIndex = 2, Name = Resources.TestStep_LargeGear, DiameterMm = 50, LengthMm = 40, Purpose = StepPurpose.Gear };

        // Invalid fillet (R=10 > shoulder height 7.5) and invalid keyway (wrong width & exceeds length)
        s1.Features.Add(new FilletFeature { StepId = s1.Id, RadiusMm = 10.0, Side = FilletSide.RightTransition });
        s3.Features.Add(new KeywayFeature { StepId = s3.Id, WidthMm = 10, HeightMm = 8, ShaftDepthMm = 5, LengthMm = 45, OffsetFromStepStartMm = 5 });

        var shaft = new ShaftPart
        {
            Name = Resources.TestShaft_Faulty,
            Material = MaterialSpec.Steel45,
            TorqueNm = 200.0,
            Steps = [s1, s2, s3]
        };

        var bearing = new StandardPart
        {
            Name = Resources.TestPart_Bearing6206,
            ComponentKind = PartKind.Bearing,
            MatingBoreDiameterMm = 30.0,
            MatingWidthMm = 16.0
        };

        assembly.AddPart(shaft);
        assembly.AddPart(bearing);

        var issues = _validator.Validate(shaft, assembly);

        Assert.Contains(issues, i => i.Code == Resources.ValCode_MinTorqueDiameter && i.Severity == ValidationSeverity.Error);
        Assert.Contains(issues, i => i.Code == Resources.ValCode_FilletExceedsShoulder && i.Severity == ValidationSeverity.Error);
        Assert.Contains(issues, i => i.Code == Resources.ValCode_KeywayNonStandardSize && i.Severity == ValidationSeverity.Error);
        Assert.Contains(issues, i => i.Code == Resources.ValCode_KeywayExceedsStepLength && i.Severity == ValidationSeverity.Error);
        Assert.Contains(issues, i => i.Code == Resources.ValCode_AssemblyPartUnmountable && i.Severity == ValidationSeverity.Error);
    }

    [Fact]
    public void BuiltInTemplates_PassValidationWithZeroErrors()
    {
        var input = ShaftTemplates.CreateInputShaftTemplate();
        var middle = ShaftTemplates.CreateIntermediateShaftTemplate();
        var output = ShaftTemplates.CreateOutputShaftTemplate();

        Assert.DoesNotContain(_validator.Validate(input), i => i.Severity == ValidationSeverity.Error);
        Assert.DoesNotContain(_validator.Validate(middle), i => i.Severity == ValidationSeverity.Error);
        Assert.DoesNotContain(_validator.Validate(output), i => i.Severity == ValidationSeverity.Error);
    }
}
