namespace CadToRevit.Models.Scoring
{
    public sealed class WallLayerCandidate
    {
        public string RawLayerName { get; set; }

        public double Score { get; set; }

        public int SegmentCount { get; set; }

        public int ParallelPairCount { get; set; }

        public double ThicknessPeakFeet { get; set; }

        public double PeakStrength { get; set; }

        public double LongSegRatio { get; set; }

        public double ConnectivityScore { get; set; }

        public double NameHintScore { get; set; }

        public string Notes { get; set; }
    }
}
