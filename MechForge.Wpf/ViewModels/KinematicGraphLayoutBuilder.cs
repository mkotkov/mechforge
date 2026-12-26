using MechForge.Core.Domain;
using System.Windows;
using System.Windows.Media;

namespace MechForge.Wpf.ViewModels;

public sealed record KinematicGraphNode(
    Guid Id,
    string Code,
    string Name,
    string PowerText,
    string TorqueText,
    double X,
    double Y,
    double Width,
    double Height,
    bool IsCycle,
    Mechanism Mechanism);

public sealed record KinematicGraphEdge(
    string Label,
    string Params,
    string PathData,
    PointCollection ArrowHeadPoints,
    double LabelX,
    double LabelY,
    bool IsCycle,
    MechanismConnection Connection);

public sealed record KinematicGraphLayout(
    IReadOnlyList<KinematicGraphNode> Nodes,
    IReadOnlyList<KinematicGraphEdge> Edges,
    double CanvasWidth,
    double CanvasHeight);

public static class KinematicGraphLayoutBuilder
{
    private const double CardWidth = 190;
    private const double CardHeight = 82;
    private const double HorizontalGap = 110;
    private const double VerticalGap = 40;
    private const double Padding = 30;

    public static KinematicGraphLayout Build(
        IReadOnlyList<Mechanism> mechanisms,
        IReadOnlyList<MechanismConnection> connections)
    {
        if (mechanisms.Count == 0)
            return new KinematicGraphLayout([], [], 400, 180);

        var byId = mechanisms.ToDictionary(m => m.Id);
        var incomingTargets = connections.Select(c => c.TargetMechanismId).ToHashSet();

        // 1. Assign topological columns (levels) via BFS from roots
        var levelById = new Dictionary<Guid, int>();
        var roots = mechanisms.Where(m => !incomingTargets.Contains(m.Id)).ToList();
        if (roots.Count == 0)
            roots.Add(mechanisms[0]);

        var queue = new Queue<(Guid Id, int Level)>();
        foreach (var root in roots)
        {
            levelById[root.Id] = 0;
            queue.Enqueue((root.Id, 0));
        }

        while (queue.Count > 0)
        {
            var (currentId, level) = queue.Dequeue();
            foreach (var conn in connections.Where(c => c.SourceMechanismId == currentId))
            {
                if (!byId.ContainsKey(conn.TargetMechanismId))
                    continue;

                int nextLevel = level + 1;
                if (!levelById.TryGetValue(conn.TargetMechanismId, out int existingLevel))
                {
                    levelById[conn.TargetMechanismId] = nextLevel;
                    queue.Enqueue((conn.TargetMechanismId, nextLevel));
                }
                else if (nextLevel > existingLevel && nextLevel < mechanisms.Count)
                {
                    levelById[conn.TargetMechanismId] = nextLevel;
                    queue.Enqueue((conn.TargetMechanismId, nextLevel));
                }
            }
        }

        // Ensure disconnected mechanisms are placed too
        foreach (var m in mechanisms)
        {
            levelById.TryAdd(m.Id, 0);
        }

        // 2. Group nodes by column (level) and assign X, Y coordinates
        var columns = mechanisms
            .GroupBy(m => levelById[m.Id])
            .OrderBy(g => g.Key)
            .ToList();

        int maxRowsInAnyColumn = columns.Max(g => g.Count());
        double totalHeight = Padding * 2 + maxRowsInAnyColumn * CardHeight + Math.Max(0, maxRowsInAnyColumn - 1) * VerticalGap;
        double totalWidth = Padding * 2 + columns.Count * CardWidth + Math.Max(0, columns.Count - 1) * HorizontalGap;

        var nodes = new List<KinematicGraphNode>();
        var nodeById = new Dictionary<Guid, KinematicGraphNode>();
        var cycleNodeIds = new HashSet<Guid>();

        // Detect back-edges (cycles)
        var cycleConnections = new HashSet<MechanismConnection>();
        foreach (var conn in connections)
        {
            if (levelById.TryGetValue(conn.SourceMechanismId, out int srcLvl) &&
                levelById.TryGetValue(conn.TargetMechanismId, out int tgtLvl) &&
                tgtLvl <= srcLvl)
            {
                cycleConnections.Add(conn);
                cycleNodeIds.Add(conn.SourceMechanismId);
                cycleNodeIds.Add(conn.TargetMechanismId);
            }
        }

        foreach (var col in columns)
        {
            int colIndex = col.Key;
            var items = col.ToList();
            double colHeight = items.Count * CardHeight + Math.Max(0, items.Count - 1) * VerticalGap;
            double startY = (totalHeight - colHeight) / 2.0;
            double x = Padding + colIndex * (CardWidth + HorizontalGap);

            for (int rowIndex = 0; rowIndex < items.Count; rowIndex++)
            {
                var mech = items[rowIndex];
                double y = startY + rowIndex * (CardHeight + VerticalGap);

                var node = new KinematicGraphNode(
                    mech.Id,
                    mech.Code,
                    mech.Name,
                    $"{mech.InputPowerKw:F1} kW",
                    $"{mech.CalculateInputTorque().NewtonMeters:F1} N·m",
                    x,
                    y,
                    CardWidth,
                    CardHeight,
                    cycleNodeIds.Contains(mech.Id),
                    mech);

                nodes.Add(node);
                nodeById[mech.Id] = node;
            }
        }

        // 3. Build curved Bezier edges + arrowheads
        var edges = new List<KinematicGraphEdge>();
        foreach (var conn in connections)
        {
            if (!nodeById.TryGetValue(conn.SourceMechanismId, out var src) ||
                !nodeById.TryGetValue(conn.TargetMechanismId, out var tgt))
            {
                continue;
            }

            bool isCycle = cycleConnections.Contains(conn);
            string label = conn.Type.ToString();
            string paramsText = $"i={conn.GearRatio:F2} · η={conn.Efficiency:F2}";

            double x1 = src.X + src.Width;
            double y1 = src.Y + src.Height / 2.0;
            double x2 = tgt.X;
            double y2 = tgt.Y + tgt.Height / 2.0;

            string pathData;
            PointCollection arrowPoints;
            double labelX;
            double labelY;

            if (!isCycle)
            {
                double dx = Math.Max(45, (x2 - x1) * 0.5);
                pathData = FormattableString.Invariant($"M {x1:F1},{y1:F1} C {x1 + dx:F1},{y1:F1} {x2 - dx:F1},{y2:F1} {x2:F1},{y2:F1}");

                arrowPoints = new PointCollection
                {
                    new Point(x2, y2),
                    new Point(x2 - 9, y2 - 4.5),
                    new Point(x2 - 9, y2 + 4.5)
                };

                labelX = (x1 + x2) / 2.0 - 44;
                labelY = (y1 + y2) / 2.0 - 20;
            }
            else
            {
                // Draw back-edge underneath the nodes
                double startX = src.X + src.Width / 2.0;
                double startY = src.Y + src.Height;
                double endX = tgt.X + tgt.Width / 2.0;
                double endY = tgt.Y + tgt.Height;
                double dropY = Math.Max(startY, endY) + 46;

                pathData = FormattableString.Invariant($"M {startX:F1},{startY:F1} C {startX:F1},{dropY:F1} {endX:F1},{dropY:F1} {endX:F1},{endY:F1}");

                arrowPoints = new PointCollection
                {
                    new Point(endX, endY),
                    new Point(endX - 4.5, endY + 9),
                    new Point(endX + 4.5, endY + 9)
                };

                labelX = (startX + endX) / 2.0 - 44;
                labelY = dropY - 22;
                totalHeight = Math.Max(totalHeight, dropY + 28);
            }

            edges.Add(new KinematicGraphEdge(
                label,
                paramsText,
                pathData,
                arrowPoints,
                labelX,
                labelY,
                isCycle,
                conn));
        }

        return new KinematicGraphLayout(nodes, edges, totalWidth, totalHeight);
    }
}