namespace CadToRevit.Models.Mapping
{
    public sealed class JunctureSettings
    {
        public double IgnoreSmallerThanMm { get; set; } = 0.0;

        public double MinJunctureWidthMm { get; set; } = 0.0;

        public double IgnoreLargerThanMm { get; set; } = 0.0;

        public double MaxJunctureWidthMm { get; set; } = 0.0;
    }
}
