using System.Xml.Serialization;

namespace SsoTemplateFileGenerator
{
    // ─────────────────────────────────────────────────────────────────────────
    // Root element
    // ─────────────────────────────────────────────────────────────────────────

    [XmlRoot("AlignmentSamplingScheme",
        Namespace = "http://www.asml.com/XMLSchema/MT/Generic/ADELalignmentSamplingScheme/v1.0")]
    public class AlignmentSamplingScheme
    {
        [XmlElement("Header")]
        public AlignmentSamplingSchemeHeader Header { get; set; } = new();

        [XmlElement("SamplingSchemeSettings")]
        public SamplingSchemeSettingsList SamplingSchemeSettings { get; set; } = new();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Header
    // ─────────────────────────────────────────────────────────────────────────

    public class AlignmentSamplingSchemeHeader
    {
        [XmlElement("MachineName")]   public string MachineName        { get; set; } = "-";
        [XmlElement("SoftwareRelease")] public string SoftwareRelease  { get; set; } = "-";
        [XmlElement("RecipeName")]    public string RecipeName         { get; set; } = string.Empty;
        [XmlElement("CreatedBy")]     public string CreatedBy          { get; set; } = "SsoTemplateFileGenerator";
        [XmlElement("CreateTime")]    public DateTime CreateTime        { get; set; } = DateTime.Now;
        [XmlElement("LastModifiedBy")] public string LastModifiedBy    { get; set; } = "SsoTemplateFileGenerator";
        [XmlElement("LastModifiedTime")] public DateTime LastModifiedTime { get; set; } = DateTime.Now;
        [XmlElement("VersionId")]     public string VersionId          { get; set; } = "1.0";
        [XmlElement("DocumentId")]    public string DocumentId         { get; set; } = Guid.NewGuid().ToString();
        [XmlElement("DocumentType")]  public string DocumentType       { get; set; } = "ADELalignmentSamplingScheme";
        [XmlElement("DocumentTypeVersion")] public string DocumentTypeVersion { get; set; } = "v1.0";
    }

    // ─────────────────────────────────────────────────────────────────────────
    // SamplingSchemeSettings → SamplingSchemeList → elt
    // ─────────────────────────────────────────────────────────────────────────

    public class SamplingSchemeSettingsList
    {
        [XmlElement("SamplingSchemeList")]
        public SamplingSchemeList SamplingSchemeList { get; set; } = new();
    }

    public class SamplingSchemeList
    {
        [XmlElement("elt")]
        public SamplingSchemeEntry Entry { get; set; } = new();
    }

    public class SamplingSchemeEntry
    {
        [XmlElement("Context")]
        public SamplingSchemeContext? Context { get; set; }

        [XmlElement("FineSettings")]
        public AlignmentLayoutSettings FineSettings { get; set; } = new();
    }

    public class SamplingSchemeContext
    {
        [XmlElement("ExposureRecipeId", IsNullable = false)]
        public string? ExposureRecipeId { get; set; }

        [XmlElement("LayerId", IsNullable = false)]
        public string? LayerId { get; set; }

        [XmlElement("OptimizedForModel", IsNullable = false)]
        public string? OptimizedForModel { get; set; }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // FineSettings → MarkList → elt (mark entries)
    // ─────────────────────────────────────────────────────────────────────────

    public class AlignmentLayoutSettings
    {
        [XmlElement("MarkList")]
        public AlignmentMarkList MarkList { get; set; } = new();
    }

    public class AlignmentMarkList
    {
        [XmlElement("elt")]
        public List<AlignmentMark> Marks { get; set; } = [];
    }

    public class AlignmentMark
    {
        [XmlElement("MarkType")]
        public string MarkType { get; set; } = string.Empty;

        [XmlElement("MarkPosition")]
        public MarkPosition MarkPosition { get; set; } = new();

        [XmlElement("FieldCenterPosition")]
        public MarkPosition? FieldCenterPosition { get; set; }
    }

    /// <summary>Represents an X/Y position with unit="mm" attributes.</summary>
    public class MarkPosition
    {
        [XmlElement("X")]
        public PositionValue X { get; set; } = new();

        [XmlElement("Y")]
        public PositionValue Y { get; set; } = new();
    }

    public class PositionValue
    {
        [XmlAttribute("unit")]
        public string Unit { get; set; } = "mm";

        [XmlText]
        public decimal Value { get; set; }
    }
}
