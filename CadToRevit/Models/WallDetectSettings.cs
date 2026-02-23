namespace CadToRevit.Models
{
    public class WallDetectSettings
    {
        public double TargetThicknessFt { get; set; } = 0.656168;

        public double ThicknessTolFt { get; set; } = 0.032808;

        public double ParallelAngleTolDeg { get; set; } = 2.0;

        public double MinOverlapFt { get; set; } = 0.984252;
    }
}
