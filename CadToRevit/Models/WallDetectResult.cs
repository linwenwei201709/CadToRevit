using System.Collections.Generic;

namespace CadToRevit.Models
{
    public class WallDetectResult
    {
        public WallDetectResult()
        {
            Centerlines = new List<WallCenterlineCandidate>();
        }

        public List<WallCenterlineCandidate> Centerlines { get; private set; }

        public int InputWallSegmentCount { get; set; }

        public int DirectionGroupCount { get; set; }

        public int PairCandidateCount { get; set; }

        public int PassedParallelCount { get; set; }

        public int PassedThicknessCount { get; set; }

        public int PassedOverlapCount { get; set; }

        public int UnmatchedWallSegmentCount { get; set; }
    }
}
