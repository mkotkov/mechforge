namespace MechForge.Core.Domain;

public enum PartKind
{
    Shaft,
    Bearing,
    Gear,
    Seal,
    Other,
    Standard
}

public enum StepPurpose
{
    Bearing,
    Gear,
    Seal,
    Shoulder,
    FreeEnd,
    Other,
    Coupling
}

public enum ConnectionType
{
    Coupling,
    GearMesh,
    ChainDrive,
    BeltDrive
}

public enum ValidationSeverity
{
    Info,
    Warning,
    Error
}

public enum ChamferSide
{
    Left,
    Right
}

public enum FilletSide
{
    LeftTransition,
    RightTransition
}
