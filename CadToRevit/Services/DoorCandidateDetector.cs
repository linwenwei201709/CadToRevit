using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CadToRevit.Models;
using CadToRevit.Services.Rules;

namespace CadToRevit.Services
{
    public static class DoorCandidateDetector
    {
        public static DoorDetectResult Detect(
            Document doc,
            ImportInstance importInstance,
            DoorDetectSettings settings)
        {
            DoorDetectSettings effective = settings ?? new DoorDetectSettings();
            if (doc == null || importInstance == null)
            {
                return new DoorDetectResult();
            }

            HashSet<string> rawLayerFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DOOR" };
            List<CadSegment> doorSegments = BuildDoorSegments(doc, importInstance, rawLayerFilter, null);
            return DetectCore(doc, importInstance, effective, doorSegments);
        }

        public static DoorDetectResult DetectByRawLayer(
            Document doc,
            ImportInstance importInstance,
            DoorDetectSettings settings,
            string rawLayerName)
        {
            DoorDetectSettings effective = settings ?? new DoorDetectSettings();
            if (doc == null || importInstance == null)
            {
                return new DoorDetectResult();
            }

            HashSet<string> rawLayerFilter = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DOOR" };
            if (!string.IsNullOrWhiteSpace(rawLayerName))
            {
                rawLayerFilter.Add(rawLayerName);
            }

            List<CadSegment> doorSegments = BuildDoorSegments(doc, importInstance, rawLayerFilter, rawLayerName);
            return DetectCore(doc, importInstance, effective, doorSegments);
        }

        public static DoorDetectResult DetectByRawLayerFromSegments(
            IList<CadSegment> segments,
            DoorDetectSettings settings,
            string rawLayerName)
        {
            return DetectByRawLayerFromSegments(segments, settings, rawLayerName, null);
        }

        public static DoorDetectResult DetectByRawLayerFromSegments(
            IList<CadSegment> segments,
            DoorDetectSettings settings,
            string rawLayerName,
            IList<Wall> hostWalls)
        {
            DoorDetectSettings effective = settings ?? new DoorDetectSettings();
            List<CadSegment> doorSegments = (segments ?? new List<CadSegment>())
                .Where(x => x != null &&
                            !string.IsNullOrWhiteSpace(x.RawLayerName) &&
                            string.Equals(x.RawLayerName, rawLayerName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            DoorDetectResult result = new DoorDetectResult();
            result.DoorSegmentsTotal = doorSegments.Count;
            result.ArcSegmentsTotal = doorSegments.Count(x => x.IsArc);
            if (doorSegments.Count == 0)
            {
                return result;
            }

            List<DoorCandidate> rawCandidates = new List<DoorCandidate>();
            List<IDoorCandidateRule> rules = BuildRulesForDoorLayer(doorSegments, result);

            foreach (IDoorCandidateRule rule in rules)
            {
                List<DoorCandidate> byRule = rule.GenerateCandidates(doorSegments, effective).ToList();
                if (string.Equals(rule.Name, "R1", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule1Count = byRule.Count;
                }
                else if (string.Equals(rule.Name, "R2", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule2Count = byRule.Count;
                }
                else if (string.Equals(rule.Name, "R3", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule3Count = byRule.Count;
                }

                rawCandidates.AddRange(byRule);
            }

            List<DoorCandidate> merged = MergeCandidates(rawCandidates, effective);
            List<WallHostLine> wallHosts = GetWallHosts(hostWalls);
            foreach (DoorCandidate candidate in merged)
            {
                if (wallHosts.Count > 0)
                {
                    MatchToWall(candidate, wallHosts, new List<WallCenterlineCandidate>(), effective);
                }
            }

            merged = PruneCandidates(merged, effective);
            int id = 1;
            foreach (DoorCandidate candidate in merged)
            {
                candidate.CandidateId = id++;
                CountWidthRange(result, candidate.WidthMm);
            }

            result.Candidates = merged;
            result.MergedCandidateCount = merged.Count;
            result.MatchedCount = merged.Count(x => x.MatchedWallId != null || x.MatchedWall != null);
            result.UnmatchedCount = merged.Count - result.MatchedCount;
            return result;
        }

        private static DoorDetectResult DetectCore(
            Document doc,
            ImportInstance importInstance,
            DoorDetectSettings settings,
            List<CadSegment> doorSegments)
        {
            DoorDetectResult result = new DoorDetectResult();
            result.DoorSegmentsTotal = doorSegments.Count;
            result.ArcSegmentsTotal = doorSegments.Count(x => x != null && x.IsArc);
            if (doorSegments.Count == 0)
            {
                return result;
            }

            List<DoorCandidate> rawCandidates = new List<DoorCandidate>();
            List<IDoorCandidateRule> rules = BuildRulesForDoorLayer(doorSegments, result);

            foreach (IDoorCandidateRule rule in rules)
            {
                List<DoorCandidate> byRule = rule.GenerateCandidates(doorSegments, settings).ToList();
                if (string.Equals(rule.Name, "R1", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule1Count = byRule.Count;
                }
                else if (string.Equals(rule.Name, "R2", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule2Count = byRule.Count;
                }
                else if (string.Equals(rule.Name, "R3", StringComparison.OrdinalIgnoreCase))
                {
                    result.Rule3Count = byRule.Count;
                }

                rawCandidates.AddRange(byRule);
            }

            List<DoorCandidate> merged = MergeCandidates(rawCandidates, settings);
            result.MergedCandidateCount = merged.Count;

            List<WallHostLine> wallHosts = GetWallHosts(doc);
            List<WallCenterlineCandidate> fallbackCenterlines = GetWallCenterlineFallback(doc, importInstance);

            foreach (DoorCandidate candidate in merged)
            {
                MatchToWall(candidate, wallHosts, fallbackCenterlines, settings);
            }

            merged = PruneCandidates(merged, settings);
            int id = 1;
            foreach (DoorCandidate candidate in merged)
            {
                candidate.CandidateId = id++;
                CountWidthRange(result, candidate.WidthMm);
            }

            result.Candidates = merged;
            result.MatchedCount = merged.Count(x => x.MatchedWallId != null || x.MatchedWall != null);
            result.UnmatchedCount = merged.Count - result.MatchedCount;
            return result;
        }

        private static List<CadSegment> BuildDoorSegments(
            Document doc,
            ImportInstance importInstance,
            ISet<string> rawLayerFilter,
            string selectedRawLayer)
        {
            CadSegmentBuildResult build = CadSegmentBuilder.BuildSegments(doc, importInstance, rawLayerFilter);
            IEnumerable<CadSegment> all = build.Segments ?? new List<CadSegment>();

            if (!string.IsNullOrWhiteSpace(selectedRawLayer))
            {
                return all.Where(x => x != null &&
                                      !string.IsNullOrWhiteSpace(x.RawLayerName) &&
                                      string.Equals(x.RawLayerName, selectedRawLayer, StringComparison.OrdinalIgnoreCase))
                          .ToList();
            }

            return all.Where(x => x != null &&
                                  (string.Equals(x.SemanticLayer, "DOOR", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(x.NormalizedLayer, "DOOR", StringComparison.OrdinalIgnoreCase) ||
                                   (!string.IsNullOrWhiteSpace(x.RawLayerName) && x.RawLayerName.IndexOf("DOOR", StringComparison.OrdinalIgnoreCase) >= 0)))
                      .ToList();
        }

        private static List<IDoorCandidateRule> BuildRulesForDoorLayer(
            List<CadSegment> doorSegments,
            DoorDetectResult result)
        {
            int arcCount = (doorSegments ?? new List<CadSegment>()).Count(x => x != null && x.IsArc);
            if (result != null)
            {
                result.ArcCountOnDoorLayer = arcCount;
            }

            List<IDoorCandidateRule> rules = new List<IDoorCandidateRule>
            {
                new ArcDoorRule()
            };

            if (arcCount == 0)
            {
                rules.Add(new ParallelPairDoorRule());
                rules.Add(new SingleSegmentDoorRule());
            }

            if (result != null)
            {
                result.EnabledRules = rules.Select(x => x.Name).ToList();
            }

            return rules;
        }

        private static List<DoorCandidate> MergeCandidates(List<DoorCandidate> raw, DoorDetectSettings settings)
        {
            List<DoorCandidate> merged = new List<DoorCandidate>();
            double centerTolFeet = UnitUtils.ConvertToInternalUnits(settings.MergeCenterTolMm, UnitTypeId.Millimeters);
            foreach (DoorCandidate current in raw)
            {
                DoorCandidate existing = merged.FirstOrDefault(x =>
                    x.CenterPoint != null &&
                    current.CenterPoint != null &&
                    x.CenterPoint.DistanceTo(current.CenterPoint) <= centerTolFeet &&
                    Math.Abs(x.WidthMm - current.WidthMm) <= settings.MergeWidthTolMm);
                if (existing == null)
                {
                    merged.Add(CloneCandidate(current));
                    continue;
                }

                existing.SegmentIds = existing.SegmentIds
                    .Union(current.SegmentIds ?? new List<int>())
                    .ToList();
                if (Prefer(current, existing))
                {
                    existing.RuleSource = current.RuleSource;
                    existing.WidthMm = current.WidthMm;
                    existing.CenterPoint = current.CenterPoint;
                    existing.ArcRadiusMm = current.ArcRadiusMm;
                    existing.ArcSweepDeg = current.ArcSweepDeg;
                    existing.HingePoint = current.HingePoint;
                    existing.LeafHinge = current.LeafHinge;
                    existing.LeafLatch = current.LeafLatch;
                    existing.OpeningCenterPoint = current.OpeningCenterPoint;
                    existing.LeafLineSegmentId = current.LeafLineSegmentId;
                    existing.ArcMidPoint = current.ArcMidPoint;
                    existing.WallDirHint = current.WallDirHint;
                    existing.WidthSource = current.WidthSource;
                }
            }

            return merged;
        }

        private static bool Prefer(DoorCandidate a, DoorCandidate b)
        {
            return Rank(a.RuleSource) > Rank(b.RuleSource);
        }

        private static int Rank(string rule)
        {
            if (string.Equals(rule, "R3", StringComparison.OrdinalIgnoreCase)) return 3;
            if (string.Equals(rule, "R1", StringComparison.OrdinalIgnoreCase)) return 2;
            return 1;
        }

        private static DoorCandidate CloneCandidate(DoorCandidate source)
        {
            return new DoorCandidate
            {
                CenterPoint = source.CenterPoint,
                WidthMm = source.WidthMm,
                RuleSource = source.RuleSource,
                SegmentIds = (source.SegmentIds ?? new List<int>()).ToList(),
                ArcRadiusMm = source.ArcRadiusMm,
                ArcSweepDeg = source.ArcSweepDeg,
                HingePoint = source.HingePoint,
                LeafHinge = source.LeafHinge,
                LeafLatch = source.LeafLatch,
                OpeningCenterPoint = source.OpeningCenterPoint,
                LeafLineSegmentId = source.LeafLineSegmentId,
                ArcMidPoint = source.ArcMidPoint,
                WallDirHint = source.WallDirHint,
                WidthSource = source.WidthSource
            };
        }

        private static void MatchToWall(
            DoorCandidate candidate,
            List<WallHostLine> walls,
            List<WallCenterlineCandidate> fallbackCenterlines,
            DoorDetectSettings settings)
        {
            candidate.UnmatchedReason = "No host wall matched.";
            XYZ matchPoint = ResolveMatchPoint(candidate);
            if (matchPoint == null)
            {
                candidate.UnmatchedReason = "Candidate center is null.";
                return;
            }

            MatchHit hit = FindBestWallHit(matchPoint, walls, settings.WallMatchDistTolMm);
            if (hit != null)
            {
                candidate.MatchedWallId = hit.WallId;
                candidate.DistToWallMm = hit.DistMm;
                candidate.ProjectedPointOnWall = hit.ProjectedPoint;
                candidate.UnmatchedReason = null;
                return;
            }

            MatchHit fallback = FindBestCenterlineHit(matchPoint, fallbackCenterlines, settings.WallMatchDistTolMm);
            if (fallback != null)
            {
                candidate.MatchedWall = fallback.Centerline;
                candidate.DistToWallMm = fallback.DistMm;
                candidate.ProjectedPointOnWall = fallback.ProjectedPoint;
                candidate.UnmatchedReason = null;
                return;
            }

            candidate.UnmatchedReason = "Distance or projection out of tolerance.";
        }

        private static XYZ ResolveMatchPoint(DoorCandidate candidate)
        {
            if (candidate == null)
            {
                return null;
            }

            if (string.Equals(candidate.RuleSource, "R3", StringComparison.OrdinalIgnoreCase))
            {
                return candidate.HingePoint ?? candidate.ArcMidPoint ?? candidate.CenterPoint;
            }

            return candidate.OpeningCenterPoint ?? candidate.CenterPoint;
        }

        private static List<DoorCandidate> PruneCandidates(List<DoorCandidate> candidates, DoorDetectSettings settings)
        {
            DoorDetectSettings effective = settings ?? new DoorDetectSettings();
            List<DoorCandidate> ordered = (candidates ?? new List<DoorCandidate>())
                .Where(x => x != null)
                .OrderByDescending(x => CandidateQualityScore(x))
                .ToList();
            List<DoorCandidate> kept = new List<DoorCandidate>();

            foreach (DoorCandidate current in ordered)
            {
                bool skip = false;
                foreach (DoorCandidate existing in kept)
                {
                    if (!IsSameWall(current, existing))
                    {
                        continue;
                    }

                    XYZ pa = ResolveCandidatePoint(current);
                    XYZ pb = ResolveCandidatePoint(existing);
                    if (pa == null || pb == null)
                    {
                        continue;
                    }

                    double distanceMm = UnitUtils.ConvertFromInternalUnits(pa.DistanceTo(pb), UnitTypeId.Millimeters);
                    double tolMm = Math.Max(ResolveClusterTolMm(current, effective), ResolveClusterTolMm(existing, effective));
                    bool near = distanceMm <= tolMm;
                    bool shareSegments = HasSharedSegments(current, existing);
                    bool currentIsR3 = IsR3(current);
                    bool existingIsR3 = IsR3(existing);

                    if (effective.PreferR3OverOthers && !currentIsR3 && existingIsR3 && near)
                    {
                        skip = true;
                        break;
                    }

                    if (currentIsR3 && existingIsR3 && (shareSegments || near))
                    {
                        skip = true;
                        break;
                    }

                    if (shareSegments && near)
                    {
                        skip = true;
                        break;
                    }
                }

                if (!skip)
                {
                    kept.Add(current);
                }
            }

            return kept;
        }

        private static bool IsSameWall(DoorCandidate a, DoorCandidate b)
        {
            if (a == null || b == null || a.MatchedWallId == null || b.MatchedWallId == null)
            {
                return false;
            }

            return a.MatchedWallId.IntegerValue == b.MatchedWallId.IntegerValue;
        }

        private static XYZ ResolveCandidatePoint(DoorCandidate candidate)
        {
            if (candidate == null)
            {
                return null;
            }

            return candidate.ProjectedPointOnWall ?? candidate.OpeningCenterPoint ?? candidate.CenterPoint ?? candidate.HingePoint;
        }

        private static double ResolveClusterTolMm(DoorCandidate candidate, DoorDetectSettings settings)
        {
            double width = candidate?.WidthMm ?? 0.0;
            if (width <= 1e-6)
            {
                width = 600.0;
            }

            double byWidth = width * settings.DoorClusterTolFactor;
            return Math.Max(settings.DoorClusterTolMinMm, Math.Min(byWidth, settings.DoorClusterTolMaxMm));
        }

        private static bool HasSharedSegments(DoorCandidate a, DoorCandidate b)
        {
            if (a?.SegmentIds == null || b?.SegmentIds == null || a.SegmentIds.Count == 0 || b.SegmentIds.Count == 0)
            {
                return false;
            }

            HashSet<int> set = new HashSet<int>(a.SegmentIds);
            return b.SegmentIds.Any(set.Contains);
        }

        private static bool IsR3(DoorCandidate candidate)
        {
            return candidate != null && string.Equals(candidate.RuleSource, "R3", StringComparison.OrdinalIgnoreCase);
        }

        private static int CandidateQualityScore(DoorCandidate candidate)
        {
            if (candidate == null)
            {
                return 0;
            }

            int score = 0;
            if (IsR3(candidate)) score += 100;
            else if (string.Equals(candidate.RuleSource, "R1", StringComparison.OrdinalIgnoreCase)) score += 60;
            else if (string.Equals(candidate.RuleSource, "R2", StringComparison.OrdinalIgnoreCase)) score += 40;

            if (candidate.WallDirHint != null) score += 30;
            if (candidate.OpeningCenterPoint != null) score += 20;
            if (candidate.HingePoint != null) score += 10;
            if (candidate.MatchedWallId != null) score += 10;
            return score;
        }

        private static MatchHit FindBestWallHit(XYZ point, List<WallHostLine> walls, double tolMm)
        {
            if (walls == null || walls.Count == 0)
            {
                return null;
            }

            MatchHit best = null;
            foreach (WallHostLine wall in walls)
            {
                ProjectionData p = ProjectPointToLineSegment(point, wall.Line);
                if (!p.IsInsideSegment)
                {
                    continue;
                }

                double distMm = UnitUtils.ConvertFromInternalUnits(p.DistanceFeet, UnitTypeId.Millimeters);
                if (distMm > tolMm)
                {
                    continue;
                }

                if (best == null || distMm < best.DistMm)
                {
                    best = new MatchHit
                    {
                        DistMm = distMm,
                        ProjectedPoint = p.ProjectedPoint,
                        WallId = wall.WallId
                    };
                }
            }

            return best;
        }

        private static MatchHit FindBestCenterlineHit(XYZ point, List<WallCenterlineCandidate> centerlines, double tolMm)
        {
            if (centerlines == null || centerlines.Count == 0)
            {
                return null;
            }

            MatchHit best = null;
            foreach (WallCenterlineCandidate c in centerlines)
            {
                if (c == null || c.CenterLine == null)
                {
                    continue;
                }

                ProjectionData p = ProjectPointToLineSegment(point, c.CenterLine);
                if (!p.IsInsideSegment)
                {
                    continue;
                }

                double distMm = UnitUtils.ConvertFromInternalUnits(p.DistanceFeet, UnitTypeId.Millimeters);
                if (distMm > tolMm)
                {
                    continue;
                }

                if (best == null || distMm < best.DistMm)
                {
                    best = new MatchHit
                    {
                        DistMm = distMm,
                        ProjectedPoint = p.ProjectedPoint,
                        Centerline = c
                    };
                }
            }

            return best;
        }

        private static ProjectionData ProjectPointToLineSegment(XYZ point, Line line)
        {
            XYZ a = line.GetEndPoint(0);
            XYZ b = line.GetEndPoint(1);
            XYZ ab = b - a;
            double len2 = (ab.X * ab.X) + (ab.Y * ab.Y) + (ab.Z * ab.Z);
            if (len2 < 1e-12)
            {
                return new ProjectionData
                {
                    IsInsideSegment = false,
                    DistanceFeet = point.DistanceTo(a),
                    ProjectedPoint = a
                };
            }

            double t = Dot(point - a, ab) / len2;
            XYZ projected = a + ab.Multiply(t);
            double tol = 0.02;
            bool inside = t >= -tol && t <= 1.0 + tol;
            double dist = point.DistanceTo(projected);

            return new ProjectionData
            {
                IsInsideSegment = inside,
                ProjectedPoint = projected,
                DistanceFeet = dist
            };
        }

        private static double Dot(XYZ a, XYZ b)
        {
            return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
        }

        private static List<WallHostLine> GetWallHosts(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Wall))
                .Cast<Wall>()
                .Select(x => new
                {
                    Wall = x,
                    LocationCurve = x.Location as LocationCurve
                })
                .Where(x => x.LocationCurve != null && x.LocationCurve.Curve is Line)
                .Select(x => new WallHostLine
                {
                    WallId = x.Wall.Id,
                    Line = (Line)x.LocationCurve.Curve
                })
                .ToList();
        }

        private static List<WallHostLine> GetWallHosts(IList<Wall> hostWalls)
        {
            return (hostWalls ?? new List<Wall>())
                .Where(x => x != null)
                .Select(x => new
                {
                    Wall = x,
                    LocationCurve = x.Location as LocationCurve
                })
                .Where(x => x.LocationCurve != null && x.LocationCurve.Curve is Line)
                .Select(x => new WallHostLine
                {
                    WallId = x.Wall.Id,
                    Line = (Line)x.LocationCurve.Curve
                })
                .ToList();
        }

        private static List<WallCenterlineCandidate> GetWallCenterlineFallback(Document doc, ImportInstance importInstance)
        {
            HashSet<string> filter = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WALL" };
            CadSegmentBuildResult wallBuild = CadSegmentBuilder.BuildSegments(doc, importInstance, filter);
            List<CadSegment> wallSegments = wallBuild.Segments
                .Where(x => !x.IsArc && string.Equals(x.SemanticLayer, "WALL", StringComparison.OrdinalIgnoreCase))
                .ToList();
            return WallCenterlineDetector.Detect(wallSegments, new WallDetectSettings()).Centerlines;
        }

        private static void CountWidthRange(DoorDetectResult result, double widthMm)
        {
            if (widthMm >= 650.0 && widthMm < 800.0)
            {
                result.WidthRange650To800++;
                return;
            }

            if (widthMm >= 800.0 && widthMm < 1000.0)
            {
                result.WidthRange800To1000++;
                return;
            }

            if (widthMm >= 1000.0 && widthMm <= 1200.0)
            {
                result.WidthRange1000To1200++;
            }
        }

        private class WallHostLine
        {
            public ElementId WallId { get; set; }

            public Line Line { get; set; }
        }

        private class ProjectionData
        {
            public bool IsInsideSegment { get; set; }

            public double DistanceFeet { get; set; }

            public XYZ ProjectedPoint { get; set; }
        }

        private class MatchHit
        {
            public double DistMm { get; set; }

            public XYZ ProjectedPoint { get; set; }

            public ElementId WallId { get; set; }

            public WallCenterlineCandidate Centerline { get; set; }
        }
    }
}
