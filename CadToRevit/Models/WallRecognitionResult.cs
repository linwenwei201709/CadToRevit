using System.Collections.Generic;

namespace CadToRevit.Models
{
    public class WallRecognitionResult
    {
        public List<WallCenterlineCandidate> Centerlines { get; set; } = new List<WallCenterlineCandidate>();

        public int TotalWallSegments { get; set; }

        public int TypeADoubleLineWalls { get; set; }

        public int TypeBSingleLineWalls { get; set; }

        public int TypeCPolylineWalls { get; set; }

        public int TypeDArcWalls { get; set; }

        public int MergedWalls { get; set; }

        public int RefinedWalls { get; set; }

        public int DuplicateRemovedCount { get; set; }

        public int ExtendedEndpointCount { get; set; }

        public int ClusteredEndpointCount { get; set; }

        public int OffAxisSnappedCount { get; set; }

        public int CollinearMergedCount { get; set; }
    }
}
