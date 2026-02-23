using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using CadToRevit.Models;
using CadToRevit.Services.Diagnostics;

namespace CadToRevit.Services
{
    public static class DoorCreatorService
    {
        private const double MaxWallDistanceMm = 500.0;
        private const double DuplicateDoorTolMm = 150.0;

        public static DoorCreateResult CreateDoors(
            Document doc,
            IList<DoorCandidate> doorCandidates)
        {
            return CreateDoors(doc, doorCandidates, null, true);
        }

        public static DoorCreateResult CreateDoors(
            Document doc,
            IList<DoorCandidate> doorCandidates,
            FamilySymbol forcedDoorSymbol,
            IList<Wall> hostWalls,
            bool useTransaction)
        {
            return CreateDoorsCoreEntry(doc, doorCandidates, forcedDoorSymbol, hostWalls, useTransaction, null);
        }

        public static DoorCreateResult CreateDoors(
            Document doc,
            IList<DoorCandidate> doorCandidates,
            FamilySymbol forcedDoorSymbol,
            IList<Wall> hostWalls,
            bool useTransaction,
            VerticalDimensionSettings vertical)
        {
            return CreateDoorsCoreEntry(doc, doorCandidates, forcedDoorSymbol, hostWalls, useTransaction, vertical);
        }

        public static DoorCreateResult CreateDoors(
            Document doc,
            IList<DoorCandidate> doorCandidates,
            IList<Wall> hostWalls,
            bool useTransaction)
        {
            return CreateDoorsCoreEntry(doc, doorCandidates, null, hostWalls, useTransaction, null);
        }

        private static DoorCreateResult CreateDoorsCoreEntry(
            Document doc,
            IList<DoorCandidate> doorCandidates,
            FamilySymbol forcedDoorSymbol,
            IList<Wall> hostWalls,
            bool useTransaction,
            VerticalDimensionSettings vertical)
        {
            DoorCreateResult result = new DoorCreateResult();
            if (doc == null || doorCandidates == null || doorCandidates.Count == 0)
            {
                return result;
            }

            result.DoorCandidates = doorCandidates.Count;
            FamilySymbol doorSymbol = forcedDoorSymbol ?? FindDoorSymbol(doc);
            if (doorSymbol == null)
            {
                result.SkipReasons.Add("No door family symbol loaded.");
                result.SkippedDoors = result.DoorCandidates;
                return result;
            }

            result.DoorSymbolName = doorSymbol.Name;
            List<Wall> walls = hostWalls == null ? GetWalls(doc) : hostWalls.Where(x => x != null).Distinct().ToList();
            if (walls.Count == 0)
            {
                result.SkipReasons.Add("No host walls found.");
                result.SkippedDoors = result.DoorCandidates;
                return result;
            }

            if (useTransaction)
            {
                using (Transaction tx = new Transaction(doc, "Create Doors"))
                {
                    tx.Start();
                    CreateDoorsCore(doc, doorCandidates, walls, doorSymbol, result, vertical);
                    tx.Commit();
                }
            }
            else
            {
                CreateDoorsCore(doc, doorCandidates, walls, doorSymbol, result, vertical);
            }

            return result;
        }

        private static void CreateDoorsCore(
            Document doc,
            IList<DoorCandidate> doorCandidates,
            List<Wall> walls,
            FamilySymbol doorSymbol,
            DoorCreateResult result,
            VerticalDimensionSettings vertical)
        {
            if (!doorSymbol.IsActive)
            {
                doorSymbol.Activate();
                doc.Regenerate();
            }

            Dictionary<int, List<XYZ>> placedByWall = new Dictionary<int, List<XYZ>>();
            List<DoorCandidate> orderedCandidates = (doorCandidates ?? new List<DoorCandidate>())
                .Where(x => x != null)
                .OrderByDescending(CandidatePriority)
                .ToList();
            foreach (DoorCandidate candidate in orderedCandidates)
            {
                XYZ hostMatchPoint = ResolveHostMatchPoint(candidate);
                if (candidate == null || hostMatchPoint == null)
                {
                    result.SkippedDoors++;
                    AddReason(result, "Candidate center is null.");
                    continue;
                }

                Wall nearestWall;
                XYZ projectedPoint;
                double distMm;
                if (!TryResolveHostWall(walls, candidate, hostMatchPoint, out nearestWall, out projectedPoint, out distMm))
                {
                    result.SkippedDoors++;
                    AddReason(result, "No valid linear wall for candidate.");
                    continue;
                }

                if (distMm > MaxWallDistanceMm)
                {
                    result.SkippedDoors++;
                    AddReason(result, "Nearest wall too far: " + distMm.ToString("F1") + " mm.");
                    continue;
                }

                Level hostLevel = ResolveHostLevel(doc, nearestWall);
                if (hostLevel == null)
                {
                    result.SkippedDoors++;
                    AddReason(result, "No host level for wall " + nearestWall.Id.IntegerValue + ".");
                    continue;
                }

                try
                {
                    XYZ placementPoint = ResolvePlacementPointOnWall(candidate, nearestWall, projectedPoint, doorSymbol);
                    if (IsDuplicatePlacement(placedByWall, nearestWall, placementPoint, candidate))
                    {
                        result.SkippedDoors++;
                        AddReason(result, "Duplicate door placement skipped.");
                        continue;
                    }

                    FamilyInstance door = doc.Create.NewFamilyInstance(
                        placementPoint,
                        doorSymbol,
                        nearestWall,
                        hostLevel,
                        StructuralType.NonStructural);

                    double widthMm = ResolveDoorWidthMm(candidate, doorSymbol);
                    TrySetDoorWidth(door, widthMm);
                    TryApplyDoorVerticalDimensions(doc, doorSymbol, door, vertical, candidate, result);
                    TryAlignFacing(nearestWall, door);
                    AddPlacedPoint(placedByWall, nearestWall, placementPoint);
                    result.CreatedDoors++;
                }
                catch (Exception ex)
                {
                    result.SkippedDoors++;
                    AddReason(result, ex.Message);
                }
            }
        }

        private static FamilySymbol FindDoorSymbol(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Doors)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .FirstOrDefault();
        }

        private static List<Wall> GetWalls(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Wall))
                .Cast<Wall>()
                .ToList();
        }

        private static bool TryFindNearestWall(
            List<Wall> walls,
            XYZ point,
            out Wall nearestWall,
            out XYZ projectedPoint,
            out double distMm)
        {
            nearestWall = null;
            projectedPoint = null;
            distMm = double.MaxValue;

            foreach (Wall wall in walls)
            {
                XYZ projected;
                double dMm;
                if (!TryProjectPointToWallSegment(wall, point, out projected, out dMm))
                {
                    continue;
                }

                if (dMm < distMm)
                {
                    distMm = dMm;
                    nearestWall = wall;
                    projectedPoint = projected;
                }
            }

            return nearestWall != null && projectedPoint != null;
        }

        private static bool TryResolveHostWall(
            List<Wall> walls,
            DoorCandidate candidate,
            XYZ hostMatchPoint,
            out Wall nearestWall,
            out XYZ projectedPoint,
            out double distMm)
        {
            nearestWall = null;
            projectedPoint = null;
            distMm = double.MaxValue;
            if (candidate == null || hostMatchPoint == null || walls == null || walls.Count == 0)
            {
                return false;
            }

            if (candidate.MatchedWallId != null && candidate.MatchedWallId != ElementId.InvalidElementId)
            {
                Wall matched = walls.FirstOrDefault(x => x != null && x.Id.IntegerValue == candidate.MatchedWallId.IntegerValue);
                if (matched != null)
                {
                    XYZ p = candidate.ProjectedPointOnWall ?? hostMatchPoint;
                    XYZ projected;
                    double dMm;
                    if (TryProjectPointToWallSegment(matched, p, out projected, out dMm))
                    {
                        nearestWall = matched;
                        projectedPoint = projected;
                        distMm = UnitUtils.ConvertFromInternalUnits(hostMatchPoint.DistanceTo(projected), UnitTypeId.Millimeters);
                        return true;
                    }
                }
            }

            return TryFindNearestWall(walls, hostMatchPoint, out nearestWall, out projectedPoint, out distMm);
        }

        private static bool TryProjectPointToWallSegment(
            Wall wall,
            XYZ point,
            out XYZ projectedPoint,
            out double distMm)
        {
            projectedPoint = null;
            distMm = double.MaxValue;
            if (wall == null || point == null)
            {
                return false;
            }

            LocationCurve loc = wall.Location as LocationCurve;
            Line line = loc?.Curve as Line;
            if (line == null)
            {
                return false;
            }

            XYZ a = line.GetEndPoint(0);
            XYZ b = line.GetEndPoint(1);
            XYZ ab = b - a;
            double len2 = Dot(ab, ab);
            if (len2 < 1e-12)
            {
                return false;
            }

            double t = Dot(point - a, ab) / len2;
            double tTol = 0.02;
            if (t < -tTol || t > 1.0 + tTol)
            {
                return false;
            }

            XYZ projected = a + ab.Multiply(t);
            double dFeet = point.DistanceTo(projected);
            projectedPoint = projected;
            distMm = UnitUtils.ConvertFromInternalUnits(dFeet, UnitTypeId.Millimeters);
            return true;
        }

        private static double Dot(XYZ a, XYZ b)
        {
            return (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
        }

        private static bool IsDuplicatePlacement(
            Dictionary<int, List<XYZ>> placedByWall,
            Wall wall,
            XYZ point,
            DoorCandidate candidate)
        {
            if (placedByWall == null || wall == null || point == null)
            {
                return false;
            }

            int key = wall.Id.IntegerValue;
            List<XYZ> existing;
            if (!placedByWall.TryGetValue(key, out existing) || existing == null || existing.Count == 0)
            {
                return false;
            }

            double tolMm = ResolveDuplicateTolMm(candidate);
            double tolFeet = UnitUtils.ConvertToInternalUnits(tolMm, UnitTypeId.Millimeters);
            return existing.Any(x => x != null && x.DistanceTo(point) <= tolFeet);
        }

        private static double ResolveDuplicateTolMm(DoorCandidate candidate)
        {
            double widthMm = candidate?.WidthMm ?? 0.0;
            if (widthMm <= 1e-6)
            {
                return DuplicateDoorTolMm;
            }

            double dynamicTol = widthMm * 0.9;
            return Math.Max(DuplicateDoorTolMm, Math.Min(dynamicTol, 600.0));
        }

        private static int CandidatePriority(DoorCandidate candidate)
        {
            if (candidate == null)
            {
                return 0;
            }

            int score = 0;
            if (string.Equals(candidate.RuleSource, "R3", StringComparison.OrdinalIgnoreCase)) score += 100;
            if (string.Equals(candidate.RuleSource, "R1", StringComparison.OrdinalIgnoreCase)) score += 60;
            if (candidate.WallDirHint != null) score += 30;
            if (candidate.OpeningCenterPoint != null) score += 20;
            if (candidate.HingePoint != null) score += 10;
            return score;
        }

        private static void AddPlacedPoint(
            Dictionary<int, List<XYZ>> placedByWall,
            Wall wall,
            XYZ point)
        {
            if (placedByWall == null || wall == null || point == null)
            {
                return;
            }

            int key = wall.Id.IntegerValue;
            List<XYZ> list;
            if (!placedByWall.TryGetValue(key, out list))
            {
                list = new List<XYZ>();
                placedByWall[key] = list;
            }

            list.Add(point);
        }

        private static Level ResolveHostLevel(Document doc, Wall wall)
        {
            Parameter p = wall.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT);
            if (p != null && p.AsElementId() != ElementId.InvalidElementId)
            {
                Level fromWall = doc.GetElement(p.AsElementId()) as Level;
                if (fromWall != null)
                {
                    return fromWall;
                }
            }

            return new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(x => x.Elevation)
                .FirstOrDefault();
        }

        private static XYZ ResolveHostMatchPoint(DoorCandidate candidate)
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

        private static XYZ ResolvePlacementPointOnWall(
            DoorCandidate candidate,
            Wall wall,
            XYZ fallbackProjected,
            FamilySymbol doorSymbol)
        {
            if (wall == null)
            {
                return fallbackProjected;
            }

            Line wallLine;
            if (!TryGetWallLine(wall, out wallLine))
            {
                return fallbackProjected;
            }

            XYZ hinge = candidate == null ? null : candidate.HingePoint;
            XYZ placement = null;

            if (hinge != null)
            {
                double widthMm = ResolveDoorWidthMm(candidate, doorSymbol);
                if (widthMm > 1e-6)
                {
                    XYZ wallDir = wallLine.Direction.Normalize();
                    double sign = ResolveFallbackSign(candidate, wallDir);
                    double halfWidthFt = UnitUtils.ConvertToInternalUnits(widthMm * 0.5, UnitTypeId.Millimeters);
                    XYZ targetCenter = hinge + wallDir.Multiply(sign * halfWidthFt);
                    placement = wallLine.Project(targetCenter)?.XYZPoint;
                }
            }

            if (placement == null)
            {
                XYZ openingCenter = candidate == null ? null : candidate.OpeningCenterPoint;
                if (openingCenter != null)
                {
                    placement = wallLine.Project(openingCenter)?.XYZPoint;
                }
            }

            if (placement == null)
            {
                placement = fallbackProjected;
            }

            UpdatePlacementDiagnostics(candidate, wallLine, placement);
            return placement;
        }

        private static double ResolveFallbackSign(DoorCandidate candidate, XYZ wallDir)
        {
            if (candidate == null || candidate.HingePoint == null || wallDir == null)
            {
                return 1.0;
            }

            XYZ refPoint = candidate.ArcMidPoint ?? candidate.CenterPoint ?? candidate.OpeningCenterPoint;
            if (refPoint == null)
            {
                return 1.0;
            }

            XYZ v = refPoint - candidate.HingePoint;
            double dot = v.DotProduct(wallDir);
            if (Math.Abs(dot) < 1e-9)
            {
                return 1.0;
            }

            return dot >= 0.0 ? 1.0 : -1.0;
        }

        private static bool TryGetWallLine(Wall wall, out Line line)
        {
            line = null;
            if (wall == null)
            {
                return false;
            }

            LocationCurve loc = wall.Location as LocationCurve;
            line = loc?.Curve as Line;
            return line != null;
        }

        private static double ResolveDoorWidthMm(DoorCandidate candidate, FamilySymbol doorSymbol)
        {
            if (candidate != null && candidate.WidthMm > 1e-6)
            {
                if (string.IsNullOrWhiteSpace(candidate.WidthSource))
                {
                    candidate.WidthSource = "Candidate";
                }

                return candidate.WidthMm;
            }

            if (doorSymbol == null)
            {
                return 0.0;
            }

            Parameter width = doorSymbol.LookupParameter("Width") ?? doorSymbol.LookupParameter("宽度");
            if (width == null)
            {
                return 0.0;
            }

            double value = UnitUtils.ConvertFromInternalUnits(width.AsDouble(), UnitTypeId.Millimeters);
            if (candidate != null)
            {
                candidate.WidthSource = "FamilySymbol";
                candidate.WidthMm = value;
            }

            return value;
        }

        private static void UpdatePlacementDiagnostics(DoorCandidate candidate, Line wallLine, XYZ placementPoint)
        {
            if (candidate == null)
            {
                return;
            }

            candidate.FinalPlacementPoint = placementPoint;
            if (candidate.HingePoint == null || wallLine == null || placementPoint == null)
            {
                return;
            }

            XYZ wallDir = wallLine.Direction.Normalize();
            double deltaFeet = (placementPoint - candidate.HingePoint).DotProduct(wallDir);
            candidate.DeltaAlongWallMm = UnitUtils.ConvertFromInternalUnits(Math.Abs(deltaFeet), UnitTypeId.Millimeters);
            DiagnosticRecorder.AppendDebug(
                "[DoorPlacement] CandidateId=" + candidate.CandidateId +
                ", Rule=" + candidate.RuleSource +
                ", WidthSource=" + (candidate.WidthSource ?? string.Empty) +
                ", WidthMm=" + candidate.WidthMm.ToString("F1") +
                ", DeltaAlongWallMm=" + candidate.DeltaAlongWallMm.ToString("F1"));
        }

        private static void TrySetDoorWidth(FamilyInstance door, double widthMm)
        {
            if (door == null || widthMm <= 1e-6)
            {
                return;
            }

            Parameter width = door.LookupParameter("Width") ?? door.LookupParameter("宽度");
            if (width == null || width.IsReadOnly)
            {
                return;
            }

            double widthFeet = UnitUtils.ConvertToInternalUnits(widthMm, UnitTypeId.Millimeters);
            width.Set(widthFeet);
        }

        private static void TryApplyDoorVerticalDimensions(
            Document doc,
            FamilySymbol symbol,
            FamilyInstance inst,
            VerticalDimensionSettings vertical,
            DoorCandidate candidate,
            DoorCreateResult result)
        {
            if (doc == null || inst == null || symbol == null || vertical == null)
            {
                return;
            }

            bool ok = false;
            if (vertical.PreferHeadHeightForDoor && vertical.DoorHeadHeightMm > 0)
            {
                ok = RevitParameterSetters.TrySetInstanceLength(inst, BuiltInParameter.INSTANCE_HEAD_HEIGHT_PARAM, vertical.DoorHeadHeightMm) ||
                     RevitParameterSetters.TrySetByNames(inst, vertical.DoorHeadHeightMm, "Head Height", "Door Head Height");
            }

            if (!ok && vertical.DoorHeightMm > 0)
            {
                FamilySymbol targetType = EnsureDoorTypeWithHeight(doc, symbol, vertical.DoorHeightMm);
                if (targetType != null && inst.Symbol.Id.IntegerValue != targetType.Id.IntegerValue)
                {
                    inst.Symbol = targetType;
                }

                ok = targetType != null;
            }

            if (ok)
            {
                result.HeightSetSuccessCount++;
            }
            else
            {
                result.HeightSetFailedCount++;
                AddReason(result, "DoorHeightSetFailed: Candidate " + (candidate == null ? 0 : candidate.CandidateId));
            }
        }

        private static FamilySymbol EnsureDoorTypeWithHeight(Document doc, FamilySymbol source, double targetHeightMm)
        {
            if (doc == null || source == null || targetHeightMm <= 0)
            {
                return source;
            }

            if (HasHeightValue(source, targetHeightMm))
            {
                return source;
            }

            string suffix = "_H" + ((int)Math.Round(targetHeightMm)).ToString();
            string typeName = source.Name + suffix;
            FamilySymbol existing = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Doors)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .FirstOrDefault(x => x != null &&
                                     x.FamilyName == source.FamilyName &&
                                     string.Equals(x.Name, typeName, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                return existing;
            }

            try
            {
                FamilySymbol dup = source.Duplicate(typeName) as FamilySymbol;
                if (dup == null)
                {
                    return source;
                }

                bool setOk = RevitParameterSetters.TrySetTypeByNames(dup, targetHeightMm, "Height", "Rough Height", "Door Height");
                return setOk ? dup : source;
            }
            catch
            {
                return source;
            }
        }

        private static bool HasHeightValue(FamilySymbol symbol, double targetHeightMm)
        {
            if (symbol == null || targetHeightMm <= 0)
            {
                return false;
            }

            Parameter p = symbol.LookupParameter("Height") ?? symbol.LookupParameter("Rough Height") ?? symbol.LookupParameter("Door Height");
            if (p == null || p.StorageType != StorageType.Double)
            {
                return false;
            }

            double mm = UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters);
            return Math.Abs(mm - targetHeightMm) <= 1.0;
        }

        private static void TryAlignFacing(Wall wall, FamilyInstance door)
        {
            LocationCurve loc = wall.Location as LocationCurve;
            Line line = loc?.Curve as Line;
            if (line == null || door == null)
            {
                return;
            }

            XYZ wallDir = line.Direction.Normalize();
            XYZ doorFacing = door.FacingOrientation.Normalize();
            if (wallDir.DotProduct(doorFacing) < 0)
            {
                door.flipFacing();
            }
        }

        private static void AddReason(DoorCreateResult result, string reason)
        {
            if (result.SkipReasons.Count < 8)
            {
                result.SkipReasons.Add(reason);
            }
        }
    }
}
