using System.Collections.Generic;

namespace Shared.Model
{
    public class DocumentHit
    {
        public DocumentHit() { }

        public DocumentHit(BEDocument document, int noOfHits, List<string> missing)
        {
            Document = document;
            NoOfHits = noOfHits;
            Missing = missing;
        }

        public BEDocument Document { get; set; } = new();

        public int NoOfHits { get; set; }

        public List<string> Missing { get; set; } = new();
    }
}
