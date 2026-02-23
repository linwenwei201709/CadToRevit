using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace CadToRevit.Models
{
    public class DoorCandidate
    {
        public int CandidateId { get; set; }

        public XYZ CenterPoint { get; set; }

        public double WidthMm { get; set; }

        public string RuleSource { get; set; }

        public IList<int> SegmentIds { get; set; } = new List<int>();

        public WallCenterlineCandidate MatchedWall { get; set; }

        public ElementId MatchedWallId { get; set; }

        public double DistToWallMm { get; set; }

        public XYZ ProjectedPointOnWall { get; set; }

        public string UnmatchedReason { get; set; }

        public double ArcRadiusMm { get; set; }

        public double ArcSweepDeg { get; set; }

        public XYZ HingePoint { get; set; }

        public XYZ LeafHinge { get; set; }

        public XYZ LeafLatch { get; set; }

        public XYZ OpeningCenterPoint { get; set; }

        public int LeafLineSegmentId { get; set; }

        public XYZ ArcMidPoint { get; set; }

        public XYZ WallDirHint { get; set; }

        public string WidthSource { get; set; }

        public XYZ FinalPlacementPoint { get; set; }

        public double DeltaAlongWallMm { get; set; }
    }
}
