using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models;
using CadToRevit.Models.Mapping;
using CadToRevit.Services.Config;
using CadToRevit.Services.Diagnostics;
using CadToRevit.Services.Topology;

namespace CadToRevit.Services
{
    public static class WallRecognitionEngine
    {
        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers)
        {
            return RecognizeWalls(segments, selectedRawLayers, null);
        }

        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers,
            AdvancedSettingsRow rowSettings)
        {
            return RecognizeWalls(segments, selectedRawLayers, rowSettings, null);
        }

        public static WallRecognitionResult RecognizeWalls(
            List<CadSegment> segments,
            ISet<string> selectedRawLayers,
            AdvancedSettingsRow rowSettings,
            double? expectedWidthMm)
        {
            if (selectedRawLayers == null || selectedRawLayers.Count == 0)
            {
                return RecognizeWalls(segments);
            }

            List<CadSegment> filtered = segments == null
                ? new List<CadSegment>()
                : segments.Where(s => s != null &&
                                      !s.IsArc &&
                                      !string.IsNullOrWhiteSpace(s.RawLayerName) &&
                                      selectedRawLayers.Contains(s.RawLayerName))
                          .ToList();

            List<string> rawLayerCounts = filtered
                .GroupBy(s => s.RawLayerName)
                .Select(g => new { Name = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .Select(x => x.Name + ":" + x.Count)
                .ToList();
            DiagnosticRecorder.AppendDebug(
                "[WallRecognize] SelectedLayers=" + string.Join(",", selectedRawLayers) +
                ", SegmentCount=" + filtered.Count +
                ", RawLayerNameCounts=" + string.Join(", ", rawLayerCounts));

            return RecognizeFromWallSegments(filtered, rowSettings, expectedWidthMm, selectedRawLayers);
        }

        public static WallRecognitionResult RecognizeWalls(List<CadSegment> segments)
        {
            WallRecognitionResult result = new WallRecognitionResult();
            if (segments == null)
            {
                return result;
            }

            List<CadSegment> wallSegments = segments
                .Where(x => !x.IsArc)
                .Where(x => string.Equals(x.SemanticLayer, "WALL", StringComparison.OrdinalIgnoreCase))
                .Where(IsValidLineSegment)
                .ToList();
            return RecognizeFromWallSegments(wallSegments, null, null, null);
        }

        private static WallRecognitionResult RecognizeFromWallSegments(
            List<CadSegment> wallSegments,
            AdvancedSettingsRow rowSettings,
            double? expectedWidthMm,
            ISet<string> selectedRawLayers)
        {
            WallRecognitionResult result = new WallRecognitionResult();
            WallRecognitionConfig cfg = WallRecognitionConfigProvider.Load();
            WallRecognitionConfigDerived cfgFt = WallRecognitionConfigProvider.LoadDerived(selectedRawLayers);
            ApplyRowOverrides(cfgFt, rowSettings);
            ApplyJunctureOverrides(cfgFt, rowSettings != null ? rowSettings.Juncture : null);
            wallSegments = (wallSegments ?? new List<CadSegment>())
                .Where(IsValidLineSegment)
                .ToList();
            result.TotalWallSegments = wallSegments.Count;
            if (wallSegments.Count == 0)
            {
                return result;
            }

            double targetThicknessMm = expectedWidthMm.HasValue && expectedWidthMm.Value > 0
                ? expectedWidthMm.Value
                : cfg.DefaultSingleWallThicknessMm;

            WallDetectSettings s1 = new WallDetectSettings
            {
                TargetThicknessFt = MmToFt(targetThicknessMm),
                ThicknessTolFt = cfgFt.WallThicknessTolFt,
                ParallelAngleTolDeg = cfgFt.ParallelAngleTolDeg,
                MinOverlapFt = cfgFt.MinWallLengthFt * 0.2
            };
            WallDetectResult stage1 = WallCenterlineDetector.Detect(wallSegments, s1);
            result.TypeADoubleLineWalls = stage1.Centerlines.Count;

            HashSet<int> usedSegmentIds = new HashSet<int>();
            foreach (WallCenterlineCandidate c in stage1.Centerlines)
            {
                if (c.SideA != null)
                {
                    usedSegmentIds.Add(c.SideA.SegmentId);
                }

                if (c.SideB != null)
                {
                    usedSegmentIds.Add(c.SideB.SegmentId);
                }
            }

            List<WallCenterlineCandidate> stage2 = BuildSingleLineCandidates(
                wallSegments,
                usedSegmentIds,
                cfgFt.MinWallLengthFt,
                targetThicknessMm);
            int filteredByMinLength = wallSegments.Count(s =>
                s != null &&
                !usedSegmentIds.Contains(s.SegmentId) &&
                s.P0 != null &&
                s.P1 != null &&
                s.P0.DistanceTo(s.P1) < cfgFt.MinWallLengthFt);
            result.TypeBSingleLineWalls = stage2.Count;
            DiagnosticRecorder.AppendDebug(
                "[WallRecognize] Stage1DoubleLine=" + result.TypeADoubleLineWalls +
                ", Stage2SingleLine=" + result.TypeBSingleLineWalls +
                ", FilteredByMinLength=" + filteredByMinLength +
                ", TargetThicknessMm=" + targetThicknessMm.ToString("F2") +
                ", TolMm=" + cfg.WallThicknessTolMm.ToString("F2"));

            List<WallCenterlineCandidate> all = new List<WallCenterlineCandidate>();
            all.AddRange(stage1.Centerlines);
            all.AddRange(stage2);

            List<WallCenterlineCandidate> merged = MergeCenterlines(all, cfgFt.EndpointMergeTolFt, cfgFt.ParallelAngleTolDeg, cfg.WallThicknessTolMm);
            WallTopologyRefineResult refined = WallTopologyRefiner.Refine(merged, cfgFt);
            result.MergedWalls = merged.Count;
            result.RefinedWalls = refined.Centerlines.Count;
            result.ClusteredEndpointCount = refined.ClusteredEndpointCount;
            result.ExtendedEndpointCount = refined.ExtendedEndpointCount;
            result.DuplicateRemovedCount = refined.DuplicateRemovedCount;
            result.OffAxisSnappedCount = refined.OffAxisSnappedCount;
            result.CollinearMergedCount = refined.CollinearMergedCount;
            result.Centerlines = refined.Centerlines;
            DiagnosticRecorder.AppendDebug(
                "[WallStats] Merged=" + result.MergedWalls +
                ", Refined=" + result.RefinedWalls +
                ", Clustered=" + result.ClusteredEndpointCount +
                ", ExtendedTotal=" + result.ExtendedEndpointCount +
                ", CollinearMerged=" + result.CollinearMergedCount +
                ", DuplicateRemoved=" + result.DuplicateRemovedCount);
            return result;
        }

        private static void ApplyJunctureOverrides(
            WallRecognitionConfigDerived cfgFt,
            JunctureSettings juncture)
        {
            if (cfgFt == null || juncture == null)
            {
                return;
            }

            double ignoreSmall = MmToFt(juncture.IgnoreSmallerThanMm);
            double minWidth = MmToFt(juncture.MinJunctureWidthMm);
            double ignoreLarge = MmToFt(juncture.IgnoreLargerThanMm);
            double maxWidth = MmToFt(juncture.MaxJunctureWidthMm);

            if (ignoreSmall > 0)
            {
                cfgFt.TopologyIgnoreSmallerThanFt = ignoreSmall;
            }

            if (minWidth > 0)
            {
                cfgFt.TopologyMinJunctureWidthFt = minWidth;
                cfgFt.TopologyEndpointClusterTolFt = minWidth;
            }

            if (ignoreLarge > 0)
            {
                cfgFt.TopologyIgnoreLargerThanFt = ignoreLarge;
            }

            if (maxWidth > 0)
            {
                cfgFt.TopologyMaxJunctureWidthFt = maxWidth;
                cfgFt.TopologyExtendSearchTolFt = maxWidth;
            }
        }

        private static void ApplyRowOverrides(
            WallRecognitionConfigDerived cfgFt,
            AdvancedSettingsRow rowSettings)
        {
            if (cfgFt == null || rowSettings == null || !rowSettings.EnableLayerOverride)
            {
                return;
            }

            if (rowSettings.WallMinWallLengthMm.HasValue && rowSettings.WallMinWallLengthMm.Value > 0)
            {
                cfgFt.MinWallLengthFt = MmToFt(rowSettings.WallMinWallLengthMm.Value);
            }

            if (rowSettings.WallThicknessTolMm.HasValue && rowSettings.WallThicknessTolMm.Value > 0)
            {
                cfgFt.WallThicknessTolFt = MmToFt(rowSettings.WallThicknessTolMm.Value);
            }

            if (rowSettings.WallMaxWallThicknessMm.HasValue && rowSettings.WallMaxWallThicknessMm.Value > 0)
            {
                cfgFt.MaxWallThicknessFt = MmToFt(rowSettings.WallMaxWallThicknessMm.Value);
            }

            if (rowSettings.WallDefaultSingleWallThicknessMm.HasValue && rowSettings.WallDefaultSingleWallThicknessMm.Value > 0)
            {
                cfgFt.DefaultSingleWallThicknessFt = MmToFt(rowSettings.WallDefaultSingleWallThicknessMm.Value);
            }

            if (rowSettings.WallParallelAngleTolDeg.HasValue && rowSettings.WallParallelAngleTolDeg.Value > 0)
            {
                cfgFt.ParallelAngleTolDeg = rowSettings.WallParallelAngleTolDeg.Value;
            }

            if (rowSettings.WallEndpointMergeTolMm.HasValue && rowSettings.WallEndpointMergeTolMm.Value > 0)
            {
                cfgFt.EndpointMergeTolFt = MmToFt(rowSettings.WallEndpointMergeTolMm.Value);
            }

            if (rowSettings.WallArcThicknessTolMm.HasValue && rowSettings.WallArcThicknessTolMm.Value > 0)
            {
                cfgFt.ArcThicknessTolFt = MmToFt(rowSettings.WallArcThicknessTolMm.Value);
            }

            if (rowSettings.WallEndpointClusterTolMm.HasValue && rowSettings.WallEndpointClusterTolMm.Value > 0)
            {
                cfgFt.TopologyEndpointClusterTolFt = MmToFt(rowSettings.WallEndpointClusterTolMm.Value);
            }

            if (rowSettings.WallExtendSearchTolMm.HasValue && rowSettings.WallExtendSearchTolMm.Value > 0)
            {
                cfgFt.TopologyExtendSearchTolFt = MmToFt(rowSettings.WallExtendSearchTolMm.Value);
            }

            if (rowSettings.WallDuplicateTolMm.HasValue && rowSettings.WallDuplicateTolMm.Value > 0)
            {
                cfgFt.TopologyDuplicateTolFt = MmToFt(rowSettings.WallDuplicateTolMm.Value);
            }

            if (rowSettings.WallAngleSnapDeg.HasValue && rowSettings.WallAngleSnapDeg.Value > 0)
            {
                cfgFt.TopologyAngleSnapDeg = rowSettings.WallAngleSnapDeg.Value;
            }

            if (rowSettings.WallEnableOrthogonalSnap.HasValue)
            {
                cfgFt.EnableTopologyOrthogonalSnap = rowSettings.WallEnableOrthogonalSnap.Value;
            }

            if (rowSettings.WallEnableExtendToIntersection.HasValue)
            {
                cfgFt.EnableTopologyExtendToIntersection = rowSettings.WallEnableExtendToIntersection.Value;
            }

            if (rowSettings.WallEnableEndpointClustering.HasValue)
            {
                cfgFt.EnableTopologyEndpointClustering = rowSettings.WallEnableEndpointClustering.Value;
            }

            if (rowSettings.WallEnableDuplicateRemoval.HasValue)
            {
                cfgFt.EnableTopologyDuplicateRemoval = rowSettings.WallEnableDuplicateRemoval.Value;
            }

            if (rowSettings.WallEnableExtendCollinear.HasValue)
            {
                cfgFt.EnableTopologyExtendCollinear = rowSettings.WallEnableExtendCollinear.Value;
            }

            if (rowSettings.WallExtendCollinearTolMm.HasValue && rowSettings.WallExtendCollinearTolMm.Value > 0)
            {
                cfgFt.TopologyExtendCollinearTolFt = MmToFt(rowSettings.WallExtendCollinearTolMm.Value);
            }

            if (rowSettings.WallCollinearOffsetTolMm.HasValue && rowSettings.WallCollinearOffsetTolMm.Value > 0)
            {
                cfgFt.TopologyCollinearOffsetTolFt = MmToFt(rowSettings.WallCollinearOffsetTolMm.Value);
            }

            if (rowSettings.WallExtendProjectionTolMm.HasValue && rowSettings.WallExtendProjectionTolMm.Value > 0)
            {
                cfgFt.TopologyExtendProjectionTolFt = MmToFt(rowSettings.WallExtendProjectionTolMm.Value);
            }

            if (rowSettings.WallUseDirectionalClustering.HasValue)
            {
                cfgFt.TopologyUseDirectionalClustering = rowSettings.WallUseDirectionalClustering.Value;
            }
        }

        private static double MmToFt(double mm)
        {
            return mm > 0 ? mm / 304.8 : 0.0;
        }

        private static bool IsValidLineSegment(CadSegment s)
        {
            if (s == null || s.P0 == null || s.P1 == null)
            {
                return false;
            }

            return s.P0.DistanceTo(s.P1) > 1e-6;
        }

        private static List<WallCenterlineCandidate> BuildSingleLineCandidates(
            List<CadSegment> wallSegments,
            HashSet<int> usedSegmentIds,
            double minWallLengthFt,
            double defaultThicknessMm)
        {
            List<WallCenterlineCandidate> result = new List<WallCenterlineCandidate>();
            foreach (CadSegment s in wallSegments)
            {
                if (usedSegmentIds.Contains(s.SegmentId))
                {
                    continue;
                }

                double lenFt = s.P0.DistanceTo(s.P1);
                if (lenFt < minWallLengthFt)
                {
                    continue;
                }

                result.Add(new WallCenterlineCandidate
                {
                    CenterLine = Line.CreateBound(s.P0, s.P1),
                    ThicknessMm = defaultThicknessMm,
                    SideA = s,
                    SideB = null,
                    OverlapLengthMm = UnitUtils.ConvertFromInternalUnits(lenFt, UnitTypeId.Millimeters)
                });
            }

            return result;
        }

        private static List<WallCenterlineCandidate> MergeCenterlines(
            List<WallCenterlineCandidate> input,
            double endpointTolFeet,
            double parallelAngleTolDeg,
            double thicknessTolMm)
        {
            if (input == null || input.Count == 0)
            {
                return new List<WallCenterlineCandidate>();
            }

            double cosTol = Math.Cos(parallelAngleTolDeg * Math.PI / 180.0);

            List<WallCenterlineCandidate> work = input
                .Where(x => x.CenterLine != null && x.CenterLine.Length > 1e-6)
                .Select(x => new WallCenterlineCandidate
                {
                    CenterLine = x.CenterLine,
                    ThicknessMm = x.ThicknessMm,
                    SideA = x.SideA,
                    SideB = x.SideB,
                    OverlapLengthMm = x.OverlapLengthMm
                })
                .ToList();

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < work.Count; i++)
                {
                    for (int j = i + 1; j < work.Count; j++)
                    {
                        Line a = work[i].CenterLine;
                        Line b = work[j].CenterLine;
                        XYZ da = Normalize(a.Direction);
                        XYZ db = Normalize(b.Direction);
                        if (Math.Abs(Dot(da, db)) < cosTol)
                        {
                            continue;
                        }

                        if (!IsCollinear2D(a, b, endpointTolFeet))
                        {
                            continue;
                        }

                        if (!HasEndpointTouch(a, b, endpointTolFeet))
                        {
                            continue;
                        }

                        Line merged = MergeTwoLines2D(a, b);
                        if (merged == null)
                        {
                            continue;
                        }

                        work[i].CenterLine = merged;
                        work[i].ThicknessMm = MergeThickness(work[i].ThicknessMm, work[j].ThicknessMm, a.Length, b.Length, thicknessTolMm);
                        work[i].OverlapLengthMm += work[j].OverlapLengthMm;
                        work.RemoveAt(j);
                        changed = true;
                        goto NextRound;
                    }
                }

            NextRound:
                ;
            }

            return work;
        }

        private static double MergeThickness(double aMm, double bMm, double lenAFt, double lenBFt, double tolMm)
        {
            if (Math.Abs(aMm - bMm) <= tolMm)
            {
                return (aMm + bMm) * 0.5;
            }

            return lenAFt >= lenBFt ? aMm : bMm;
        }

        private static bool HasEndpointTouch(Line a, Line b, double tol)
        {
            XYZ[] pa = { a.GetEndPoint(0), a.GetEndPoint(1) };
            XYZ[] pb = { b.GetEndPoint(0), b.GetEndPoint(1) };
            foreach (XYZ p in pa)
            {
                foreach (XYZ q in pb)
                {
                    if (p.DistanceTo(q) <= tol)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsCollinear2D(Line a, Line b, double tol)
        {
            XYZ ap0 = a.GetEndPoint(0);
            XYZ ap1 = a.GetEndPoint(1);
            XYZ bp0 = b.GetEndPoint(0);
            XYZ da = Normalize(ap1 - ap0);
            XYZ n = new XYZ(-da.Y, da.X, 0);
            double dist = Math.Abs(Dot(bp0 - ap0, n));
            return dist <= tol;
        }

        private static Line MergeTwoLines2D(Line a, Line b)
        {
            XYZ p0 = a.GetEndPoint(0);
            XYZ p1 = a.GetEndPoint(1);
            XYZ u = Normalize(p1 - p0);
            XYZ[] pts = { a.GetEndPoint(0), a.GetEndPoint(1), b.GetEndPoint(0), b.GetEndPoint(1) };
            double minS = double.MaxValue;
            double maxS = double.MinValue;
            foreach (XYZ p in pts)
            {
                double s = Dot(p, u);
                if (s < minS)
                {
                    minS = s;
                }

                if (s > maxS)
                {
                    maxS = s;
                }
            }

            XYZ c0 = PointAtProjection(p0, u, minS);
            XYZ c1 = PointAtProjection(p0, u, maxS);
            if (c0.DistanceTo(c1) <= 1e-6)
            {
                return null;
            }

            return Line.CreateBound(c0, c1);
        }

        private static XYZ PointAtProjection(XYZ anchor, XYZ u, double targetProj)
        {
            double anchorProj = Dot(anchor, u);
            double d = targetProj - anchorProj;
            return anchor + u.Multiply(d);
        }

        private static XYZ Normalize(XYZ v)
        {
            double len = Math.Sqrt((v.X * v.X) + (v.Y * v.Y) + (v.Z * v.Z));
            if (len < 1e-9)
            {
                return new XYZ(1, 0, 0);
            }

            return new XYZ(v.X / len, v.Y / len, v.Z / len);
        }

        private static double Dot(XYZ a, XYZ b)
        {
            return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
        }
    }
}
