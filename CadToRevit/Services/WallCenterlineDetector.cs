using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models;

namespace CadToRevit.Services
{
    public static class WallCenterlineDetector
    {
        private const double EpsilonFeet = 1e-8;

        public static WallDetectResult Detect(
            List<CadSegment> wallSegments,
            WallDetectSettings settings)
        {
            WallDetectResult result = new WallDetectResult();
            if (wallSegments == null || wallSegments.Count == 0)
            {
                return result;
            }

            WallDetectSettings effectiveSettings = settings ?? new WallDetectSettings();
            List<SegmentInfo> infos = wallSegments
                .Where(IsValidSegment)
                .Select((x, i) => CreateSegmentInfo(x, i))
                .ToList();

            result.InputWallSegmentCount = infos.Count;
            result.DirectionGroupCount = infos
                .Select(x => BuildDirectionGroupKey(x.Direction))
                .Distinct()
                .Count();

            List<PairCandidate> candidates = new List<PairCandidate>();
            double cosTol = Math.Cos(DegreeToRadian(effectiveSettings.ParallelAngleTolDeg));

            for (int i = 0; i < infos.Count; i++)
            {
                for (int j = i + 1; j < infos.Count; j++)
                {
                    result.PairCandidateCount++;
                    SegmentInfo a = infos[i];
                    SegmentInfo b = infos[j];

                    double dot = Math.Abs(Dot2D(a.Direction, b.Direction));
                    if (dot < cosTol)
                    {
                        continue;
                    }

                    result.PassedParallelCount++;

                    double signedDistanceFeet = SignedDistanceFeet(a, b);
                    double thicknessFeet = Math.Abs(signedDistanceFeet);
                    if (Math.Abs(thicknessFeet - effectiveSettings.TargetThicknessFt) > effectiveSettings.ThicknessTolFt)
                    {
                        continue;
                    }

                    result.PassedThicknessCount++;

                    double overlapFeet;
                    double overlapStartFeet;
                    double overlapEndFeet;
                    ComputeOverlapFeet(a, b, out overlapFeet, out overlapStartFeet, out overlapEndFeet);
                    if (overlapFeet < effectiveSettings.MinOverlapFt)
                    {
                        continue;
                    }

                    result.PassedOverlapCount++;

                    Line centerLine = BuildCenterLine(a, signedDistanceFeet, overlapStartFeet, overlapEndFeet);
                    if (centerLine == null)
                    {
                        continue;
                    }

                    candidates.Add(new PairCandidate
                    {
                        A = a,
                        B = b,
                        ThicknessMm = ToMm(thicknessFeet),
                        OverlapMm = ToMm(overlapFeet),
                        CenterLine = centerLine
                    });
                }
            }

            HashSet<int> used = new HashSet<int>();
            foreach (PairCandidate candidate in candidates.OrderByDescending(x => x.OverlapMm))
            {
                int idA = candidate.A.Index;
                int idB = candidate.B.Index;
                if (used.Contains(idA) || used.Contains(idB))
                {
                    continue;
                }

                used.Add(idA);
                used.Add(idB);
                result.Centerlines.Add(new WallCenterlineCandidate
                {
                    CenterLine = candidate.CenterLine,
                    ThicknessMm = candidate.ThicknessMm,
                    SideA = candidate.A.Source,
                    SideB = candidate.B.Source,
                    OverlapLengthMm = candidate.OverlapMm
                });
            }

            result.UnmatchedWallSegmentCount = infos.Count - used.Count;
            return result;
        }

        private static bool IsValidSegment(CadSegment segment)
        {
            if (segment == null || segment.P0 == null || segment.P1 == null)
            {
                return false;
            }

            return segment.P0.DistanceTo(segment.P1) > EpsilonFeet;
        }

        private static SegmentInfo CreateSegmentInfo(CadSegment segment, int index)
        {
            XYZ p0 = segment.P0;
            XYZ p1 = segment.P1;
            if (IsGreater(p0, p1))
            {
                XYZ temp = p0;
                p0 = p1;
                p1 = temp;
            }

            XYZ direction = Normalize2D(p1 - p0);
            if (direction.X < 0 || (Math.Abs(direction.X) <= EpsilonFeet && direction.Y < 0))
            {
                direction = new XYZ(-direction.X, -direction.Y, 0);
            }

            return new SegmentInfo
            {
                Index = index,
                Source = segment,
                P0 = p0,
                P1 = p1,
                Direction = direction
            };
        }

        private static string BuildDirectionGroupKey(XYZ direction)
        {
            double angle = Math.Atan2(direction.Y, direction.X);
            double bucket = Math.Round(angle / DegreeToRadian(5.0));
            return bucket.ToString("F0");
        }

        private static double SignedDistanceFeet(SegmentInfo a, SegmentInfo b)
        {
            XYZ normal = new XYZ(-a.Direction.Y, a.Direction.X, 0);
            XYZ delta = b.P0 - a.P0;
            return Dot2D(delta, normal);
        }

        private static void ComputeOverlapFeet(
            SegmentInfo a,
            SegmentInfo b,
            out double overlapFeet,
            out double overlapStartFeet,
            out double overlapEndFeet)
        {
            XYZ u = a.Direction;
            double a0 = Dot2D(a.P0, u);
            double a1 = Dot2D(a.P1, u);
            if (a0 > a1)
            {
                Swap(ref a0, ref a1);
            }

            double b0 = Dot2D(b.P0, u);
            double b1 = Dot2D(b.P1, u);
            if (b0 > b1)
            {
                Swap(ref b0, ref b1);
            }

            overlapStartFeet = Math.Max(a0, b0);
            overlapEndFeet = Math.Min(a1, b1);
            overlapFeet = Math.Max(0.0, overlapEndFeet - overlapStartFeet);
        }

        private static Line BuildCenterLine(
            SegmentInfo a,
            double signedDistanceFeet,
            double overlapStartFeet,
            double overlapEndFeet)
        {
            XYZ u = a.Direction;
            XYZ n = new XYZ(-u.Y, u.X, 0);
            XYZ offset = n.Multiply(signedDistanceFeet / 2.0);

            XYZ c0 = PointOnLineByProjection(a.P0, u, overlapStartFeet).Add(offset);
            XYZ c1 = PointOnLineByProjection(a.P0, u, overlapEndFeet).Add(offset);
            if (c0.DistanceTo(c1) <= EpsilonFeet)
            {
                return null;
            }

            return Line.CreateBound(c0, c1);
        }

        private static XYZ PointOnLineByProjection(XYZ anchor, XYZ direction, double projectionScalar)
        {
            double anchorProjection = Dot2D(anchor, direction);
            double delta = projectionScalar - anchorProjection;
            return anchor.Add(direction.Multiply(delta));
        }

        private static double ToMm(double feet)
        {
            return UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters);
        }

        private static double Dot2D(XYZ a, XYZ b)
        {
            return (a.X * b.X) + (a.Y * b.Y);
        }

        private static XYZ Normalize2D(XYZ vector)
        {
            double length = Math.Sqrt((vector.X * vector.X) + (vector.Y * vector.Y));
            if (length <= EpsilonFeet)
            {
                return new XYZ(1, 0, 0);
            }

            return new XYZ(vector.X / length, vector.Y / length, 0);
        }

        private static bool IsGreater(XYZ a, XYZ b)
        {
            if (a.X > b.X + EpsilonFeet)
            {
                return true;
            }

            if (Math.Abs(a.X - b.X) <= EpsilonFeet && a.Y > b.Y + EpsilonFeet)
            {
                return true;
            }

            return false;
        }

        private static double DegreeToRadian(double degree)
        {
            return degree * Math.PI / 180.0;
        }

        private static void Swap(ref double a, ref double b)
        {
            double tmp = a;
            a = b;
            b = tmp;
        }

        private class SegmentInfo
        {
            public int Index { get; set; }

            public CadSegment Source { get; set; }

            public XYZ P0 { get; set; }

            public XYZ P1 { get; set; }

            public XYZ Direction { get; set; }
        }

        private class PairCandidate
        {
            public SegmentInfo A { get; set; }

            public SegmentInfo B { get; set; }

            public Line CenterLine { get; set; }

            public double ThicknessMm { get; set; }

            public double OverlapMm { get; set; }
        }
    }
}
