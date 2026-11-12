namespace Shared.Model
{
    // Properties (i stedet for public fields), så System.Text.Json kan
    // serialisere dokumentet når det sendes fra SearchAPI til klienterne.
    public class BEDocument
    {
        public int mId { get; set; }

        public string mUrl { get; set; } = "";

        public string mIdxTime { get; set; } = "";

        public string mCreationTime { get; set; } = "";
    }
}
