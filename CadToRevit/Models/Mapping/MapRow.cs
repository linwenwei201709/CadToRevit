using Autodesk.Revit.DB;

namespace CadToRevit.Models.Mapping
{
    public sealed class MapRow
    {
        public string RawLayerName { get; set; }

        public MapCategory Category { get; set; } = MapCategory.Walls;

        public ElementId RevitTypeId { get; set; }

        public string RevitTypeName { get; set; }

        public double? ExpectedWidthMm { get; set; }

        public AdvancedSettingsRow Settings { get; set; } = new AdvancedSettingsRow();
    }
}
