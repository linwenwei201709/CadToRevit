namespace CadToRevit.Models
{
    public sealed class VerticalDimensionSettings
    {
        public double WallHeightMm { get; set; } = 3000.0;

        public double WallBaseOffsetMm { get; set; } = 0.0;

        public double DoorHeightMm { get; set; } = 2100.0;

        public double DoorHeadHeightMm { get; set; } = 2100.0;

        public bool PreferHeadHeightForDoor { get; set; } = true;

        public double WindowHeightMm { get; set; } = 1500.0;

        public double WindowSillHeightMm { get; set; } = 900.0;

        public double WindowHeadHeightMm { get; set; } = 2400.0;

        public bool PreferSillPlusHeight { get; set; } = true;
    }
}
