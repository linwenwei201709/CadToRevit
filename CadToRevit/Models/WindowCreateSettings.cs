namespace CadToRevit.Models
{
    public class WindowCreateSettings
    {
        public double MinWindowWidthMm { get; set; } = 600.0;

        public double MaxWindowWidthMm { get; set; } = 2400.0;

        public double TinySegmentTolMm { get; set; } = 10.0;

        public double MergeTolMm { get; set; } = 50.0;

        public double AngleTolDeg { get; set; } = 5.0;

        public double WindowMatchMaxDistMm { get; set; } = 2000.0;

        public double DefaultSillHeightMm { get; set; } = 900.0;
    }
}
