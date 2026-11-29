using System.Collections.ObjectModel;
using MechForge.Core.Domain;

namespace MechForge.Wpf.Controls;

public sealed class ProjectTreeNode(string title, string subtitle, string badge, object? model = null)
{
    public string Title { get; set; } = title;
    public string Subtitle { get; set; } = subtitle;
    public string Badge { get; set; } = badge;
    public object? Model { get; } = model;
    public ObservableCollection<ProjectTreeNode> Children { get; } = [];
}

public static class EnumLists
{
    public static Array StepPurposes => Enum.GetValues(typeof(StepPurpose));
    public static Array ConnectionTypes => Enum.GetValues(typeof(ConnectionType));
    public static Array ChamferSides => Enum.GetValues(typeof(ChamferSide));
    public static Array FilletSides => Enum.GetValues(typeof(FilletSide));
}
