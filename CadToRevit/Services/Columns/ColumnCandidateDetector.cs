using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace CadToRevit.Services.Columns
{
    public static class ColumnCandidateDetector
    {
        private const double MmPerFt = 304.8;

        private const double ClusterTolMm = 300.0;
        private const double MinColSizeMm = 150.0;
        private const double MaxColSizeMm = 1500.0;
        private const int MinGroupSegments = 4;

        public static List<ColumnCandidate> DetectByRawLayer(IReadOnlyList<CadSegment> segments, string rawLayerName)
        {
            List<CadSegment> source = (segments ?? new List<CadSegment>())
                .Where(x => x != null &&
                            !string.IsNullOrWhiteSpace(x.RawLayerName) &&
                            string.Equals(x.RawLayerName, rawLayerName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (source.Count == 0)
            {
                return new List<ColumnCandidate>();
            }

            double clusterTolFt = ClusterTolMm / MmPerFt;
            double minColSizeFt = MinColSizeMm / MmPerFt;
            double maxColSizeFt = MaxColSizeMm / MmPerFt;

            List<List<CadSegment>> groups = ClusterByMidpoint(source, clusterTolFt);
            List<ColumnCandidate> candidates = new List<ColumnCandidate>();
            foreach (List<CadSegment> group in groups)
            {
                if (group == null || group.Count < MinGroupSegments)
                {
                    continue;
                }

                double minX = double.MaxValue;
                double minY = double.MaxValue;
                double maxX = double.MinValue;
                double maxY = double.MinValue;
                foreach (CadSegment segment in group)
                {
                    UpdateBounds(segment.P0, ref minX, ref minY, ref maxX, ref maxY);
                    UpdateBounds(segment.P1, ref minX, ref minY, ref maxX, ref maxY);
                }

                double widthFt = maxX - minX;
                double depthFt = maxY - minY;
                if (widthFt < minColSizeFt || widthFt > maxColSizeFt || depthFt < minColSizeFt || depthFt > maxColSizeFt)
                {
                    continue;
                }

                candidates.Add(new ColumnCandidate
                {
                    Center = new XYZ((minX + maxX) * 0.5, (minY + maxY) * 0.5, 0),
                    WidthFt = widthFt,
                    DepthFt = depthFt,
                    SegmentCount = group.Count
                });
            }

            return candidates;
        }

        private static List<List<CadSegment>> ClusterByMidpoint(List<CadSegment> segments, double tolFt)
        {
            List<List<CadSegment>> groups = new List<List<CadSegment>>();
            bool[] used = new bool[segments.Count];
            for (int i = 0; i < segments.Count; i++)
            {
                if (used[i])
                {
                    continue;
                }

                List<CadSegment> group = new List<CadSegment>();
                Queue<int> queue = new Queue<int>();
                queue.Enqueue(i);
                used[i] = true;
                while (queue.Count > 0)
                {
                    int index = queue.Dequeue();
                    CadSegment current = segments[index];
                    group.Add(current);
                    XYZ currentMid = Midpoint(current);
                    for (int j = 0; j < segments.Count; j++)
                    {
                        if (used[j])
                        {
                            continue;
                        }

                        XYZ otherMid = Midpoint(segments[j]);
                        if (currentMid.DistanceTo(otherMid) <= tolFt)
                        {
                            used[j] = true;
                            queue.Enqueue(j);
                        }
                    }
                }

                groups.Add(group);
            }

            return groups;
        }

        private static XYZ Midpoint(CadSegment segment)
        {
            return new XYZ(
                (segment.P0.X + segment.P1.X) * 0.5,
                (segment.P0.Y + segment.P1.Y) * 0.5,
                (segment.P0.Z + segment.P1.Z) * 0.5);
        }

        private static void UpdateBounds(XYZ p, ref double minX, ref double minY, ref double maxX, ref double maxY)
        {
            if (p.X < minX)
            {
                minX = p.X;
            }

            if (p.Y < minY)
            {
                minY = p.Y;
            }

            if (p.X > maxX)
            {
                maxX = p.X;
            }

            if (p.Y > maxY)
            {
                maxY = p.Y;
            }
        }
    }
}
