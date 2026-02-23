using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models;

namespace CadToRevit.Services.Rules
{
    public class ArcDoorRule : IDoorCandidateRule
    {
        public string Name => "R3";

        public IEnumerable<DoorCandidate> GenerateCandidates(List<CadSegment> doorSegments, DoorDetectSettings settings)
        {
            List<DoorCandidate> result = new List<DoorCandidate>();
            if (doorSegments == null || settings == null)
            {
                return result;
            }

            List<CadSegment> arcs = doorSegments.Where(x => x != null && x.IsArc).ToList();
            List<CadSegment> lines = doorSegments.Where(x => x != null && !x.IsArc).ToList();

            double minSweep = DegToRad(settings.ArcMinSweepDeg);
            double maxSweep = DegToRad(settings.ArcMaxSweepDeg);
            double minRadiusFt = MmToFt(settings.ArcMinRadiusMm);
            double maxRadiusFt = MmToFt(settings.ArcMaxRadiusMm);
            double snapTolFt = MmToFt(settings.ArcEndpointSnapTolMm);
            double hingeTolFt = MmToFt(settings.ArcHingeTolMm);
            double leafLenMinMm = settings.ArcLeafLineMinLengthMm;
            double leafLenMaxMm = settings.ArcLeafLineMaxLengthMm;

            foreach (CadSegment arc in arcs)
            {
                if (arc.RadiusFeet < minRadiusFt || arc.RadiusFeet > maxRadiusFt)
                {
                    continue;
                }

                if (arc.SweepAngleRad < minSweep || arc.SweepAngleRad > maxSweep)
                {
                    continue;
                }

                XYZ hinge = arc.Center;
                XYZ arcMid = arc.MidPoint ?? Mid(arc.P0, arc.P1);
                List<CadSegment> nearStart = FindNearLines(lines, arc.P0, snapTolFt);
                List<CadSegment> nearEnd = FindNearLines(lines, arc.P1, snapTolFt);
                CadSegment startLine;
                CadSegment endLine;
                XYZ wallDirHint;
                bool hasWallDirHint = TryResolveWallDirFromPair(
                    nearStart,
                    nearEnd,
                    settings,
                    out startLine,
                    out endLine,
                    out wallDirHint);

                CadSegment leafLine = FindBestLeafLine(lines, arc, hingeTolFt, leafLenMinMm, leafLenMaxMm);
                XYZ leafHinge = null;
                XYZ leafLatch = null;
                XYZ openingCenter = null;
                double widthMm = 0.0;
                string widthSource = string.Empty;

                if (leafLine != null)
                {
                    ResolveLeafEndpoints(leafLine, hinge, out leafHinge, out leafLatch);
                    if (leafHinge != null && leafLatch != null)
                    {
                        widthMm = FtToMm(leafHinge.DistanceTo(leafLatch));
                        widthSource = "Leaf";
                    }
                }

                if (widthMm <= 1e-6)
                {
                    widthMm = FtToMm(arc.RadiusFeet);
                    widthSource = "ArcRadiusFallback";
                }

                if (hasWallDirHint && hinge != null && widthMm > 1e-6)
                {
                    double sign = ResolveSign(hinge, arcMid, wallDirHint);
                    double halfFt = MmToFt(widthMm * 0.5);
                    openingCenter = hinge + wallDirHint.Multiply(sign * halfFt);
                }

                XYZ center = openingCenter ?? arcMid;
                DoorCandidate candidate = new DoorCandidate
                {
                    CenterPoint = center,
                    WidthMm = widthMm,
                    RuleSource = Name,
                    SegmentIds = BuildSegmentIds(arc, leafLine, startLine, endLine),
                    ArcRadiusMm = FtToMm(arc.RadiusFeet),
                    ArcSweepDeg = RadToDeg(arc.SweepAngleRad),
                    HingePoint = hinge,
                    LeafHinge = leafHinge,
                    LeafLatch = leafLatch,
                    OpeningCenterPoint = openingCenter,
                    LeafLineSegmentId = leafLine == null ? 0 : leafLine.SegmentId,
                    ArcMidPoint = arcMid,
                    WallDirHint = wallDirHint,
                    WidthSource = widthSource
                };
                result.Add(candidate);
            }

            return result;
        }

        private static bool TryResolveWallDirFromPair(
            List<CadSegment> nearStart,
            List<CadSegment> nearEnd,
            DoorDetectSettings settings,
            out CadSegment startLine,
            out CadSegment endLine,
            out XYZ wallDirHint)
        {
            wallDirHint = null;
            bool ok = TryFindBestEndpointPair(nearStart, nearEnd, settings, out startLine, out endLine);
            if (!ok || startLine == null)
            {
                return false;
            }

            wallDirHint = Normalize2D(startLine.P1 - startLine.P0);
            return wallDirHint != null;
        }

        private static bool TryFindBestEndpointPair(
            List<CadSegment> nearStart,
            List<CadSegment> nearEnd,
            DoorDetectSettings settings,
            out CadSegment startLine,
            out CadSegment endLine)
        {
            startLine = null;
            endLine = null;
            double bestScore = double.MaxValue;
            double parallelTol = settings.ArcPairLineParallelTolDeg;

            foreach (CadSegment a in nearStart)
            {
                foreach (CadSegment b in nearEnd)
                {
                    if (!IsLengthInRange(a, settings) || !IsLengthInRange(b, settings))
                    {
                        continue;
                    }

                    double angle = AngleDeg(a, b);
                    double parallelDelta = Math.Min(Math.Abs(angle), Math.Abs(180.0 - angle));
                    if (parallelDelta > parallelTol)
                    {
                        continue;
                    }

                    double score = parallelDelta;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        startLine = a;
                        endLine = b;
                    }
                }
            }

            return startLine != null && endLine != null;
        }

        private static double ResolveSign(XYZ hinge, XYZ arcMid, XYZ wallDir)
        {
            if (hinge == null || arcMid == null || wallDir == null)
            {
                return 1.0;
            }

            double dot = (arcMid - hinge).DotProduct(wallDir);
            if (Math.Abs(dot) < 1e-9)
            {
                return 1.0;
            }

            return dot >= 0.0 ? 1.0 : -1.0;
        }

        private static bool IsLengthInRange(CadSegment line, DoorDetectSettings settings)
        {
            if (line == null || line.IsArc || line.P0 == null || line.P1 == null)
            {
                return false;
            }

            double lenMm = FtToMm(line.P0.DistanceTo(line.P1));
            return lenMm >= settings.SegmentLengthMinMm && lenMm <= settings.SegmentLengthMaxMm;
        }

        private static double AngleDeg(CadSegment a, CadSegment b)
        {
            XYZ da = a.P1 - a.P0;
            XYZ db = b.P1 - b.P0;
            if (da.GetLength() < 1e-9 || db.GetLength() < 1e-9)
            {
                return 180.0;
            }

            XYZ va = da.Normalize();
            XYZ vb = db.Normalize();
            double dot = Clamp(va.DotProduct(vb), -1.0, 1.0);
            return RadToDeg(Math.Acos(dot));
        }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static List<CadSegment> FindNearLines(List<CadSegment> lines, XYZ point, double tolFt)
        {
            List<CadSegment> result = new List<CadSegment>();
            foreach (CadSegment line in lines)
            {
                double d0 = line.P0.DistanceTo(point);
                double d1 = line.P1.DistanceTo(point);
                if (Math.Min(d0, d1) <= tolFt)
                {
                    result.Add(line);
                }
            }

            return result;
        }

        private static CadSegment FindBestLeafLine(
            List<CadSegment> lines,
            CadSegment arc,
            double hingeTolFt,
            double minLenMm,
            double maxLenMm)
        {
            if (lines == null || arc == null || arc.Center == null)
            {
                return null;
            }

            CadSegment best = null;
            double bestScore = double.MaxValue;
            foreach (CadSegment line in lines)
            {
                if (line == null || line.IsArc || line.P0 == null || line.P1 == null)
                {
                    continue;
                }

                double lenMm = FtToMm(line.P0.DistanceTo(line.P1));
                if (lenMm < minLenMm || lenMm > maxLenMm)
                {
                    continue;
                }

                double d0 = line.P0.DistanceTo(arc.Center);
                double d1 = line.P1.DistanceTo(arc.Center);
                double hingeDist = Math.Min(d0, d1);
                if (hingeDist > hingeTolFt)
                {
                    continue;
                }

                double midpointPenalty = Mid(line.P0, line.P1).DistanceTo(arc.MidPoint ?? Mid(arc.P0, arc.P1));
                double score = hingeDist + (0.2 * midpointPenalty);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = line;
                }
            }

            return best;
        }

        private static void ResolveLeafEndpoints(CadSegment line, XYZ hinge, out XYZ leafHinge, out XYZ leafLatch)
        {
            leafHinge = null;
            leafLatch = null;
            if (line == null || line.P0 == null || line.P1 == null || hinge == null)
            {
                return;
            }

            double d0 = line.P0.DistanceTo(hinge);
            double d1 = line.P1.DistanceTo(hinge);
            if (d0 <= d1)
            {
                leafHinge = line.P0;
                leafLatch = line.P1;
            }
            else
            {
                leafHinge = line.P1;
                leafLatch = line.P0;
            }
        }

        private static XYZ Normalize2D(XYZ v)
        {
            if (v == null)
            {
                return null;
            }

            double len = Math.Sqrt((v.X * v.X) + (v.Y * v.Y));
            if (len < 1e-9)
            {
                return null;
            }

            return new XYZ(v.X / len, v.Y / len, 0);
        }

        private static IList<int> BuildSegmentIds(CadSegment arc, CadSegment leaf, CadSegment startLine, CadSegment endLine)
        {
            return new[] { arc }
                .Concat(leaf == null ? new List<CadSegment>() : new List<CadSegment> { leaf })
                .Concat(startLine == null ? new List<CadSegment>() : new List<CadSegment> { startLine })
                .Concat(endLine == null ? new List<CadSegment>() : new List<CadSegment> { endLine })
                .Where(x => x != null)
                .Select(x => x.SegmentId)
                .Distinct()
                .ToList();
        }

        private static XYZ Mid(XYZ a, XYZ b)
        {
            return new XYZ((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5, (a.Z + b.Z) * 0.5);
        }

        private static double MmToFt(double mm)
        {
            return mm / 304.8;
        }

        private static double FtToMm(double ft)
        {
            return UnitUtils.ConvertFromInternalUnits(ft, UnitTypeId.Millimeters);
        }

        private static double DegToRad(double deg)
        {
            return deg * Math.PI / 180.0;
        }

        private static double RadToDeg(double rad)
        {
            return rad * 180.0 / Math.PI;
        }
    }
}
