using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MechForge.Core.Analysis;
using MechForge.Core.Contracts;
using MechForge.Core.Domain;
using MechForge.Core.Domain.Features;
using MechForge.Core.Storage;
using MechForge.Persistence;
using MechForge.Wpf.Controls;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using FilletSide = MechForge.Core.Domain.Features.FilletSide;
using Resources = MechForge.Wpf.Properties.Resources;

namespace MechForge.Wpf.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private const int StorageTabIndex = 4;

    private readonly IProjectStorage _fileStorage;
    private readonly EfCoreProjectStorage _dbStorage;
    private readonly ICadService _cadService;
    private readonly IFileDialogService _fileDialogs;
    private readonly AnalysisRunner _runner;
    private readonly ShaftValidationEngine _validator = new();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private bool _isLoadingProject;

    [ObservableProperty] private MechanicalProject project = MechanicalProject.CreateDemo();
    [ObservableProperty] private Mechanism? selectedMechanism;
    [ObservableProperty] private MechanismSummaryRow? selectedMechanismSummary;
    [ObservableProperty] private SubAssembly? selectedAssembly;
    [ObservableProperty] private ShaftPart? selectedShaft;
    [ObservableProperty] private ShaftStep? selectedStep;
    [ObservableProperty] private ShaftFeatureBase? selectedFeature;
    [ObservableProperty] private string editableName = string.Empty;

    [ObservableProperty] private ObservableCollection<SavedProjectSummary> savedProjects = [];
    [ObservableProperty] private SavedProjectSummary? selectedSavedProject;

    [ObservableProperty] private ObservableCollection<ShaftStep> shaftSteps = [];
    [ObservableProperty] private ObservableCollection<ShaftFeatureBase> stepFeatures = [];
    [ObservableProperty] private ObservableCollection<StandardPart> currentAssemblyMatingParts = [];
    [ObservableProperty] private ObservableCollection<ProjectTreeNode> mechanismNodes = [];
    [ObservableProperty] private ProjectTreeNode? selectedTreeNode;
    [ObservableProperty] private ObservableCollection<ValidationIssue> validationIssues = [];
    [ObservableProperty] private ObservableCollection<SegmentResult> analysisRows = [];
    [ObservableProperty] private ObservableCollection<BomRow> bomRows = [];
    [ObservableProperty] private ObservableCollection<MechanismSummaryRow> mechanismSummaries = [];

    [ObservableProperty] private string statusMessage = Resources.Status_Ready;
    [ObservableProperty] private string analysisSummary = Resources.Status_NoAnalysisYet;
    [ObservableProperty] private string storagePath = Resources.Status_NotSavedYet;
    [ObservableProperty] private string lastSavedDisplay = Resources.Dash;
    [ObservableProperty] private string searchQuery = string.Empty;
    [ObservableProperty] private double progress;
    [ObservableProperty] private double previewZoom = 1.0;
    [ObservableProperty] private int previewRenderTick;
    [ObservableProperty] private int selectedTabIndex;
    [ObservableProperty] private bool isBusy;

    [ObservableProperty] private BitmapImage? cadPreviewImage;
    [ObservableProperty] private string cadMassDisplay = Resources.Dash;
    [ObservableProperty] private string cadVolumeDisplay = Resources.Dash;
    [ObservableProperty] private string cadCenterOfMassDisplay = Resources.Dash;
    [ObservableProperty] private string cadInertiaDisplay = Resources.Dash;
    [ObservableProperty] private string cadRebuildInfo = Resources.Status_NotGeneratedYet;

    [ObservableProperty] private MechanismConnection? selectedConnection;
    [ObservableProperty] private ObservableCollection<MechanismLinkRow> connectionRows = [];
    [ObservableProperty] private MechanismLinkRow? selectedConnectionRow;

    [ObservableProperty] private Mechanism? linkSourceMechanism;
    [ObservableProperty] private Mechanism? linkTargetMechanism;
    [ObservableProperty] private ConnectionType newLinkType = ConnectionType.GearMesh;
    [ObservableProperty] private double newLinkGearRatio = 2.5;
    [ObservableProperty] private double newLinkEfficiency = 0.97;

    [ObservableProperty] private ObservableCollection<KinematicFlowNode> kinematicFlowNodes = [];
    [ObservableProperty] private KinematicFlowNode? selectedFlowNode;
    [ObservableProperty] private ObservableCollection<KinematicFlowCard> kinematicFlowCards = [];

    [ObservableProperty] private ObservableCollection<Mechanism> availableMechanisms = [];

    [ObservableProperty] private ObservableCollection<KinematicGraphNode> graphNodes = [];
    [ObservableProperty] private ObservableCollection<KinematicGraphEdge> graphEdges = [];
    [ObservableProperty] private double graphCanvasWidth = 600;
    [ObservableProperty] private double graphCanvasHeight = 220;

    public IReadOnlyList<MaterialSpec> AvailableMaterials => MaterialSpec.BuiltInMaterials;
    public string CadServiceStatus => _cadService.ServiceName;
    public bool IsCadConnected => _cadService.IsCadAvailable();
    public int ErrorCount => ValidationIssues.Count(i => i.Severity == Core.Analysis.ValidationSeverity.Error);
    public int WarningCount => ValidationIssues.Count(i => i.Severity == Core.Analysis.ValidationSeverity.Warning);
    public double SelectedAssemblyMassKg => SelectedAssembly?.TotalMassKg ?? 0;

    public MainViewModel(
        JsonProjectStorage fileStorage,
        EfCoreProjectStorage dbStorage,
        ICadService cadService,
        IFileDialogService fileDialogs,
        AnalysisRunner runner)
    {
        _fileStorage = fileStorage;
        _dbStorage = dbStorage;
        _cadService = cadService;
        _fileDialogs = fileDialogs;
        _runner = runner;

        InitializeSelectionFromProject(Project);
    }

    public sealed record MechanismLinkRow(
        MechanismConnection Connection,
        string SourceName,
        string TargetName);

    public sealed record KinematicFlowNode(
        string Title,
        string Subtitle,
        string Badge,
        bool IsCycle,
        Mechanism? Mechanism,
        MechanismConnection? Connection,
        ObservableCollection<KinematicFlowNode> Children);

    public sealed record KinematicFlowCard(
        string Code,
        string Name,
        string PowerText,
        string TorqueText,
        bool IsCycle,
        bool HasIncomingArrow,
        string ArrowType,
        string ArrowParams,
        Mechanism? Mechanism,
        MechanismConnection? Connection);

    partial void OnProjectChanged(MechanicalProject value) => InitializeSelectionFromProject(value);
    partial void OnSearchQueryChanged(string value) => RebuildTree();

    partial void OnSelectedMechanismChanged(Mechanism? value)
    {
        if (value is not null && SelectedTreeNode?.Model is Mechanism)
            EditableName = value.Name;

        if (value is not null && LinkSourceMechanism is null)
            LinkSourceMechanism = value;

        if (value is null)
        {
            SelectedMechanismSummary = null;
            return;
        }

        var matchingSummary = MechanismSummaries.FirstOrDefault(s => s.Code == value.Code);
        if (matchingSummary is not null && !ReferenceEquals(SelectedMechanismSummary, matchingSummary))
            SelectedMechanismSummary = matchingSummary;
    }

    partial void OnSelectedMechanismSummaryChanged(MechanismSummaryRow? value)
    {
        if (value is null)
            return;

        var mech = Project.Mechanisms.FirstOrDefault(m => m.Code == value.Code);
        if (mech is not null && !ReferenceEquals(SelectedMechanism, mech))
        {
            SelectedMechanism = mech;
            SelectedAssembly = mech.Assemblies.FirstOrDefault();
            var firstShaft = mech.Assemblies.SelectMany(a => a.Parts).OfType<ShaftPart>().FirstOrDefault();
            if (firstShaft is not null)
                SelectedShaft = firstShaft;
            EditableName = mech.Name;
        }
    }

    partial void OnSelectedConnectionRowChanged(MechanismLinkRow? value)
    {
        SelectedConnection = value?.Connection;
    }

    partial void OnSelectedFlowNodeChanged(KinematicFlowNode? value)
    {
        if (value is null)
            return;

        if (value.Connection is not null)
        {
            SelectedConnection = value.Connection;
            SelectedConnectionRow = ConnectionRows.FirstOrDefault(r => r.Connection == value.Connection);
            return;
        }

        if (value.Mechanism is not null)
            SelectedMechanism = value.Mechanism;
    }

    [RelayCommand]
    private void SelectFlowCard(KinematicFlowCard? card)
    {
        if (card is null)
            return;

        if (card.Connection is not null)
        {
            SelectedConnection = card.Connection;
            SelectedConnectionRow = ConnectionRows.FirstOrDefault(r => r.Connection == card.Connection);
            return;
        }

        if (card.Mechanism is not null)
            SelectedMechanism = card.Mechanism;
    }

    private void RefreshMechanismOptions()
    {
        var previousSourceId = LinkSourceMechanism?.Id;
        var previousTargetId = LinkTargetMechanism?.Id;

        AvailableMechanisms = new ObservableCollection<Mechanism>(Project.Mechanisms);

        LinkSourceMechanism = AvailableMechanisms.FirstOrDefault(m => m.Id == previousSourceId)
            ?? SelectedMechanism
            ?? AvailableMechanisms.FirstOrDefault();

        LinkTargetMechanism = AvailableMechanisms.FirstOrDefault(m =>
            m.Id == previousTargetId && m.Id != LinkSourceMechanism?.Id)
            ?? AvailableMechanisms.FirstOrDefault(m => m.Id != LinkSourceMechanism?.Id);
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == StorageTabIndex)
            _ = RefreshSavedProjectsAsync();
    }

    partial void OnSelectedShaftChanged(ShaftPart? value)
    {
        SyncStepsFromShaft(value);
        UpdateCadOutputDisplay(value?.LastCadResult);
        ValidateAndCalculate();
    }

    partial void OnSelectedStepChanged(ShaftStep? value)
    {
        StepFeatures = value is null
            ? []
            : new ObservableCollection<ShaftFeatureBase>(value.Features);
        SelectedFeature = StepFeatures.FirstOrDefault();

        if (value is not null && SelectedTreeNode?.Model is not ShaftStep)
            EditableName = value.Name;
    }

    partial void OnSelectedTreeNodeChanged(ProjectTreeNode? value)
    {
        var name = ResolveModelName(value?.Model);
        if (name is not null)
            EditableName = name;
    }

    private static string? ResolveModelName(object? model) => model switch
    {
        Mechanism m => m.Name,
        SubAssembly a => a.Name,
        Part p => p.Name,
        ShaftStep s => s.Name,
        ShaftFeatureBase f => f.Summary,
        MechanismConnection c => $"{c.Type} ({c.GearRatio:F2})",
        _ => null
    };

    private void InitializeSelectionFromProject(MechanicalProject proj)
    {
        SelectedTreeNode = null;
        SelectedConnection = proj.Connections.FirstOrDefault();
        SelectedMechanism = proj.Mechanisms.FirstOrDefault();
        SelectedAssembly = SelectedMechanism?.Assemblies.FirstOrDefault();
        SelectedShaft = proj.Mechanisms
            .SelectMany(m => m.Assemblies)
            .SelectMany(a => a.Parts)
            .OfType<ShaftPart>()
            .FirstOrDefault();

        EditableName = SelectedMechanism?.Name ?? string.Empty;

        RebuildTree();
        RefreshBom();
        RefreshMechanismOptions();
        ValidateAndCalculate();
        SyncSelectedSavedProject();
    }

    private void SyncSelectedSavedProject()
    {
        if (SavedProjects.Count == 0)
        {
            SelectedSavedProject = null;
            return;
        }

        SelectedSavedProject = SavedProjects.FirstOrDefault(p => p.Id == Project.Id)
            ?? SavedProjects.FirstOrDefault();
    }

    private void SyncStepsFromShaft(ShaftPart? shaft)
    {
        if (shaft is null)
        {
            ShaftSteps = [];
            SelectedStep = null;
            return;
        }

        shaft.ReindexSteps();
        ShaftSteps = new ObservableCollection<ShaftStep>(shaft.Steps);
        SelectedStep = ShaftSteps.FirstOrDefault();

        var parentAssembly = Project.Mechanisms
            .SelectMany(m => m.Assemblies)
            .FirstOrDefault(a => a.Parts.Contains(shaft));

        if (parentAssembly is not null)
        {
            SelectedAssembly = parentAssembly;
            SelectedMechanism = Project.Mechanisms.FirstOrDefault(m => m.Assemblies.Contains(parentAssembly));
        }

        CurrentAssemblyMatingParts = parentAssembly is null
            ? []
            : new ObservableCollection<StandardPart>(parentAssembly.Parts.OfType<StandardPart>());

        OnPropertyChanged(nameof(SelectedAssemblyMassKg));
        PreviewRenderTick++;
    }

    private void UpdateCadOutputDisplay(CadGenerationSummary? cad)
    {
        if (cad is null || !cad.IsGenerated)
        {
            CadMassDisplay = SelectedShaft is not null
                ? string.Format(Resources.Fmt_MassEst, SelectedShaft.EstimateAnalyticalMassKg())
                : Resources.Dash;
            CadVolumeDisplay = Resources.Dash;
            CadCenterOfMassDisplay = Resources.Dash;
            CadInertiaDisplay = Resources.Dash;
            CadRebuildInfo = Resources.Status_NotGeneratedInCad;
            CadPreviewImage = null;
            return;
        }

        CadMassDisplay = string.Format(Resources.Fmt_MassKg, cad.MassKg);
        CadVolumeDisplay = string.Format(Resources.Fmt_VolumeMm3, cad.VolumeMm3);
        CadCenterOfMassDisplay = string.Format(Resources.Fmt_ComX, cad.CenterOfMassXMm);
        CadInertiaDisplay = string.Format(Resources.Fmt_Inertia, cad.AxialMomentOfInertiaKgM2);
        CadRebuildInfo = string.Format(Resources.Fmt_CadRebuild, cad.SolidWorksVersion, cad.RebuildStatus);

        if (cad.PreviewImagePng is { Length: > 0 })
        {
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(cad.PreviewImagePng);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            CadPreviewImage = bmp;
        }
        else
        {
            CadPreviewImage = null;
        }
    }

    // Navigation and zoom commands
    [RelayCommand] private void SelectTab(string indexStr) { if (int.TryParse(indexStr, out int idx)) SelectedTabIndex = idx; }
    [RelayCommand] private void ZoomIn() => PreviewZoom = Math.Min(2.5, Math.Round(PreviewZoom + 0.15, 2));
    [RelayCommand] private void ZoomOut() => PreviewZoom = Math.Max(0.5, Math.Round(PreviewZoom - 0.15, 2));
    [RelayCommand] private void ZoomReset() => PreviewZoom = 1.0;

    // BOM tree and hierarchy commands
    [RelayCommand]
    private void NewProject()
    {
        Project = MechanicalProject.CreateDemo();
        StoragePath = Resources.Storage_NewDemo;
        StatusMessage = Resources.Status_DemoLoaded;
    }

    [RelayCommand]
    private void ApplyRename()
    {
        var trimmed = EditableName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            StatusMessage = "Name cannot be empty or whitespace.";
            return;
        }

        EditableName = trimmed;

        if (SelectedTreeNode?.Model is Mechanism mech)
            mech.Name = trimmed;
        else if (SelectedTreeNode?.Model is SubAssembly asm)
            asm.Name = trimmed;
        else if (SelectedTreeNode?.Model is Part part)
            part.Name = trimmed;
        else if (SelectedTreeNode?.Model is ShaftStep treeStep)
            treeStep.Name = trimmed;
        else if (SelectedStep is not null && SelectedTabIndex == 0 && SelectedTreeNode is null)
            SelectedStep.Name = trimmed;
        else if (SelectedMechanism is not null)
            SelectedMechanism.Name = trimmed;
        else
            return;

        Project.Touch();
        OnPropertyChanged(nameof(SelectedMechanism));
        OnPropertyChanged(nameof(SelectedAssembly));
        OnPropertyChanged(nameof(SelectedShaft));
        OnPropertyChanged(nameof(SelectedStep));
        PreviewRenderTick++;
        RebuildTree();
        RefreshBom();
        RefreshMechanismOptions();
        StatusMessage = $"Renamed to '{trimmed}'.";
    }

    [RelayCommand]
    private void NewBlankProject()
    {
        Project = new MechanicalProject
        {
            Name = Resources.Default_BlankProjectName,
            Author = Project.Author
        };
        StoragePath = Resources.Storage_NewBlank;
        StatusMessage = Resources.Status_BlankCreated;
    }

    [RelayCommand]
    private void DeleteSelectedNode()
    {
        var node = SelectedTreeNode;
        if (node?.Model is null)
        {
            StatusMessage = Resources.Status_SelectNodeToDelete;
            return;
        }

        switch (node.Model)
        {
            case Mechanism mech:
                Project.Connections.RemoveAll(c => c.SourceMechanismId == mech.Id || c.TargetMechanismId == mech.Id);
                Project.Mechanisms.Remove(mech);
                if (SelectedMechanism == mech)
                {
                    SelectedMechanism = Project.Mechanisms.FirstOrDefault();
                    SelectedAssembly = SelectedMechanism?.Assemblies.FirstOrDefault();
                    SelectedShaft = SelectedMechanism?.Assemblies.SelectMany(a => a.Parts).OfType<ShaftPart>().FirstOrDefault();
                }
                RefreshMechanismOptions();
                StatusMessage = string.Format(Resources.StatusFmt_DeletedMechanism, mech.Name);
                break;

            case SubAssembly asm:
                foreach (var m in Project.Mechanisms)
                    m.Assemblies.Remove(asm);
                if (SelectedAssembly == asm)
                {
                    SelectedAssembly = SelectedMechanism?.Assemblies.FirstOrDefault();
                    SelectedShaft = SelectedAssembly?.Parts.OfType<ShaftPart>().FirstOrDefault();
                }
                StatusMessage = string.Format(Resources.StatusFmt_DeletedAssembly, asm.Name);
                break;

            case Part part:
                foreach (var m in Project.Mechanisms)
                    foreach (var a in m.Assemblies)
                        a.Parts.Remove(part);
                if (part is ShaftPart shaft && SelectedShaft == shaft)
                {
                    SelectedShaft = Project.Mechanisms
                        .SelectMany(m => m.Assemblies)
                        .SelectMany(a => a.Parts)
                        .OfType<ShaftPart>()
                        .FirstOrDefault();
                }
                CurrentAssemblyMatingParts = SelectedAssembly is null
                    ? []
                    : new ObservableCollection<StandardPart>(SelectedAssembly.Parts.OfType<StandardPart>());
                StatusMessage = string.Format(Resources.StatusFmt_DeletedPart, part.Name);
                break;

            case MechanismConnection conn:
                Project.Connections.Remove(conn);
                if (SelectedConnection == conn)
                    SelectedConnection = Project.Connections.FirstOrDefault();
                StatusMessage = Resources.Status_DeletedLink;
                break;

            default:
                StatusMessage = Resources.Status_CannotDelete;
                return;
        }

        SelectedTreeNode = null;
        Project.Touch();
        RebuildTree();
        RefreshBom();
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void AddMechanism()
    {
        string code = GenerateUniqueMechanismCode();
        int index = Project.Mechanisms.Count + 1;
        var mech = new Mechanism
        {
            Name = string.Format(Resources.Fmt_MechanismName, index),
            Code = code,
            InputPowerKw = 11.0,
            InputRpm = 1450.0
        };
        Project.Mechanisms.Add(mech);
        SelectedMechanism = mech;
        EditableName = mech.Name;
        RefreshMechanismOptions();
        Project.Touch();
        RebuildTree();
        RefreshBom();
        StatusMessage = string.Format(Resources.StatusFmt_AddedMechanism, mech.Name);
    }

    [RelayCommand]
    private void ReplaceSelectedMechanism()
    {
        var oldMech = SelectedMechanism;
        if (oldMech is null)
        {
            StatusMessage = "Select a mechanism to replace.";
            return;
        }

        string nextCode = GenerateUniqueMechanismCode();
        var replacement = new Mechanism
        {
            Name = $"{oldMech.Name} (Replacement)",
            Code = nextCode,
            InputPowerKw = oldMech.InputPowerKw,
            InputRpm = oldMech.InputRpm,
            Assemblies = oldMech.Assemblies
        };

        int oldIndex = Project.Mechanisms.IndexOf(oldMech);
        Project.Mechanisms.Remove(oldMech);
        if (oldIndex >= 0 && oldIndex <= Project.Mechanisms.Count)
            Project.Mechanisms.Insert(oldIndex, replacement);
        else
            Project.Mechanisms.Add(replacement);

        foreach (var conn in Project.Connections)
        {
            if (conn.SourceMechanismId == oldMech.Id)
                conn.SourceMechanismId = replacement.Id;
            if (conn.TargetMechanismId == oldMech.Id)
                conn.TargetMechanismId = replacement.Id;
        }

        // Remove self-loops and duplicate directed edges after remapping
        Project.Connections = Project.Connections
            .Where(c => c.SourceMechanismId != c.TargetMechanismId)
            .GroupBy(c => (c.SourceMechanismId, c.TargetMechanismId))
            .Select(g => g.First())
            .ToList();

        SelectedMechanism = replacement;
        SelectedAssembly = replacement.Assemblies.FirstOrDefault();
        SelectedShaft = replacement.Assemblies.SelectMany(a => a.Parts).OfType<ShaftPart>().FirstOrDefault();
        EditableName = replacement.Name;
        RefreshMechanismOptions();

        Project.Touch();
        RebuildTree();
        RefreshBom();
        ValidateAndCalculate();
        StatusMessage = $"Replaced '{oldMech.Name}' with '{replacement.Name}' and preserved kinematic links.";
    }

    [RelayCommand]
    private void AddAssembly()
    {
        var mech = SelectedMechanism ?? Project.Mechanisms.FirstOrDefault();
        if (mech is null)
        {
            AddMechanism();
            mech = SelectedMechanism!;
        }

        int index = mech.Assemblies.Count + 1;
        var node = new SubAssembly
        {
            Name = string.Format(Resources.Fmt_AssemblyName, index),
            Code = string.Format(Resources.Fmt_AssemblyCode, index)
        };
        mech.Assemblies.Add(node);
        SelectedAssembly = node;
        EditableName = node.Name;
        Project.Touch();
        RebuildTree();
        RefreshBom();
        StatusMessage = string.Format(Resources.StatusFmt_AddedAssembly, node.Name, mech.Name);
    }

    [RelayCommand]
    private void AddBearingPart()
    {
        var node = EnsureSelectedAssembly();
        double bore = SelectedStep?.DiameterMm ?? 35.0;
        var bearing = new StandardPart
        {
            Name = string.Format(Resources.Fmt_BearingName, bore),
            PartNumber = string.Format(Resources.Fmt_BearingCode, bore),
            ComponentKind = PartKind.Bearing,
            Quantity = 2,
            UnitMassKg = 0.42,
            MatingBoreDiameterMm = bore,
            MatingWidthMm = 20.0
        };
        node.AddPart(bearing);
        CurrentAssemblyMatingParts = new ObservableCollection<StandardPart>(node.Parts.OfType<StandardPart>());
        Project.Touch();
        RebuildTree();
        RefreshBom();
        ValidateAndCalculate();
        StatusMessage = string.Format(Resources.StatusFmt_AddedBearing, bearing.Name, node.Name);
    }

    [RelayCommand]
    private void AddShaft()
    {
        var node = EnsureSelectedAssembly();
        var shaft = ShaftTemplates.CreateInputShaftTemplate();
        shaft.Name = string.Format(Resources.Fmt_ShaftName, node.Parts.OfType<ShaftPart>().Count() + 1);
        node.AddPart(shaft);
        SelectedShaft = shaft;
        EditableName = shaft.Name;
        Project.Touch();
        RebuildTree();
        RefreshBom();
        StatusMessage = string.Format(Resources.StatusFmt_AddedShaft, shaft.Name, node.Name);
    }

    [RelayCommand]
    private void ApplyShaftTemplate(string templateKey)
    {
        var node = EnsureSelectedAssembly();
        ShaftPart created = templateKey switch
        {
            "Intermediate" => ShaftTemplates.CreateIntermediateShaftTemplate(),
            "Output" => ShaftTemplates.CreateOutputShaftTemplate(),
            _ => ShaftTemplates.CreateInputShaftTemplate()
        };
        node.AddPart(created);
        SelectedShaft = created;
        EditableName = created.Name;
        Project.Touch();
        RebuildTree();
        RefreshBom();
        StatusMessage = string.Format(Resources.Status_CreatedFromTemplate, created.Name);
    }

    [RelayCommand]
    private void AddMechanismConnection()
    {
        if (Project.Mechanisms.Count < 2)
        {
            StatusMessage = Resources.Status_NeedTwoMechanisms;
            return;
        }

        Mechanism source;
        Mechanism? target;

        if (LinkSourceMechanism is not null && LinkTargetMechanism is not null)
        {
            source = LinkSourceMechanism;
            target = LinkTargetMechanism;

            if (!CanAddDirectedLink(source.Id, target.Id, out string reason))
            {
                StatusMessage = reason;
                return;
            }
        }
        else
        {
            source = SelectedMechanism ?? Project.Mechanisms[0];

            // Pick the first candidate that avoids self-loops, duplicates, and cycles
            target = Project.Mechanisms
                .Where(m => m.Id != source.Id)
                .FirstOrDefault(m => CanAddDirectedLink(source.Id, m.Id, out _));

            if (target is null)
            {
                StatusMessage = $"No valid acyclic target left for '{source.Name}'.";
                return;
            }
        }

        double ratio = NewLinkGearRatio > 0 ? NewLinkGearRatio : 1.0;
        double efficiency = Math.Clamp(NewLinkEfficiency, 0.05, 1.0);

        var connection = new MechanismConnection
        {
            SourceMechanismId = source.Id,
            TargetMechanismId = target.Id,
            Type = NewLinkType,
            GearRatio = ratio,
            Efficiency = efficiency
        };

        Project.Connections.Add(connection);
        SelectedConnection = connection;
        Project.Touch();
        RefreshConnectionRows();
        RebuildTree();
        StatusMessage = string.Format(Resources.StatusFmt_AddedLink, source.Name, target.Name);
    }

    private bool CanAddDirectedLink(Guid sourceId, Guid targetId, out string reason)
    {
        if (sourceId == targetId)
        {
            reason = "Self-loop is not allowed.";
            return false;
        }

        bool duplicateExists = Project.Connections.Any(c =>
            c.SourceMechanismId == sourceId && c.TargetMechanismId == targetId);
        if (duplicateExists)
        {
            reason = "A link between these two mechanisms already exists.";
            return false;
        }

        // Reject if source is reachable from target, which would form a cycle
        if (IsReachable(startId: targetId, goalId: sourceId))
        {
            reason = "Cyclic kinematic connections are not allowed.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private bool IsReachable(Guid startId, Guid goalId)
    {
        if (startId == goalId)
            return true;

        var visited = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(startId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current))
                continue;

            foreach (var conn in Project.Connections)
            {
                if (conn.SourceMechanismId != current)
                    continue;

                if (conn.TargetMechanismId == goalId)
                    return true;

                if (!visited.Contains(conn.TargetMechanismId))
                    queue.Enqueue(conn.TargetMechanismId);
            }
        }

        return false;
    }

    [RelayCommand]
    private void RemoveSelectedConnection()
    {
        var targetConnection = SelectedConnectionRow?.Connection ?? SelectedConnection;
        if (targetConnection is null)
        {
            StatusMessage = "Select a kinematic link to remove.";
            return;
        }

        Project.Connections.Remove(targetConnection);
        SelectedConnection = Project.Connections.FirstOrDefault();
        Project.Touch();
        RefreshConnectionRows();
        RebuildTree();
        StatusMessage = Resources.Status_DeletedLink;
    }

    private void RefreshConnectionRows()
    {
        var namesById = Project.Mechanisms.ToDictionary(m => m.Id, m => m.Name);
        var rows = Project.Connections.Select(c => new MechanismLinkRow(
            c,
            namesById.GetValueOrDefault(c.SourceMechanismId, c.SourceMechanismId.ToString()[..8]),
            namesById.GetValueOrDefault(c.TargetMechanismId, c.TargetMechanismId.ToString()[..8])));

        ConnectionRows = new ObservableCollection<MechanismLinkRow>(rows);
        SelectedConnectionRow = ConnectionRows.FirstOrDefault(r => r.Connection == SelectedConnection)
            ?? ConnectionRows.FirstOrDefault();
        SelectedConnection = SelectedConnectionRow?.Connection;

        RebuildKinematicFlow();
    }

    private string GenerateUniqueMechanismCode()
    {
        var used = Project.Mechanisms.Select(m => m.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int i = Project.Mechanisms.Count + 1;
        while (true)
        {
            string candidate = string.Format(Resources.Fmt_MechanismCode, i++);
            if (!used.Contains(candidate))
                return candidate;
        }
    }

    private void RebuildKinematicFlow()
    {
        var byId = Project.Mechanisms.ToDictionary(m => m.Id);
        var incomingTargets = Project.Connections.Select(c => c.TargetMechanismId).ToHashSet();

        var roots = Project.Mechanisms
            .Where(m => !incomingTargets.Contains(m.Id))
            .ToList();

        var globalVisited = new HashSet<Guid>();
        var cards = new List<KinematicFlowCard>();
        var treeRoots = new ObservableCollection<KinematicFlowNode>();

        void Traverse(Mechanism mech, MechanismConnection? incoming, HashSet<Guid> pathVisited, bool isCycle)
        {
            bool showArrow = incoming is not null;
            string arrowType = incoming?.Type.ToString() ?? string.Empty;
            string arrowParams = incoming is null ? string.Empty : $"i={incoming.GearRatio:F2} · η={incoming.Efficiency:F2}";

            cards.Add(new KinematicFlowCard(
                mech.Code,
                mech.Name,
                $"{mech.InputPowerKw:F1} kW",
                $"{mech.CalculateInputTorque().NewtonMeters:F1} N·m",
                isCycle,
                showArrow,
                arrowType,
                arrowParams,
                mech,
                incoming));

            if (isCycle || !pathVisited.Add(mech.Id))
                return;

            globalVisited.Add(mech.Id);

            foreach (var conn in Project.Connections.Where(c => c.SourceMechanismId == mech.Id))
            {
                if (!byId.TryGetValue(conn.TargetMechanismId, out var target))
                    continue;

                bool childIsCycle = pathVisited.Contains(target.Id);
                Traverse(target, conn, pathVisited, childIsCycle);
            }

            pathVisited.Remove(mech.Id);
        }

        foreach (var root in roots)
        {
            var pathVisited = new HashSet<Guid>();
            Traverse(root, null, pathVisited, isCycle: false);
            treeRoots.Add(BuildFlowNode(root, null, byId, new HashSet<Guid>(), isCycle: false));
        }

        // Include any mechanisms inside disconnected cycles so nothing disappears
        foreach (var mech in Project.Mechanisms.Where(m => !globalVisited.Contains(m.Id)))
        {
            var pathVisited = new HashSet<Guid>();
            Traverse(mech, null, pathVisited, isCycle: false);
            treeRoots.Add(BuildFlowNode(mech, null, byId, new HashSet<Guid>(), isCycle: false));
        }

        KinematicFlowNodes = treeRoots;
        KinematicFlowCards = new ObservableCollection<KinematicFlowCard>(cards);

        var layout = KinematicGraphLayoutBuilder.Build(Project.Mechanisms, Project.Connections);
        GraphNodes = new ObservableCollection<KinematicGraphNode>(layout.Nodes);
        GraphEdges = new ObservableCollection<KinematicGraphEdge>(layout.Edges);
        GraphCanvasWidth = layout.CanvasWidth;
        GraphCanvasHeight = layout.CanvasHeight;
    }

    private KinematicFlowNode BuildFlowNode(
        Mechanism mech,
        MechanismConnection? incoming,
        IReadOnlyDictionary<Guid, Mechanism> byId,
        HashSet<Guid> pathVisited,
        bool isCycle)
    {
        string badge = isCycle
            ? "CYCLE"
            : incoming is null
                ? "ROOT"
                : incoming.Type.ToString();

        string subtitle = incoming is null
            ? $"{mech.Code} · {mech.InputPowerKw:F1} kW · {mech.CalculateInputTorque().NewtonMeters:F1} N·m"
            : $"{mech.Code} · i={incoming.GearRatio:F2}, η={incoming.Efficiency:F2} · {mech.CalculateInputTorque().NewtonMeters:F1} N·m";

        var children = new ObservableCollection<KinematicFlowNode>();
        if (!isCycle && pathVisited.Add(mech.Id))
        {
            foreach (var conn in Project.Connections.Where(c => c.SourceMechanismId == mech.Id))
            {
                if (!byId.TryGetValue(conn.TargetMechanismId, out var target))
                    continue;

                bool childIsCycle = pathVisited.Contains(target.Id);
                children.Add(BuildFlowNode(target, conn, byId, pathVisited, childIsCycle));
            }
            pathVisited.Remove(mech.Id);
        }

        return new KinematicFlowNode(mech.Name, subtitle, badge, isCycle, mech, incoming, children);
    }

    [RelayCommand]
    private void SelectGraphNode(KinematicGraphNode? node)
    {
        if (node is null)
            return;

        SelectedMechanism = node.Mechanism;
    }

    [RelayCommand]
    private void SelectGraphEdge(KinematicGraphEdge? edge)
    {
        if (edge is null)
            return;

        SelectedConnection = edge.Connection;
        SelectedConnectionRow = ConnectionRows.FirstOrDefault(r => r.Connection == edge.Connection);
    }

    [RelayCommand]
    private void PropagateTorques()
    {
        int count = Project.PropagateKinematicTorques();
        ValidateAndCalculate();
        StatusMessage = count > 0
            ? string.Format(Resources.StatusFmt_PropagatedTorques, count)
            : Resources.Status_NoTargetShafts;
    }

    private SubAssembly EnsureSelectedAssembly()
    {
        if (SelectedAssembly is not null)
            return SelectedAssembly;

        if (SelectedMechanism is null)
            AddMechanism();

        if (SelectedMechanism!.Assemblies.Count == 0)
            AddAssembly();
        else
            SelectedAssembly = SelectedMechanism.Assemblies[0];

        return SelectedAssembly!;
    }

    // Shaft steps and features commands
    [RelayCommand]
    private void AddStep()
    {
        if (SelectedShaft is null)
            AddShaft();

        var step = new ShaftStep
        {
            OrderIndex = SelectedShaft!.Steps.Count,
            Name = string.Format(Resources.Fmt_StepName, SelectedShaft.Steps.Count + 1),
            DiameterMm = 40.0,
            LengthMm = 50.0,
            Purpose = StepPurpose.Gear
        };
        SelectedShaft.Steps.Add(step);
        SyncStepsFromShaft(SelectedShaft);
        SelectedStep = step;
        Project.Touch();
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void RemoveStep()
    {
        if (SelectedShaft is null || SelectedStep is null)
            return;

        SelectedShaft.Steps.Remove(SelectedStep);
        SyncStepsFromShaft(SelectedShaft);
        Project.Touch();
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void MoveStepUp()
    {
        if (SelectedShaft is null || SelectedStep is null)
            return;

        int idx = SelectedShaft.Steps.IndexOf(SelectedStep);
        if (idx <= 0) return;

        var step = SelectedStep;
        SelectedShaft.Steps.RemoveAt(idx);
        SelectedShaft.Steps.Insert(idx - 1, step);
        SyncStepsFromShaft(SelectedShaft);
        SelectedStep = step;
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void MoveStepDown()
    {
        if (SelectedShaft is null || SelectedStep is null)
            return;

        int idx = SelectedShaft.Steps.IndexOf(SelectedStep);
        if (idx < 0 || idx >= SelectedShaft.Steps.Count - 1) return;

        var step = SelectedStep;
        SelectedShaft.Steps.RemoveAt(idx);
        SelectedShaft.Steps.Insert(idx + 1, step);
        SyncStepsFromShaft(SelectedShaft);
        SelectedStep = step;
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void AddStandardKeyway()
    {
        if (SelectedStep is null) return;

        var std = EngineeringStandards.FindKeywayForDiameter(SelectedStep.DiameterMm);
        double b = std?.WidthMm ?? 10.0;
        double h = std?.HeightMm ?? 8.0;
        double t1 = std?.ShaftDepthMm ?? 5.0;
        double len = Math.Max(10.0, Math.Round(SelectedStep.LengthMm * 0.7, 1));
        double offset = Math.Max(2.0, Math.Round((SelectedStep.LengthMm - len) / 2.0, 1));

        var kw = new KeywayFeature
        {
            StepId = SelectedStep.Id,
            WidthMm = b,
            HeightMm = h,
            ShaftDepthMm = t1,
            LengthMm = len,
            OffsetFromStepStartMm = offset
        };
        SelectedStep.Features.Add(kw);
        StepFeatures.Add(kw);
        SelectedFeature = kw;
        PreviewRenderTick++;
        ValidateAndCalculate();
        StatusMessage = string.Format(Resources.StatusFmt_AddedKeyway, b, t1, SelectedStep.Name);
    }

    [RelayCommand]
    private void AddChamfer()
    {
        if (SelectedStep is null) return;

        var ch = new ChamferFeature
        {
            StepId = SelectedStep.Id,
            SizeMm = 1.5,
            AngleDegrees = 45.0,
            Side = (Core.Domain.Features.ChamferSide)Core.Domain.ChamferSide.Left
        };
        SelectedStep.Features.Add(ch);
        StepFeatures.Add(ch);
        SelectedFeature = ch;
        PreviewRenderTick++;
        ValidateAndCalculate();
        StatusMessage = string.Format(Resources.StatusFmt_AddedChamfer, SelectedStep.Name);
    }

    [RelayCommand]
    private void AddFillet()
    {
        if (SelectedStep is null) return;

        var fl = new FilletFeature
        {
            StepId = SelectedStep.Id,
            RadiusMm = 1.5,
            Side = FilletSide.RightTransition
        };
        SelectedStep.Features.Add(fl);
        StepFeatures.Add(fl);
        SelectedFeature = fl;
        PreviewRenderTick++;
        ValidateAndCalculate();
        StatusMessage = string.Format(Resources.StatusFmt_AddedFillet, SelectedStep.Name);
    }

    [RelayCommand]
    private void RemoveSelectedFeature()
    {
        if (SelectedStep is null || SelectedFeature is null) return;

        SelectedStep.Features.Remove(SelectedFeature);
        StepFeatures.Remove(SelectedFeature);
        SelectedFeature = StepFeatures.FirstOrDefault();
        PreviewRenderTick++;
        ValidateAndCalculate();
    }

    [RelayCommand]
    private void ValidateAndCalculate()
    {
        if (SelectedShaft is null)
        {
            ValidationIssues = [];
            AnalysisRows = [];
            OnPropertyChanged(nameof(ErrorCount));
            OnPropertyChanged(nameof(WarningCount));
            OnPropertyChanged(nameof(SelectedAssemblyMassKg));
            RefreshBom();
            return;
        }

        PreviewRenderTick++;
        ValidationIssues = new ObservableCollection<ValidationIssue>(_validator.Validate(SelectedShaft, SelectedAssembly));
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(WarningCount));

        try
        {
            var res = new ShaftCalculator(SelectedShaft).Calculate();
            AnalysisRows = new ObservableCollection<SegmentResult>(res.Steps);
            AnalysisSummary = string.Format(
                Resources.Fmt_AnalysisSummary,
                res.RequiredDiameterMm,
                res.AnalyticalMassKg,
                res.Steps.Count(s => s.Passed),
                res.Steps.Count);
            if (SelectedShaft.LastCadResult is null || !SelectedShaft.LastCadResult.IsGenerated)
                CadMassDisplay = string.Format(Resources.Fmt_MassEst, res.AnalyticalMassKg);
            OnPropertyChanged(nameof(SelectedAssemblyMassKg));
            RefreshBom();
        }
        catch (Exception ex)
        {
            AnalysisSummary = ex.Message;
        }
    }

    // CAD generation and download (.SLDPRT)
    [RelayCommand]
    private async Task BuildInSolidWorksAsync()
    {
        if (SelectedShaft is null)
        {
            StatusMessage = Resources.Status_SelectShaftFirst;
            return;
        }

        ValidateAndCalculate();
        if (ErrorCount > 0)
        {
            StatusMessage = string.Format(Resources.StatusFmt_CadBlocked, ErrorCount);
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        Progress = 10;

        var progressReporter = new Progress<string>(msg =>
        {
            StatusMessage = msg;
            Progress = Math.Min(95, Progress + 20);
        });

        try
        {
            var result = await _cadService.BuildShaftAsync(SelectedShaft, progressReporter, _cts.Token);
            if (!result.Success)
            {
                StatusMessage = result.Message;
                return;
            }

            SelectedShaft.UpdateMassFromCad(result.MassKg);
            SelectedShaft.LastCadResult = new CadGenerationSummary
            {
                IsGenerated = true,
                IsFakeCadUsed = result.IsFakeCad,
                SolidWorksVersion = result.CadVersion,
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                RebuildStatus = result.RebuildStatus,
                RebuildLog = string.Join(Environment.NewLine, result.OperationLog),
                MassKg = result.MassKg,
                VolumeMm3 = result.VolumeMm3,
                SurfaceAreaMm2 = result.SurfaceAreaMm2,
                CenterOfMassXMm = result.CenterOfMassXMm,
                AxialMomentOfInertiaKgM2 = result.AxialMomentOfInertiaKgM2,
                PartFileName = result.PartFileName,
                FileSizeBytes = result.PartFileBinary?.LongLength ?? 0,
                PreviewImagePng = result.PreviewImagePng
            };

            _dbStorage.StageCadBinary(SelectedShaft.Id, result.PartFileBinary);
            UpdateCadOutputDisplay(SelectedShaft.LastCadResult);
            OnPropertyChanged(nameof(SelectedAssemblyMassKg));
            RefreshBom();
            RebuildTree();
            StatusMessage = result.Message;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Resources.Status_CadCancelled;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Resources.StatusFmt_CadFailed, ex.Message);
        }
        finally
        {
            IsBusy = false;
            Progress = 100;
        }
    }

    [RelayCommand]
    private async Task DownloadCadPartAsync()
    {
        if (SelectedShaft is null)
            return;

        byte[]? bytes = await _dbStorage.LoadCadPartBinaryAsync(SelectedShaft.Id);
        if (bytes is null || bytes.Length == 0)
        {
            StatusMessage = Resources.Status_NoSldprtPayload;
            return;
        }

        string defaultName = SelectedShaft.LastCadResult?.PartFileName
            ?? string.Format(Resources.Fmt_FallbackSldprtName, SelectedShaft.Name);
        string? target = _fileDialogs.PickSaveFile(Resources.Dialog_CadFilter, defaultName);
        if (target is null)
            return;

        await File.WriteAllBytesAsync(target, bytes);
        StatusMessage = string.Format(Resources.StatusFmt_ExportedCad, target, bytes.Length);
    }

    // Persistence commands (JSON and normalized SQLite)
    [RelayCommand]
    private async Task SaveJsonAsync()
    {
        string? path = _fileDialogs.PickSaveFile(
            Resources.Dialog_JsonSaveFilter,
            Resources.Dialog_JsonDefaultFile);
        if (path is null) return;

        try
        {
            Project.Touch();
            await _fileStorage.SaveAsync(ProjectDto.FromDomain(Project), path);
            StoragePath = path;
            LastSavedDisplay = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            StatusMessage = Resources.Status_JsonSaved;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Resources.StatusFmt_JsonSaveFailed, ex.Message);
        }
    }

    [RelayCommand]
    private async Task LoadJsonAsync()
    {
        string? path = _fileDialogs.PickOpenFile(Resources.Dialog_JsonOpenFilter);
        if (path is null) return;

        try
        {
            var dto = await _fileStorage.LoadAsync(path);
            if (dto is null) return;
            Project = dto.ToDomain();
            StoragePath = path;
            LastSavedDisplay = Project.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            StatusMessage = Resources.Status_JsonLoaded;
        }
        catch (Exception ex)
        {
            StatusMessage = string.Format(Resources.StatusFmt_JsonLoadFailed, ex.Message);
        }
    }

    [RelayCommand]
    private async Task SaveDatabaseAsync()
    {
        if (_isLoadingProject) return;

        _isLoadingProject = true;
        IsBusy = true;
        try
        {
            Project.Touch();
            await _dbStorage.SaveAsync(ProjectDto.FromDomain(Project));
            StoragePath = _dbStorage.Description;
            LastSavedDisplay = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            StatusMessage = Resources.Status_DbSaved;
            await RefreshSavedProjectsAsync();
        }
        catch (Exception ex)
        {
            var details = ex.InnerException?.Message ?? ex.Message;
            StatusMessage = string.Format(Resources.StatusFmt_DbSaveFailed, details);
        }
        finally
        {
            IsBusy = false;
            _isLoadingProject = false;
        }
    }

    [RelayCommand]
    private async Task LoadDatabaseAsync()
    {
        if (_isLoadingProject) return;

        _isLoadingProject = true;
        IsBusy = true;
        try
        {
            var dto = await _dbStorage.LoadAsync();
            if (dto is null)
            {
                StatusMessage = Resources.Status_DbEmpty;
                await RefreshSavedProjectsAsync();
                return;
            }

            Project = dto.ToDomain();
            StoragePath = _dbStorage.Description;
            LastSavedDisplay = Project.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            StatusMessage = string.Format(Resources.StatusFmt_DbLoaded, Project.Name);
            await RefreshSavedProjectsAsync();
        }
        catch (Exception ex)
        {
            var details = ex.InnerException?.Message ?? ex.Message;
            StatusMessage = string.Format(Resources.StatusFmt_DbLoadFailed, details);
        }
        finally
        {
            IsBusy = false;
            _isLoadingProject = false;
        }
    }

    [RelayCommand]
    private async Task RefreshSavedProjectsAsync()
    {
        await _refreshLock.WaitAsync();
        try
        {
            var items = await _dbStorage.ListProjectsAsync();
            SavedProjects = new ObservableCollection<SavedProjectSummary>(items);
            SyncSelectedSavedProject();
        }
        catch (Exception ex)
        {
            var details = ex.InnerException?.Message ?? ex.Message;
            StatusMessage = string.Format(Resources.StatusFmt_DbLoadFailed, details);
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    [RelayCommand]
    private async Task LoadSelectedProjectAsync()
    {
        if (SelectedSavedProject is null)
        {
            await LoadDatabaseAsync();
            return;
        }

        if (_isLoadingProject) return;

        _isLoadingProject = true;
        IsBusy = true;
        try
        {
            var dto = await _dbStorage.LoadProjectAsync(SelectedSavedProject.Id);
            if (dto is null)
            {
                StatusMessage = Resources.Status_DbEmpty;
                await RefreshSavedProjectsAsync();
                return;
            }

            Project = dto.ToDomain();
            StoragePath = _dbStorage.Description;
            LastSavedDisplay = Project.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            StatusMessage = string.Format(Resources.StatusFmt_DbLoaded, Project.Name);
            await RefreshSavedProjectsAsync();
        }
        catch (Exception ex)
        {
            var details = ex.InnerException?.Message ?? ex.Message;
            StatusMessage = string.Format(Resources.StatusFmt_DbLoadFailed, details);
        }
        finally
        {
            IsBusy = false;
            _isLoadingProject = false;
        }
    }

    // Parallel async stress analysis (Task.WhenAll + progress + cancellation)
    [RelayCommand]
    private async Task RunParallelAnalysisAsync()
    {
        var allShafts = Project.Mechanisms
            .SelectMany(m => m.Assemblies)
            .SelectMany(a => a.Parts)
            .OfType<ShaftPart>()
            .ToList();

        if (allShafts.Count == 0)
        {
            StatusMessage = Resources.Status_NoShaftsToAnalyze;
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        Progress = 0;

        var snapshots = allShafts.Select(s => new ShaftCalculationSnapshot(
            s.Id,
            s.Name,
            s.TorqueNm,
            s.BendingMomentNm,
            s.Material.DensityKgPerM3,
            s.Material.AllowableShearStressMpa,
            s.Steps.Select(st => new ShaftStep
            {
                Id = st.Id,
                Name = st.Name,
                DiameterMm = st.DiameterMm,
                LengthMm = st.LengthMm,
                Purpose = st.Purpose
            }).ToArray())).ToArray();

        var prog = new Progress<double>(p => Progress = p);

        try
        {
            var seqReport = await _runner.RunSequentialAsync(snapshots, prog, _cts.Token);
            var parReport = await _runner.RunParallelAsync(snapshots, prog, _cts.Token);

            AnalysisRows = new ObservableCollection<SegmentResult>(parReport.Results);
            StatusMessage = string.Format(
                Resources.StatusFmt_AnalyzedShafts,
                allShafts.Count,
                seqReport.Duration.TotalMilliseconds,
                parReport.Duration.TotalMilliseconds);
        }
        catch (OperationCanceledException)
        {
            StatusMessage = Resources.Status_AnalysisCancelled;
        }
        finally
        {
            IsBusy = false;
            Progress = 100;
        }
    }

    [RelayCommand]
    private void CancelOperation() => _cts?.Cancel();

    // BOM and tree projection (LINQ)
    [RelayCommand]
    private void RefreshBom()
    {
        var rows = from m in Project.Mechanisms
                   from a in m.Assemblies
                   from p in a.Parts
                   select new BomRow(
                       m.Name,
                       a.Name,
                       p.PartNumber,
                       p.Name,
                       p.Kind.ToString(),
                       p.Quantity,
                       p.UnitMassKg,
                       p.TotalMassKg);

        BomRows = new ObservableCollection<BomRow>(
            rows.OrderBy(r => r.Mechanism).ThenBy(r => r.Assembly).ThenBy(r => r.PartNumber));

        var mechRows = Project.Mechanisms.Select(m => new MechanismSummaryRow(
            m.Name,
            m.Code,
            m.Assemblies.Count,
            m.Assemblies.Sum(a => a.Parts.Count),
            m.InputPowerKw,
            m.CalculateInputTorque().NewtonMeters,
            m.TotalMassKg));

        MechanismSummaries = new ObservableCollection<MechanismSummaryRow>(mechRows);
        SelectedMechanismSummary = SelectedMechanism is null
            ? MechanismSummaries.FirstOrDefault()
            : MechanismSummaries.FirstOrDefault(s => s.Code == SelectedMechanism.Code)
              ?? MechanismSummaries.FirstOrDefault();

        RefreshConnectionRows();
    }

    [RelayCommand]
    private void ExportBomCsv()
    {
        string? path = _fileDialogs.PickSaveFile(
            Resources.Dialog_CsvFilter,
            Resources.Dialog_CsvDefaultFile);
        if (path is null) return;

        var lines = new List<string> { Resources.Csv_Header };
        lines.AddRange(BomRows.Select(r => string.Join(',',
            EscapeCsv(r.Mechanism),
            EscapeCsv(r.Assembly),
            EscapeCsv(r.PartNumber),
            EscapeCsv(r.PartName),
            EscapeCsv(r.Kind),
            r.Quantity,
            r.UnitMassKg,
            r.TotalMassKg)));

        File.WriteAllLines(path, lines);
        StatusMessage = string.Format(Resources.StatusFmt_BomExported, path);
    }

    [RelayCommand]
    private async Task DeleteSelectedProjectAsync()
    {
        if (SelectedSavedProject is null)
        {
            StatusMessage = "Select a saved project to delete.";
            return;
        }

        if (_isLoadingProject) return;

        var toDelete = SelectedSavedProject;
        _isLoadingProject = true;
        IsBusy = true;

        try
        {
            bool deleted = await _dbStorage.DeleteProjectAsync(toDelete.Id);
            if (!deleted)
            {
                StatusMessage = $"Project '{toDelete.Name}' was not found in SQLite DB.";
            }
            else
            {
                StatusMessage = $"Deleted project '{toDelete.Name}' from SQLite DB.";
            }

            await RefreshSavedProjectsAsync();
        }
        catch (Exception ex)
        {
            var details = ex.InnerException?.Message ?? ex.Message;
            StatusMessage = string.Format(Resources.StatusFmt_DbSaveFailed, details);
        }
        finally
        {
            IsBusy = false;
            _isLoadingProject = false;
        }
    }

    private static string EscapeCsv(string value)
        => "\"" + value.Replace("\"", "\"\"") + "\"";

    public void SelectNode(ProjectTreeNode node)
    {
        SelectedTreeNode = node;
        var name = ResolveModelName(node.Model);
        if (name is not null)
            EditableName = name;

        switch (node.Model)
        {
            case Mechanism mech:
                SelectedMechanism = mech;
                SelectedAssembly = mech.Assemblies.FirstOrDefault();
                var firstShaft = mech.Assemblies.SelectMany(a => a.Parts).OfType<ShaftPart>().FirstOrDefault();
                if (firstShaft is not null)
                    SelectedShaft = firstShaft;
                break;

            case SubAssembly assembly:
                SelectedAssembly = assembly;
                SelectedMechanism = Project.Mechanisms.FirstOrDefault(m => m.Assemblies.Contains(assembly));
                var nodeShaft = assembly.Parts.OfType<ShaftPart>().FirstOrDefault();
                if (nodeShaft is not null)
                    SelectedShaft = nodeShaft;
                break;

            case ShaftPart shaft:
                SelectedShaft = shaft;
                break;

            case MechanismConnection conn:
                SelectedConnection = conn;
                SelectedConnectionRow = ConnectionRows.FirstOrDefault(r => r.Connection == conn);
                break;
        }
    }

    private void RebuildTree()
    {
        MechanismNodes.Clear();
        string filter = SearchQuery.Trim();

        foreach (var mech in Project.Mechanisms)
        {
            bool mechMatches = string.IsNullOrEmpty(filter) ||
                               mech.Name.Contains(filter, StringComparison.OrdinalIgnoreCase);

            var mechNode = new ProjectTreeNode(
                mech.Name,
                string.Format(Resources.Fmt_MechSubtitle, mech.InputPowerKw, mech.InputRpm, mech.TotalMassKg),
                Resources.Badge_Mech,
                mech);

            foreach (var conn in Project.Connections.Where(c => c.SourceMechanismId == mech.Id))
            {
                var target = Project.Mechanisms.FirstOrDefault(t => t.Id == conn.TargetMechanismId);
                if (target is not null)
                {
                    mechNode.Children.Add(new ProjectTreeNode(
                        string.Format(Resources.Fmt_LinkTitle, target.Name),
                        string.Format(Resources.Fmt_LinkSubtitle, conn.Type, conn.GearRatio, conn.Efficiency),
                        Resources.Badge_Link,
                        conn));
                }
            }

            foreach (var asm in mech.Assemblies)
            {
                var asmNode = new ProjectTreeNode(
                    asm.Name,
                    string.Format(Resources.Fmt_NodeSubtitle, asm.Parts.Count, asm.TotalMassKg),
                    Resources.Badge_Node,
                    asm);

                foreach (var part in asm.Parts)
                {
                    if (!mechMatches &&
                        !asm.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                        !part.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                        !part.PartNumber.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string badge = part.Kind == PartKind.Shaft
                        ? Resources.Badge_Shaft
                        : part.Kind.ToString().ToUpperInvariant();
                    asmNode.Children.Add(new ProjectTreeNode(
                        part.Name,
                        string.Format(Resources.Fmt_PartSubtitle, part.PartNumber, part.Quantity, part.TotalMassKg),
                        badge,
                        part));
                }

                if (asmNode.Children.Count > 0 || mechMatches || string.IsNullOrEmpty(filter))
                    mechNode.Children.Add(asmNode);
            }

            if (mechNode.Children.Count > 0 || mechMatches)
                MechanismNodes.Add(mechNode);
        }
    }
}