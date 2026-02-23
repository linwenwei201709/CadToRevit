namespace CadToRevit.Models.Units
{
    public sealed class UnitContext
    {
        public SourceUnit SourceUnit { get; set; }

        public double ScaleToFeet { get; set; }

        public double Confidence { get; set; }

        public string Evidence { get; set; }
    }
}
