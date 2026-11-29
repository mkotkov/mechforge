using MechForge.Core.Domain.Features;
using MechForge.Core.Properties;

namespace MechForge.Core.Domain;

/// <summary>
/// Preconfigured stepped shaft templates for input, intermediate, and output reducer stages.
/// </summary>
public static class ShaftTemplates
{
    public static ShaftPart CreateInputShaftTemplate()
    {
        var shaft = new ShaftPart
        {
            Name = Resources.TemplateShaft1_Name,
            PartNumber = Resources.TemplateShaft1_PartNo,
            Material = MaterialSpec.Steel45,
            TorqueNm = 98.8,
            BendingMomentNm = 55.0,
            Steps =
            [
                new ShaftStep
                {
                    OrderIndex = 0,
                    Name = Resources.TemplateStep_CouplingEnd,
                    DiameterMm = 30.0,
                    LengthMm = 45.0,
                    Purpose = StepPurpose.Coupling,
                    Features =
                    [
                        new KeywayFeature { WidthMm = 8.0, HeightMm = 7.0, ShaftDepthMm = 4.0, LengthMm = 32.0, OffsetFromStepStartMm = 6.0 },
                        new ChamferFeature { SizeMm = 1.5, AngleDegrees = 45.0, Side = (Features.ChamferSide)ChamferSide.Left }
                    ]
                },
                new ShaftStep
                {
                    OrderIndex = 1,
                    Name = Resources.TemplateStep_BearingA,
                    DiameterMm = 35.0,
                    LengthMm = 35.0,
                    Purpose = StepPurpose.Bearing,
                    Features = [new FilletFeature { RadiusMm = 1.5, Side = (Features.FilletSide)FilletSide.RightTransition }]
                },
                new ShaftStep
                {
                    OrderIndex = 2,
                    Name = Resources.TemplateStep_PinionGear,
                    DiameterMm = 42.0,
                    LengthMm = 55.0,
                    Purpose = StepPurpose.Gear,
                    Features =
                    [
                        new KeywayFeature { WidthMm = 12.0, HeightMm = 8.0, ShaftDepthMm = 5.0, LengthMm = 40.0, OffsetFromStepStartMm = 7.5 },
                        new FilletFeature { RadiusMm = 1.5, Side = (Features.FilletSide)FilletSide.RightTransition }
                    ]
                },
                new ShaftStep
                {
                    OrderIndex = 3,
                    Name = Resources.TemplateStep_ThrustShoulder,
                    DiameterMm = 46.0,
                    LengthMm = 20.0,
                    Purpose = StepPurpose.Shoulder
                },
                new ShaftStep
                {
                    OrderIndex = 4,
                    Name = Resources.TemplateStep_BearingB,
                    DiameterMm = 35.0,
                    LengthMm = 35.0,
                    Purpose = StepPurpose.Bearing
                }
            ]
        };
        shaft.ReindexSteps();
        return shaft;
    }

    public static ShaftPart CreateIntermediateShaftTemplate()
    {
        var shaft = new ShaftPart
        {
            Name = Resources.TemplateShaft2_Name,
            PartNumber = Resources.TemplateShaft2_PartNo,
            Material = MaterialSpec.Steel40X,
            TorqueNm = 380.0,
            BendingMomentNm = 120.0,
            Steps =
            [
                new ShaftStep { OrderIndex = 0, Name = Resources.TemplateStep_BearingA, DiameterMm = 45.0, LengthMm = 38.0, Purpose = StepPurpose.Bearing },
                new ShaftStep
                {
                    OrderIndex = 1,
                    Name = Resources.TemplateStep_DrivenGear,
                    DiameterMm = 55.0,
                    LengthMm = 65.0,
                    Purpose = StepPurpose.Gear,
                    Features = [new KeywayFeature { WidthMm = 16.0, HeightMm = 10.0, ShaftDepthMm = 6.0, LengthMm = 48.0, OffsetFromStepStartMm = 8.5 }]
                },
                new ShaftStep { OrderIndex = 2, Name = Resources.TemplateStep_SpacerShoulder, DiameterMm = 60.0, LengthMm = 24.0, Purpose = StepPurpose.Shoulder },
                new ShaftStep
                {
                    OrderIndex = 3,
                    Name = Resources.TemplateStep_DrivingPinion,
                    DiameterMm = 52.0,
                    LengthMm = 60.0,
                    Purpose = StepPurpose.Gear,
                    Features = [new KeywayFeature { WidthMm = 16.0, HeightMm = 10.0, ShaftDepthMm = 6.0, LengthMm = 44.0, OffsetFromStepStartMm = 8.0 }]
                },
                new ShaftStep { OrderIndex = 4, Name = Resources.TemplateStep_BearingB, DiameterMm = 45.0, LengthMm = 38.0, Purpose = StepPurpose.Bearing }
            ]
        };
        shaft.ReindexSteps();
        return shaft;
    }

    public static ShaftPart CreateOutputShaftTemplate()
    {
        var shaft = new ShaftPart
        {
            Name = Resources.TemplateShaft3_Name,
            PartNumber = Resources.TemplateShaft3_PartNo,
            Material = MaterialSpec.Steel40X,
            TorqueNm = 760.0,
            BendingMomentNm = 185.0,
            Steps =
            [
                new ShaftStep { OrderIndex = 0, Name = Resources.TemplateStep_BearingA, DiameterMm = 60.0, LengthMm = 45.0, Purpose = StepPurpose.Bearing },
                new ShaftStep
                {
                    OrderIndex = 1,
                    Name = Resources.TemplateStep_MainGear,
                    DiameterMm = 72.0,
                    LengthMm = 80.0,
                    Purpose = StepPurpose.Gear,
                    Features = [new KeywayFeature { WidthMm = 20.0, HeightMm = 12.0, ShaftDepthMm = 7.5, LengthMm = 60.0, OffsetFromStepStartMm = 10.0 }]
                },
                new ShaftStep { OrderIndex = 2, Name = Resources.TemplateStep_ThrustCollar, DiameterMm = 78.0, LengthMm = 25.0, Purpose = StepPurpose.Shoulder },
                new ShaftStep { OrderIndex = 3, Name = Resources.TemplateStep_BearingB, DiameterMm = 60.0, LengthMm = 45.0, Purpose = StepPurpose.Bearing },
                new ShaftStep { OrderIndex = 4, Name = Resources.TemplateStep_SealJournal, DiameterMm = 55.0, LengthMm = 30.0, Purpose = StepPurpose.Seal },
                new ShaftStep
                {
                    OrderIndex = 5,
                    Name = Resources.TemplateStep_OutputDrive,
                    DiameterMm = 50.0,
                    LengthMm = 70.0,
                    Purpose = StepPurpose.Coupling,
                    Features = [new KeywayFeature { WidthMm = 14.0, HeightMm = 9.0, ShaftDepthMm = 5.5, LengthMm = 50.0, OffsetFromStepStartMm = 10.0 }]
                }
            ]
        };
        shaft.ReindexSteps();
        return shaft;
    }
}
