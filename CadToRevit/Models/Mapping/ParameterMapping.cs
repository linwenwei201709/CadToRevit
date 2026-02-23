namespace CadToRevit.Models.Mapping
{
    public sealed class ParameterMapping
    {
        public string ParameterName { get; set; }

        public string StorageType { get; set; }

        public object Value { get; set; }
    }
}
