namespace CadToRevit.Models
{
    public class DoorDetectSettings
    {
        public double DoorWidthMinMm { get; set; } = 650.0;

        public double DoorWidthMaxMm { get; set; } = 1200.0;

        public double ParallelAngleTolDeg { get; set; } = 5.0;

        public double OverlapMinMm { get; set; } = 100.0;

        public double WallMatchDistTolMm { get; set; } = 300.0;

        public double MergeCenterTolMm { get; set; } = 200.0;

        public double MergeWidthTolMm { get; set; } = 100.0;

        public double SegmentLengthMinMm { get; set; } = 150.0;

        public double SegmentLengthMaxMm { get; set; } = 1500.0;

        public double ArcMinSweepDeg { get; set; } = 60.0;

        public double ArcMaxSweepDeg { get; set; } = 140.0;

        public double ArcMinRadiusMm { get; set; } = 300.0;

        public double ArcMaxRadiusMm { get; set; } = 1200.0;

        public double ArcEndpointSnapTolMm { get; set; } = 120.0;

        public double ArcPairLineParallelTolDeg { get; set; } = 8.0;

        public double ArcDoorWidthTolMm { get; set; } = 150.0;

        public double ArcHingeTolMm { get; set; } = 180.0;

        public double ArcLeafLineMinLengthMm { get; set; } = 500.0;

        public double ArcLeafLineMaxLengthMm { get; set; } = 2000.0;

        public double DoorClusterTolFactor { get; set; } = 0.8;

        public double DoorClusterTolMinMm { get; set; } = 300.0;

        public double DoorClusterTolMaxMm { get; set; } = 600.0;

        public bool PreferR3OverOthers { get; set; } = true;
    }
}
